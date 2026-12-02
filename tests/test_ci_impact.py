"""Impact selection against synthetic changes and disposable Git history."""

import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
from tools.check_all import ALL_GROUPS, GROUPS
from tools.ci_impact import changed_paths, plan


class ImpactTests(unittest.TestCase):
    """Tests for check group selection from changed paths and events."""

    def groups(self, *paths, event: str = "pull_request"):
        """Returns the check groups `plan` selects for `paths` and `event`.

        Args:
            *paths: Changed repository paths to plan for.
            event: Workflow event that triggered the run.

        Returns:
            The `groups` list from the plan.
        """
        return plan(paths, event=event)["groups"]

    def test_documentation_and_site_only_need_repository_checks(self):
        """Selects only repository checks for docs and site edits."""
        for path in ("README.md", "docs/architecture.md", "site/index.html"):
            self.assertEqual(self.groups(path), ["repository"])

    def test_web_unit_tests_do_not_run_database_or_managed_checks(self):
        """Selects only repository and frontend checks for web unit tests."""
        self.assertEqual(
            self.groups("web/tests/amount-display.test.mjs"), ["repository", "frontend"]
        )

    def test_managed_test_edits_select_the_managed_checks(self):
        """Selects repository and managed checks for a managed check edit."""
        self.assertEqual(
            self.groups("tests/OpenEtrm.Rates.Checks/Program.cs"),
            ["repository", "managed"],
        )

    def test_managed_integration_helpers_select_every_consumer(self):
        """Selects every group for shared managed integration fixtures."""
        for path in (
            "tests/OpenEtrm.Api.Checks/GasBookingChecks.cs",
            "tests/OpenEtrm.MarketData.Checks/PpaAcceptanceFixture.cs",
            "tests/OpenEtrm.MarketData.Checks/MixedResolutionFixture.cs",
        ):
            self.assertEqual(self.groups(path), list(ALL_GROUPS))

    def test_browser_test_edits_select_their_consumers(self):
        """Maps each browser scenario edit to the groups that run it."""
        self.assertEqual(
            self.groups("tests/browser/swaps.mjs"),
            ["repository", "frontend", "standard", "trading"],
        )
        self.assertEqual(
            self.groups("tests/browser/assistant-panel.mjs"),
            ["repository", "assistant"],
        )
        self.assertEqual(
            self.groups("tests/browser/scheduled-authoring.mjs"),
            ["repository", "settlement"],
        )
        self.assertEqual(
            self.groups("tests/browser/risk.mjs"),
            ["repository", "frontend", "standard", "risk"],
        )
        self.assertEqual(
            self.groups("tests/browser/risk-closes.mjs"), ["repository", "risk"]
        )

    def test_combined_changes_union_consumers_in_stable_order(self):
        """Unions groups for several paths without duplicates, in stable order."""
        self.assertEqual(
            self.groups(
                "tests/browser/ppa.mjs",
                "web/tests/grid.test.mjs",
                "tests/browser/swaps.mjs",
                "tests/browser/ppa.mjs",
            ),
            ["repository", "frontend", "standard", "trading", "ppa"],
        )

    def test_web_runtime_checks_every_integration_consumer(self):
        """Selects frontend, database and all integration groups for web code."""
        selected = self.groups("web/src/amount-display.ts")
        self.assertEqual(selected, ["repository", "frontend", "database", *GROUPS])

    def test_unknown_and_cross_cutting_changes_run_everything(self):
        """Selects every group for unknown or cross-cutting paths."""
        for path in (
            "src/OpenEtrm.Shared/Temporal.cs",
            "db/migrations/0001_base.sql",
            ".github/workflows/ci.yml",
            "global.json",
            "deploy/compose.yaml",
            "tools/run_preview.py",
            "tests/browser/new-scenario.mjs",
            "docs/executable.py",
            "new-component/file.txt",
            "AGENTS.md",
            "LICENSE",
            "web/package-lock.json",
        ):
            with self.subTest(path=path):
                self.assertEqual(self.groups(path), list(ALL_GROUPS))

    def test_release_and_manual_runs_cannot_use_partial_verification(self):
        """Runs the full plan for push, manual and unexpected events."""
        for event in ("push", "workflow_dispatch", "unexpected"):
            self.assertEqual(
                self.groups("web/tests/grid.test.mjs", event=event), list(ALL_GROUPS)
            )
        self.assertEqual(self.groups("docs/plan.md", event="push"), list(ALL_GROUPS))
        self.assertEqual(
            self.groups("docs/plan.md", event="workflow_dispatch"), list(ALL_GROUPS)
        )
        self.assertTrue(plan(["docs/plan.md"], event="push")["full"])
        self.assertTrue(plan(["src/new.cs"], event="push")["full"])

    def test_all_gas_jobs_are_required_for_shared_changes_and_release(self):
        """Includes every gas job for shared code, gas tests and releases."""
        gas_jobs = {"gas", "gas-native", "gas-browser"}
        for event, path in (
            ("pull_request", "src/OpenEtrm.Api/Program.cs"),
            ("pull_request", "web/src/app.ts"),
            ("pull_request", "tests/browser/gas-operations.mjs"),
            ("push", "docs/plan.md"),
            ("workflow_dispatch", "docs/plan.md"),
        ):
            with self.subTest(event=event, path=path):
                self.assertTrue(gas_jobs.issubset(self.groups(path, event=event)))

    def test_missing_or_empty_diff_runs_everything(self):
        """Selects every group when the diff is missing or empty."""
        for paths in (None, []):
            self.assertEqual(
                plan(paths, event="pull_request")["groups"], list(ALL_GROUPS)
            )


