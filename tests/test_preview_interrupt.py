"""An interruption inside an owned required stage cannot qualify the gate."""

import io
import sys
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
from tools import run_preview
from tools.check_all import run_checks


class PreviewInterruptTests(unittest.TestCase):
    """Checks interrupt handling in the preview verification gate."""

    def test_required_stage_interrupt_stops_qualification_and_cleans_up(self):
        """Propagates an initdb interrupt, cleans up and reports no success."""
        output = io.StringIO()
        commands = []

        # Interrupt the real preview entry point during initdb, before a database
        # can start. Real private-directory creation and cleanup still execute.
        def stage(command, **options):
            commands.append(command)
            if "tools.run_preview" not in command:
                return
            with (
                patch.object(
                    sys,
                    "argv",
                    [
                        "run_preview.py",
                        "--pg-bin",
                        "/synthetic/pg",
                        "--dotnet",
                        "/synthetic/dotnet",
                        "--no-build",
                        "--check",
                    ],
                ),
                patch("tools.check_standalone.main"),
                patch.object(Path, "is_file", return_value=True),
                patch.object(run_preview.signal, "signal"),
                patch.object(
                    run_preview.subprocess, "run", side_effect=KeyboardInterrupt
                ),
            ):
                run_preview.main()

        with redirect_stdout(output), self.assertRaises(KeyboardInterrupt):
            run_checks(
                Path("/synthetic/pg"),
                Path("/synthetic/dotnet"),
                Path("/synthetic/browser"),
                run=stage,
            )
        self.assertIn("Removed owned disposable preview database.", output.getvalue())
        self.assertNotIn("All synthetic verification suites passed", output.getvalue())
        self.assertEqual(sum("tools.run_preview" in c for c in commands), 1)


if __name__ == "__main__":
    unittest.main()
