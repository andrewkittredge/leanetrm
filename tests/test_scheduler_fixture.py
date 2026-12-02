"""Startup and unexpected-exit reporting of the scheduler fixture."""

import contextlib
import io
import sys
import tempfile
import threading
import unittest
from pathlib import Path

from tools import scheduler_fixture


class SchedulerStartupTests(unittest.TestCase):
    """`start` runs `[dotnet, worker]`; a Python interpreter and script stand in for the worker host."""

    def worker(self, directory: str, body: str):
        """Writes `body` as a worker script in `directory` and returns its path.

        Args:
            directory: Directory that receives `worker.py`.
            body: Python source of the stand-in worker.

        Returns:
            Path of the written script.
        """
        script = Path(directory) / "worker.py"
        script.write_text(body)
        return script

    def test_a_worker_that_exits_during_startup_raises_with_its_log(self):
        """A worker that exits during startup raises with its exit code and log."""
        with tempfile.TemporaryDirectory() as directory:
            script = self.worker(
                directory,
                "print('Pilot close execution requires both explicit runtime and manifest files.')\nraise SystemExit(3)\n",
            )
            with self.assertRaises(RuntimeError) as raised:
                scheduler_fixture.start(
                    sys.executable,
                    script,
                    {},
                    Path(directory) / "scheduler.log",
                    ready_seconds=10,
                )
            self.assertIn("exited during startup (3)", str(raised.exception))
            self.assertIn(
                "requires both explicit runtime and manifest files",
                str(raised.exception),
            )

    def test_a_started_worker_that_stops_unexpectedly_is_reported_with_its_log(self):
        """An unexpected stop after startup prints a warning with the worker log."""
        with tempfile.TemporaryDirectory() as directory:
            script = self.worker(
                directory,
                "import time\nprint('Application started.',flush=True)\ntime.sleep(1)\nprint('Scheduler tick did not complete',flush=True)\nraise SystemExit(5)\n",
            )
            log = Path(directory) / "scheduler.log"
            process = scheduler_fixture.start(
                sys.executable, script, {}, log, ready_seconds=10
            )
            output, stopping = io.StringIO(), threading.Event()
            with contextlib.redirect_stdout(output):
                scheduler_fixture.watch(process, log, "baseline", stopping)
                process.wait(timeout=10)
                for _ in range(50):
                    if "WARNING" in output.getvalue():
                        break
                    threading.Event().wait(0.1)
            self.assertIn(
                "the baseline lifecycle scheduler stopped (5)", output.getvalue()
            )
            self.assertIn("Scheduler tick did not complete", output.getvalue())

    def test_a_stop_the_preview_requested_is_not_reported(self):
        """A stop the preview requested prints no warning."""
        with tempfile.TemporaryDirectory() as directory:
            script = self.worker(
                directory,
                "import time\nprint('Application started.',flush=True)\ntime.sleep(60)\n",
            )
            log = Path(directory) / "scheduler.log"
            process = scheduler_fixture.start(
                sys.executable, script, {}, log, ready_seconds=10
            )
            output, stopping = io.StringIO(), threading.Event()
            with contextlib.redirect_stdout(output):
                scheduler_fixture.watch(process, log, "exchange", stopping)
                stopping.set()
                scheduler_fixture.stop_owned_group(process)
                threading.Event().wait(0.3)
            self.assertNotIn("WARNING", output.getvalue())


if __name__ == "__main__":
    unittest.main()
