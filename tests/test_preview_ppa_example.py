"""Interactive PPA example selection is explicit and loads the real fixture."""

import sys
import unittest
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
from tools import run_preview


class PpaExampleTests(unittest.TestCase):
    """Preview startup with the explicit `--with-ppa` example."""

    def test_explicit_ppa_example_reaches_startup_without_running_checks(self):
        """`--with-ppa` reaches process startup without running standalone checks."""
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
                    "--with-ppa",
                ],
            ),
            patch("tools.check_standalone.main"),
            patch.object(Path, "is_file", return_value=True),
            patch("tools.scheduler_fixture.stale_worker_assemblies", return_value=[]),
            patch.object(run_preview.signal, "signal"),
            patch.object(
                run_preview.subprocess,
                "run",
                side_effect=RuntimeError("startup reached"),
            ),
            self.assertRaisesRegex(RuntimeError, "startup reached"),
        ):
            run_preview.main()


if __name__ == "__main__":
    unittest.main()