class GitChangesTests(unittest.TestCase):
    """Tests for `changed_paths` against a disposable Git repository."""

    def setUp(self):
        """Creates a temporary repository with one baseline commit."""
        temporary = tempfile.TemporaryDirectory(prefix="openetrm-impact-")
        self.addCleanup(temporary.cleanup)
        self.repo = Path(temporary.name)
        self.git("init", "-q", "--initial-branch=master")
        self.git("config", "user.name", "Synthetic CI Check")
        self.git("config", "user.email", "ci@example.invalid")
        self.git("config", "commit.gpgsign", "false")
        self.git("config", "core.hooksPath", "/dev/null")
        self.write("README.md", "synthetic baseline")
        self.commit()
        self.base = self.git("rev-parse", "HEAD").strip()

    def git(self, *args):
        """Runs `git` in the temporary repository and returns its output.

        Args:
            *args: Arguments passed to `git`.

        Returns:
            The command's standard output text.
        """
        return subprocess.check_output(
            ["git", *args], cwd=self.repo, text=True, stderr=subprocess.PIPE
        )

    def write(self, path: str, value: str):
        """Writes `value` to `path` in the repository, creating parents.

        Args:
            path: File path relative to the repository root.
            value: Text content to write.
        """
        target = self.repo / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(value)

    def commit(self):
        """Commits all changes and returns the new `HEAD` revision.

        Returns:
            The full commit hash of the new `HEAD`.
        """
        self.git("add", "--all")
        self.git("commit", "-qm", "Synthetic change")
        return self.git("rev-parse", "HEAD").strip()

    def test_deletion_and_rename_include_old_and_new_paths(self):
        """Reports both the old and new path of a renamed file."""
        self.write("src/shared.cs", "synthetic")
        before = self.commit()
        (self.repo / "docs").mkdir()
        self.git("mv", "src/shared.cs", "docs/shared.md")
        after = self.commit()
        paths = changed_paths(self.repo, "push", {"before": before, "after": after})
        self.assertEqual(set(paths), {"src/shared.cs", "docs/shared.md"})
        self.assertTrue(plan(paths, event="push")["full"])

    def test_pull_request_checks_merge_result_and_target_branch_changes(self):
        """Includes topic and target branch changes in a pull request merge."""
        self.git("checkout", "-qb", "topic")
        self.write("docs/topic.md", "synthetic description")
        head = self.commit()
        self.git("checkout", "-q", "master")
        self.write("src/shared.cs", "synthetic target change")
        base = self.commit()
        self.git("merge", "--no-ff", "-qm", "Synthetic merge", "topic")
        paths = changed_paths(
            self.repo,
            "pull_request",
            {"pull_request": {"base": {"sha": base}, "head": {"sha": head}}},
        )
        self.assertEqual(set(paths), {"docs/topic.md", "src/shared.cs"})

    def test_multicommit_push_and_unusual_filenames_are_complete(self):
        """Reports every path across commits, including newline file names."""
        self.write("src/first.cs", "synthetic")
        self.commit()
        self.write("docs/a\nstrange name.md", "synthetic")
        after = self.commit()
        paths = changed_paths(self.repo, "push", {"before": self.base, "after": after})
        self.assertEqual(set(paths), {"src/first.cs", "docs/a\nstrange name.md"})

    def test_unrelated_checkout_cannot_qualify_only_its_documentation(self):
        """Returns no paths when the checkout is not the pull request head."""
        self.git("checkout", "-qb", "topic")
        self.write("src/runtime.cs", "synthetic topic runtime")
        head = self.commit()
        self.git("checkout", "-q", "master")
        self.write("docs/unrelated.md", "synthetic unrelated description")
        self.commit()
        paths = changed_paths(
            self.repo,
            "pull_request",
            {"pull_request": {"base": {"sha": self.base}, "head": {"sha": head}}},
        )
        self.assertIsNone(paths)

    def test_bad_missing_or_unavailable_revisions_fall_back_to_full(self):
        """Returns no paths for invalid, missing or unknown revisions."""
        for revision in ("0" * 40, "f" * 40, "--output=bad", "", None):
            with self.subTest(revision=revision):
                self.assertIsNone(
                    changed_paths(
                        self.repo, "push", {"before": revision, "after": self.base}
                    )
                )
        self.assertIsNone(changed_paths(self.repo, "pull_request", {}))

    def test_cli_emits_nonempty_matrix_and_release_admission(self):
        """Writes the selected groups and `full` flag to the CI output file."""
        self.write("docs/only.md", "synthetic")
        after = self.commit()
        event_file = self.repo / "event.json"
        for event, payload, groups, full in (
            ("push", {"before": self.base, "after": after}, list(ALL_GROUPS), "true"),
            (
                "pull_request",
                {"pull_request": {"base": {"sha": self.base}, "head": {"sha": after}}},
                ["repository"],
                "false",
            ),
        ):
            with self.subTest(event=event):
                event_file.write_text(json.dumps(payload))
                output = self.repo / (event + "-output")
                result = subprocess.run(
                    [sys.executable, "-m", "tools.ci_impact"],
                    cwd=self.repo,
                    text=True,
                    capture_output=True,
                    check=True,
                    env={
                        **os.environ,
                        "PYTHONPATH": str(ROOT),
                        "GITHUB_EVENT_NAME": event,
                        "GITHUB_EVENT_PATH": str(event_file),
                        "GITHUB_OUTPUT": str(output),
                    },
                )
                self.assertEqual(json.loads(result.stdout)["groups"], groups)
                self.assertIn(
                    "groups=" + json.dumps(groups, separators=(",", ":")) + "\n",
                    output.read_text(),
                )
                self.assertIn("full=" + full + "\n", output.read_text())


if __name__ == "__main__":
    unittest.main()
