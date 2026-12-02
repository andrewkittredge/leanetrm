"""The hosted release must carry its separately launched worker and notices."""

import json
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
from tools.package_release import prepare_context
from tools.release_bundle import ReleaseError


class WorkerReleaseTests(unittest.TestCase):
    """Checks the release build context for the API and worker outputs."""

    def test_api_and_worker_outputs_and_provider_notices_are_packaged(self):
        """Copies the worker assembly and the provider license into both outputs."""
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            for name, assembly in [
                ("api", "OpenEtrm.Api"),
                ("worker", "OpenEtrm.Worker"),
            ]:
                output = root / name
                output.mkdir()
                (output / (assembly + ".dll")).write_bytes(b"synthetic assembly")
                (output / (assembly + ".deps.json")).write_text(
                    json.dumps({"libraries": {"Npgsql/10.0.3": {}}})
                )
                (output / "Npgsql.dll").write_bytes(b"synthetic provider")
            (root / "web").mkdir()
            (root / "web/index.html").write_text("Synthetic interface")
            prepare_context(
                ROOT, root / "api", root / "worker", root / "web", root / "context"
            )
            self.assertEqual(
                (root / "context/worker/OpenEtrm.Worker.dll").read_bytes(),
                b"synthetic assembly",
            )
            for name in ["api", "worker"]:
                self.assertEqual(
                    (root / ("context/" + name + "/Npgsql-LICENSE.txt")).read_bytes(),
                    (ROOT / "LICENSES/Npgsql-10.0.3.txt").read_bytes(),
                )

    def test_missing_worker_is_rejected_before_building_an_image(self):
        """Raises `ReleaseError` when the worker output directory is missing."""
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            with self.assertRaises(ReleaseError):
                prepare_context(
                    ROOT,
                    root / "api",
                    root / "missing-worker",
                    root / "web",
                    root / "context",
                )


if __name__ == "__main__":
    unittest.main()
