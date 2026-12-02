"""The page assistant's credential key files that hosted provisioning writes (docs/ai-assistant.md §5.2, §11)."""

import json
import os
import stat
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
from uuid import uuid4

from tools.provision_hosted import credential_keys, prepare

KEYS = ("credential.key", "credential-retry.key")


class CredentialKeyChecks(unittest.TestCase):
    """Checks the credential key files that hosted provisioning writes."""

    def assert_private_keys(self, directory: Path):
        """Asserts both keys are distinct 32-byte files with mode 0600.

        Args:
            directory: Directory that holds the credential key files.
        """
        written = [(directory / name).read_bytes() for name in KEYS]
        self.assertEqual([len(key) for key in written], [32, 32])
        self.assertNotEqual(written[0], written[1])
        for name in KEYS:
            self.assertEqual(stat.S_IMODE((directory / name).stat().st_mode), 0o600)

    def test_a_new_installation_gets_both_key_files_with_its_other_private_files(self):
        """`prepare` writes both keys and seeds no clock rules by default."""
        with tempfile.TemporaryDirectory() as root:
            output = Path(root) / "pilot"
            prepare("https://pilot.synthetic.invalid", str(uuid4()), "2026c", output)
            self.assert_private_keys(output)
            self.assertNotIn(
                "INSERT INTO ref_data.clock_rules", (output / "seed.sql").read_text()
            )

    def test_explicit_clock_coverage_is_rendered_before_sealing(self):
        """Requested clock coverage is rendered after clock rules, before sealing."""
        with tempfile.TemporaryDirectory() as root:
            output = Path(root) / "pilot"

            def render(request: Path, target: Path):
                body = json.loads(request.read_text())
                self.assertEqual(
                    (body["from"], body["to"]), ("2026-01-01", "2028-01-01")
                )
                self.assertEqual(
                    {clock["code"] for clock in body["clocks"]}, {"utc", "pjm", "ercot"}
                )
                self.assertEqual(
                    {
                        clock["tzdbVersion"]
                        for clock in body["clocks"]
                        if clock["kind"] == "iana"
                    },
                    {"2026c"},
                )
                target.write_text("SELECT synthetic_capture_publication();\n")

            prepare(
                "https://pilot.synthetic.invalid",
                str(uuid4()),
                "2026c",
                output,
                clock_publication=("2026-01-01", "2028-01-01", render),
            )
            sql = (output / "seed.sql").read_text()
            self.assertLess(
                sql.index("INSERT INTO ref_data.clock_rules"),
                sql.index("SELECT synthetic_capture_publication"),
            )
            self.assertLess(
                sql.index("SELECT synthetic_capture_publication"),
                sql.index("UPDATE ref_data.revisions"),
            )

    def test_collection_requires_explicit_captured_clock_coverage(self):
        """`prepare` rejects a collection without explicit clock coverage."""
        with (
            tempfile.TemporaryDirectory() as root,
            self.assertRaisesRegex(ValueError, "clock coverage"),
        ):
            prepare(
                "https://pilot.synthetic.invalid",
                str(uuid4()),
                "2026c",
                Path(root) / "pilot",
                collection={},
            )

    def test_an_existing_installation_gets_just_the_two_files_for_the_api_account(self):
        """`credential_keys` adds only the two keys, owned by the given account."""
        with tempfile.TemporaryDirectory() as root:
            directory = Path(root)
            (directory / "host.json").write_text("{}")
            credential_keys(directory, os.getuid(), os.getgid())
            self.assert_private_keys(directory)
            self.assertEqual(
                {p.name for p in directory.iterdir()}, {"host.json", *KEYS}
            )
            self.assertEqual(
                {
                    ((directory / name).stat().st_uid, (directory / name).stat().st_gid)
                    for name in KEYS
                },
                {(os.getuid(), os.getgid())},
            )

    def test_an_existing_key_file_is_never_replaced(self):
        """`credential_keys` refuses to overwrite an existing key file."""
        for existing in KEYS:
            with self.subTest(existing=existing), tempfile.TemporaryDirectory() as root:
                directory = Path(root)
                (directory / existing).write_bytes(b"k" * 32)
                with self.assertRaises(FileExistsError):
                    credential_keys(directory, os.getuid(), os.getgid())
                self.assertEqual((directory / existing).read_bytes(), b"k" * 32)
                self.assertEqual([p.name for p in directory.iterdir()], [existing])

    def test_a_failure_while_writing_leaves_no_key_file(self):
        """A write failure during `credential_keys` leaves the directory empty."""
        with tempfile.TemporaryDirectory() as root:
            directory = Path(root)
            with (
                patch.object(
                    os, "fsync", side_effect=OSError("synthetic disk failure")
                ),
                self.assertRaises(OSError),
            ):
                credential_keys(directory, os.getuid(), os.getgid())
            self.assertEqual(list(directory.iterdir()), [])


if __name__ == "__main__":
    unittest.main()
