"""Checks for gas swing reference oracles, workloads and worker RSS sampling."""

import json
import subprocess
import sys
import unittest
from decimal import Decimal
from itertools import product
from pathlib import Path
from threading import Event
from unittest.mock import Mock, patch

from tools import check_gas_swing as workload
from tools import check_gas_swing_unit_numerics as unit_oracle
from tools import gas_swing_reference as reference
from tools import run_preview


class SwingOracleChecks(unittest.TestCase):
    """Gas swing oracle, workload timing and worker RSS sampling checks."""

    def test_wrong_unit_reference_value_fails_in_optimized_mode_too(self):
        """A wrong unit-reference value raises explicitly and prints nothing."""

        def incorrect_solver(args, **_):
            cases = json.loads(Path(args[-2]).read_text())
            Path(args[-1]).write_text(json.dumps(["0"] * len(cases)))

        with (
            patch.object(unit_oracle.subprocess, "run", incorrect_solver),
            patch("builtins.print") as output,
            self.assertRaisesRegex(AssertionError, "Unit-reference swing finite value"),
        ):
            unit_oracle.run(Path("synthetic-check-program"))
        output.assert_not_called()

    def test_long_root_and_monthly_sum_refuse_wrong_values(self):
        """Wrong long-term root or monthly optimum sums raise."""
        with (
            patch.object(
                reference, "long_reference", return_value=(Decimal(1), (Decimal(1),))
            ),
            self.assertRaisesRegex(AssertionError, "normalized root"),
        ):
            reference.check_long_value(365, "0")
        with (
            patch.object(
                reference, "long_reference", return_value=(Decimal(1), (Decimal(2),))
            ),
            self.assertRaisesRegex(AssertionError, "Monthly optima"),
        ):
            reference.check_long_value(365, "1000")

    def test_interrupted_rss_sampler_invalidates_workload(self):
        """A failed RSS sample propagates out of the workload run."""
        sampled = Event()

        def failed_read(*args, **kwargs):
            sampled.set()
            raise OSError("sample unavailable")

        def finish(*args):
            self.assertTrue(sampled.wait(1))
            return [], {}

        with (
            patch("subprocess.run", side_effect=failed_read),
            patch.object(workload, "workload_values", side_effect=finish),
            self.assertRaisesRegex(OSError, "sample unavailable"),
        ):
            workload.workload_routes(None, None, None, None, 1, 90)

    def test_worker_rss_rejects_live_sample_failures_and_reaps_child(self):
        """Invalid or lost live RSS samples raise and kill and reap the worker."""
        valid = subprocess.CompletedProcess(["ps"], 0, "200 R")
        failures = [
            subprocess.CompletedProcess(["ps"], 1, ""),
            subprocess.CompletedProcess(["ps"], 1, "200 R"),
            subprocess.CompletedProcess(["ps"], 0, ""),
            subprocess.CompletedProcess(["ps"], 0, "0 S"),
            subprocess.CompletedProcess(["ps"], 0, "0 ?"),
            subprocess.CompletedProcess(["ps"], 0, "0 UNKNOWN_STATE"),
            subprocess.CompletedProcess(["ps"], 0, "-1 ?E"),
            subprocess.CompletedProcess(["ps"], 0, "unreadable Z"),
            subprocess.CompletedProcess(["ps"], 0, "100"),
            OSError("ps unavailable"),
        ]
        # Once a worker has had pages, a zero reading from a runnable or waiting one is a lost reading.
        lost = [
            subprocess.CompletedProcess(["ps"], 0, "0 R"),
            subprocess.CompletedProcess(["ps"], 0, "0 D"),
        ]
        for prefix, failure in [
            *product(([], [valid]), failures),
            *product(([valid],), lost),
        ]:
            with self.subTest(previous_samples=len(prefix), failure=failure):
                process = Mock(pid=123, returncode=0)
                # A final valid sample would let a worker with a lost reading qualify.
                readings = [*prefix, failure, valid]

                def sample(*args, **kwargs):
                    reading = readings.pop(0)
                    if isinstance(reading, Exception):
                        raise reading
                    return reading

                process.poll.side_effect = lambda: None if readings else 0

                def wait(timeout: int | None = None):
                    if timeout is not None:
                        raise subprocess.TimeoutExpired(["worker"], timeout)
                    return process.returncode

                process.wait.side_effect = wait
                with (
                    patch.object(subprocess, "Popen", return_value=process),
                    patch.object(subprocess, "run", side_effect=sample),
                    patch("time.sleep"),
                    self.assertRaises((RuntimeError, OSError)),
                ):
                    run_preview.measure_worker(["worker"], None, {}, 1)
                self.assertEqual([valid], readings)
                process.kill.assert_called_once()
                self.assertEqual(2 if failure in lost else 1, process.wait.call_count)
                self.assertEqual({}, process.wait.call_args.kwargs)

    def test_worker_rss_start_race_accepts_zero_until_the_worker_first_runs(self):
        """Zero RSS is accepted only before a runnable worker first has pages."""
        # A started process has no resident pages until it runs: Linux reports it runnable (R) or waiting on its image (D).
        for state in ("R", "D"):
            with self.subTest(state=state):
                process = Mock(pid=123, returncode=0)
                readings = [
                    subprocess.CompletedProcess(["ps"], 0, reading)
                    for reading in (f"0 {state}", f"0 {state}", "128 S", "256 R")
                ]
                process.poll.side_effect = lambda: None if readings else 0
                with (
                    patch.object(subprocess, "Popen", return_value=process),
                    patch.object(
                        subprocess, "run", side_effect=lambda *a, **kw: readings.pop(0)
                    ),
                    patch("time.sleep"),
                ):
                    self.assertEqual(
                        (128, 256), run_preview.measure_worker(["worker"], None, {}, 1)
                    )
                process.kill.assert_not_called()
                process.wait.assert_called_once()
        # A worker that never reports pages has no measurement.
        process = Mock(pid=123, returncode=0)
        readings = [
            subprocess.CompletedProcess(["ps"], 0, "0 R"),
            subprocess.CompletedProcess(["ps"], 0, "0 R"),
        ]
        process.poll.side_effect = lambda: None if readings else 0
        with (
            patch.object(subprocess, "Popen", return_value=process),
            patch.object(
                subprocess, "run", side_effect=lambda *a, **kw: readings.pop(0)
            ),
            patch("time.sleep"),
            self.assertRaisesRegex(RuntimeError, "positive RSS"),
        ):
            run_preview.measure_worker(["worker"], None, {}, 1)

    def test_worker_rss_exit_race_requires_a_positive_sample_and_reaps(self):
        """An exiting worker needs an earlier positive sample and is reaped."""
        # A vanished PID returns no match. A worker can lose its pages in exit before waitpid is ready.
        exit_readings = [(1, ""), (0, "0 ?E"), (0, "0 Z")]
        for first, (status, output) in product(([], [128, 256]), exit_readings):
            with self.subTest(first=first, status=status, output=output):
                process = Mock(pid=123, returncode=0)
                readings = [
                    subprocess.CompletedProcess(["ps"], 0, f"{value} R")
                    for value in first
                ]
                readings.append(subprocess.CompletedProcess(["ps"], status, output))
                if status == 0:
                    readings.append(subprocess.CompletedProcess(["ps"], 0, "0 Z"))
                process.poll.side_effect = lambda: None if readings else 0
                with (
                    patch.object(subprocess, "Popen", return_value=process),
                    patch.object(
                        subprocess, "run", side_effect=lambda *a, **kw: readings.pop(0)
                    ),
                    patch("time.sleep"),
                ):
                    if first:
                        self.assertEqual(
                            (128, 256),
                            run_preview.measure_worker(["worker"], None, {}, 1),
                        )
                    else:
                        with self.assertRaisesRegex(RuntimeError, "positive RSS"):
                            run_preview.measure_worker(["worker"], None, {}, 1)
                process.kill.assert_not_called()
                process.wait.assert_called_once()

    def test_ps_error_at_exit_is_not_a_vanished_pid(self):
        """A `ps` error with stderr is rejected, not read as a vanished PID."""
        process = Mock(pid=123, returncode=0)
        reads = [
            subprocess.CompletedProcess(["ps"], 0, "128 R", ""),
            subprocess.CompletedProcess(["ps"], 1, "", "cannot inspect processes"),
        ]
        process.poll.side_effect = lambda: None if reads else 0
        with (
            patch.object(subprocess, "Popen", return_value=process),
            patch.object(subprocess, "run", side_effect=lambda *a, **kw: reads.pop(0)),
            patch("time.sleep"),
            self.assertRaisesRegex(RuntimeError, "Invalid worker RSS"),
        ):
            run_preview.measure_worker(["worker"], None, {}, 1)
        process.kill.assert_not_called()
        process.wait.assert_called_once()

    def test_worker_rss_zero_runnable_sample_requires_confirmed_exit(self):
        """A zero runnable sample counts only once the worker exit is confirmed."""
        # Linux can release the pages before ps observes the process's exit state.
        for state, values, exit_code in product(("R", "D"), ([], [128, 256]), (0, 9)):
            with self.subTest(state=state, values=values, exit_code=exit_code):
                process = Mock(pid=123, returncode=exit_code)
                reads = [
                    subprocess.CompletedProcess(["ps"], 0, f"{value} R")
                    for value in values
                ]
                reads.append(subprocess.CompletedProcess(["ps"], 0, f"0 {state}"))
                process.poll.side_effect = lambda: None if reads else exit_code
                with (
                    patch.object(subprocess, "Popen", return_value=process),
                    patch.object(
                        subprocess, "run", side_effect=lambda *a, **kw: reads.pop(0)
                    ),
                    patch("time.sleep"),
                ):
                    if exit_code:
                        with self.assertRaises(subprocess.CalledProcessError) as error:
                            run_preview.measure_worker(["worker"], None, {}, 1)
                        self.assertEqual(exit_code, error.exception.returncode)
                    elif values:
                        self.assertEqual(
                            (128, 256),
                            run_preview.measure_worker(["worker"], None, {}, 1),
                        )
                    else:
                        with self.assertRaisesRegex(RuntimeError, "positive RSS"):
                            run_preview.measure_worker(["worker"], None, {}, 1)
                process.kill.assert_not_called()
                process.wait.assert_called_once()

    def test_worker_rss_waits_briefly_for_exit_after_pages_are_released(self):
        """Zero RSS while runnable waits up to a second for the worker to exit."""
        # ps can report zero while the kernel still reports the exiting child as runnable.
        for state, exit_code in product(("R", "D"), (0, 9)):
            with self.subTest(state=state, exit_code=exit_code):
                process = Mock(pid=123, returncode=None)
                reads = [
                    subprocess.CompletedProcess(["ps"], 0, text)
                    for text in ("128 R", "256 R", f"0 {state}")
                ]
                process.poll.side_effect = lambda: process.returncode

                def finish(timeout: int | None = None):
                    if timeout is not None:
                        self.assertGreater(timeout, 0)
                        self.assertLessEqual(timeout, 1)
                        process.returncode = exit_code
                    return process.returncode

                process.wait.side_effect = finish
                with (
                    patch.object(subprocess, "Popen", return_value=process),
                    patch.object(
                        subprocess, "run", side_effect=lambda *a, **kw: reads.pop(0)
                    ),
                    patch("time.sleep"),
                ):
                    if exit_code:
                        with self.assertRaises(subprocess.CalledProcessError) as error:
                            run_preview.measure_worker(["worker"], None, {}, 2)
                        self.assertEqual(exit_code, error.exception.returncode)
                    else:
                        self.assertEqual(
                            (128, 256),
                            run_preview.measure_worker(["worker"], None, {}, 2),
                        )
                process.kill.assert_not_called()
                self.assertEqual([], reads)

    def test_worker_process_timeout_and_unsuccessful_exit_are_reaped(self):
        """Timed-out workers are killed and failed exits raise; both are reaped."""
        process = Mock(pid=123, returncode=None)
        process.poll.return_value = None
        with (
            patch.object(subprocess, "Popen", return_value=process),
            patch("time.monotonic", side_effect=[10, 12]),
            self.assertRaisesRegex(RuntimeError, "did not finish"),
        ):
            run_preview.measure_worker(["worker"], None, {}, 1)
        process.kill.assert_called_once()
        process.wait.assert_called_once()

        process = Mock(pid=123, returncode=9)
        process.poll.return_value = 9
        with (
            patch.object(subprocess, "Popen", return_value=process),
            self.assertRaises(subprocess.CalledProcessError) as error,
        ):
            run_preview.measure_worker(["worker"], None, {}, 1)
        self.assertEqual(9, error.exception.returncode)
        process.kill.assert_not_called()
        process.wait.assert_called_once()

    def test_sample_error_reaps_a_real_owned_worker(self):
        """A sampling error terminates and reaps a real child process."""
        process = subprocess.Popen(
            [sys.executable, "-c", "import time; time.sleep(10)"]
        )
        try:
            with (
                patch.object(subprocess, "Popen", return_value=process),
                patch.object(subprocess, "run", side_effect=OSError("sampling failed")),
                self.assertRaisesRegex(OSError, "sampling failed"),
            ):
                run_preview.measure_worker(process.args, None, {}, 1)
            self.assertIsNotNone(process.returncode)
        finally:
            if process.poll() is None:
                process.kill()
            process.wait()

    def test_zero_worker_rss_cannot_qualify(self):
        """A zero worker RSS fails the host memory requirement."""
        with self.assertRaisesRegex(AssertionError, "price"):
            workload.require_host_memory(1, {"price": 0})

    def test_native_cancellation_duration_boundary(self):
        """Cancellation passes at exactly one second and fails just beyond it."""
        self.assertEqual(1, workload.cancellation_elapsed(100, 101))
        with self.assertRaisesRegex(AssertionError, "cancellation"):
            workload.cancellation_elapsed(100, 101.001)

    def test_role_specific_host_rss_boundaries_in_kib(self):
        """API and per-role worker RSS limits are enforced at their KiB bounds."""
        workload.require_host_memory(
            2_097_152, {"price": 1_048_576, "volatility": 1_048_576}
        )
        with self.assertRaisesRegex(AssertionError, "API"):
            workload.require_host_memory(2_097_153, {"price": 1})
        with self.assertRaisesRegex(AssertionError, "volatility"):
            workload.require_host_memory(
                1, {"price": 1_048_576, "volatility": 1_048_577}
            )

    def test_direct_swing_preview_refuses_optimized_mode_before_checking(self):
        """Swing check entry points refuse to run under `python -O`."""
        sentinel = [
            "--pg-bin",
            "/missing/synthetic",
            "--dotnet",
            "/missing/synthetic/dotnet",
        ]
        commands = [
            ["tools.run_preview", "--gas-swing-check", *sentinel],
            ["tools.run_preview", "--gas-swing-workload-check", *sentinel],
            ["tools.check_gas_swing", "--workloads"],
        ]
        for command in commands:
            with self.subTest(command=command):
                result = subprocess.run(
                    [sys.executable, "-O", "-m", *command],
                    cwd=Path(__file__).resolve().parents[1],
                    capture_output=True,
                    text=True,
                    check=False,
                )
                self.assertNotEqual(0, result.returncode)
                self.assertIn("requires Python assertions", result.stderr)
                self.assertNotIn("PASS", result.stdout)
