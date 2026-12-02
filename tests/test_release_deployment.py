"""Synthetic release inputs; no Docker daemon, accounts or live deployment."""

import hashlib
import io
import json
import os
import shutil
import subprocess
import sys
import tarfile
import tempfile
import unittest
from pathlib import Path
from typing import Any, ClassVar

from tools import deploy_release as deploy
from tools import release_bundle as bundle

COMMIT = "a" * 40
REPOSITORY = "sample/pilot"


def digest(data: bytes):
    """Returns the SHA-256 hex digest of `data`.

    Args:
        data: Bytes to hash.

    Returns:
        The lowercase hexadecimal digest.
    """
    return hashlib.sha256(data).hexdigest()


def applied(memory: float | str, cpus: float | str, pids: float | str):
    """The limits as Docker records them in a container's HostConfig.

    Args:
        memory: Memory limit in bytes.
        cpus: CPU limit in whole CPUs.
        pids: Process count limit.

    Returns:
        The `Memory`, `NanoCpus` and `PidsLimit` HostConfig values.
    """
    return {
        "Memory": int(memory),
        "NanoCpus": round(float(cpus) * 10**9),
        "PidsLimit": int(pids),
    }


def archive(path: Path, entries: list[Any]):
    """Writes `entries` to a gzip tar at `path`; string values become symlinks.

    Args:
        path: Archive file to create.
        entries: `(name, value)` pairs; bytes become regular files and strings
            become symlink targets.
    """
    with tarfile.open(path, "w:gz", format=tarfile.USTAR_FORMAT) as output:
        for name, value in entries:
            item = tarfile.TarInfo(name)
            if isinstance(value, bytes):
                item.size = len(value)
                output.addfile(item, io.BytesIO(value))
            else:
                item.type = tarfile.SYMTYPE
                item.linkname = value
                output.addfile(item)


def release_entries(migration_count: int = 1):
    """Synthetic release bundle entries led by their matching manifest.

    Args:
        migration_count: Number of baseline migration files to include.

    Returns:
        `(name, bytes)` pairs starting with `release.json`.
    """
    files = {
        "compose.yaml": b"name: synthetic\n",
        "LICENSE": b"Synthetic fixture\n",
        "image.tar": b"owned synthetic image",
        "bootstrap.sql": b"SELECT 1;\n",
    }
    files.update(
        {
            f"migrations/{number:04d}_baseline.sql": b"BEGIN; COMMIT;\n"
            for number in range(1, migration_count + 1)
        }
    )
    manifest = {
        "version": 1,
        "repository": REPOSITORY,
        "commit": COMMIT,
        "runId": 17,
        "runAttempt": 1,
        "imageTag": "openetrm-release:" + COMMIT,
        "imageConfigSha256": "b" * 64,
        "files": {name: digest(data) for name, data in files.items()},
    }
    return [("release.json", json.dumps(manifest).encode()), *files.items()]


class BundleChecks(unittest.TestCase):
    """Release bundle unpacking, hashing and expansion limits."""

    def setUp(self):
        """Creates a temporary root with artifact and destination paths."""
        self.directory = tempfile.TemporaryDirectory()
        self.root = Path(self.directory.name)
        self.artifact = self.root / "release.tar.gz"
        self.destination = self.root / "unpacked"

    def tearDown(self):
        """Removes the temporary root."""
        self.directory.cleanup()

    def unpack(self, entries: list[tuple[str, bytes]]):
        """Archives `entries` and unpacks them for the expected source and run.

        Args:
            entries: `(name, bytes)` pairs to archive.

        Returns:
            The release manifest `bundle.unpack` admitted.
        """
        archive(self.artifact, entries)
        return bundle.unpack(self.artifact, self.destination, REPOSITORY, COMMIT, 17, 1)

    def test_complete_bundle_retains_exact_commit_and_bytes(self):
        """A complete bundle unpacks with its exact commit and image bytes."""
        manifest = self.unpack(release_entries())
        self.assertEqual(manifest["commit"], COMMIT)
        self.assertEqual(
            (self.destination / "image.tar").read_bytes(), b"owned synthetic image"
        )

    def test_bundle_with_current_migration_inventory_is_admitted(self):
        """A bundle carrying every current migration unpacks byte for byte."""
        migrations = list(
            (Path(__file__).resolve().parents[1] / "db/migrations").glob("*.sql")
        )
        entries = release_entries(migration_count=len(migrations))
        manifest = self.unpack(entries)
        self.assertEqual(len(manifest["files"]), len(migrations) + 4)
        for name, value in entries:
            self.assertEqual((self.destination / name).read_bytes(), value)

    def test_512_regular_files_are_admitted(self):
        """A bundle of exactly 512 regular files unpacks in full."""
        entries = release_entries(migration_count=507)
        self.assertEqual(len(entries), 512)
        self.unpack(entries)
        self.assertEqual(
            sum(path.is_file() for path in self.destination.rglob("*")), 512
        )

    def test_513th_regular_file_is_refused_before_its_body_is_written(self):
        """The 513th file is refused before any of its bytes are written."""
        entries = release_entries(migration_count=508)
        self.assertEqual(len(entries), 513)
        with self.assertRaisesRegex(bundle.ReleaseError, "expansion limit"):
            self.unpack(entries)
        self.assertFalse((self.destination / entries[-1][0]).exists())
        self.assertEqual(
            sum(path.is_file() for path in self.destination.rglob("*")), 512
        )

    def test_rejects_traversal_links_duplicates_and_unlisted_files(self):
        """Traversal paths, links, duplicates and unlisted files are refused."""
        for extra in [
            ("../escape", b"x"),
            ("/escape", b"x"),
            ("image.tar", b"x"),
            ("credentials.json", b"x"),
            ("link", "/etc/passwd"),
        ]:
            with self.subTest(extra=extra[0]), tempfile.TemporaryDirectory() as temp:
                artifact = Path(temp) / "input.tar.gz"
                archive(artifact, [*release_entries(), extra])
                with self.assertRaises(bundle.ReleaseError):
                    bundle.unpack(
                        artifact, Path(temp) / "out", REPOSITORY, COMMIT, 17, 1
                    )
                self.assertFalse((Path(temp) / "escape").exists())

    def test_rejects_changed_content(self):
        """A file whose bytes differ from the manifest hash is refused."""
        entries = [
            (name, b"changed" if name == "image.tar" else value)
            for name, value in release_entries()
        ]
        with self.assertRaisesRegex(bundle.ReleaseError, "hash"):
            self.unpack(entries)

    def test_rejects_wrong_source_and_run(self):
        """A manifest naming another repository, commit or run is refused."""
        for field, value in [
            ("repository", "other/pilot"),
            ("commit", "c" * 40),
            ("runId", 18),
            ("runAttempt", 2),
        ]:
            with self.subTest(field=field), tempfile.TemporaryDirectory() as temp:
                entries = release_entries()
                manifest = json.loads(entries[0][1])
                manifest[field] = value
                entries[0] = ("release.json", json.dumps(manifest).encode())
                artifact = Path(temp) / "input.tar.gz"
                archive(artifact, entries)
                with self.assertRaises(bundle.ReleaseError):
                    bundle.unpack(
                        artifact, Path(temp) / "out", REPOSITORY, COMMIT, 17, 1
                    )

    def test_new_or_modified_migration_requires_operator(self):
        """New or changed migrations or configuration require the operator."""
        manifest = self.unpack(release_entries())
        baseline = [
            {"name": "0001_baseline.sql", "sha256": digest(b"BEGIN; COMMIT;\n")}
        ]
        bundle.require_baseline(manifest, baseline, digest(b"name: synthetic\n"))
        for modified in [[], [{"name": "0001_baseline.sql", "sha256": "0" * 64}]]:
            with self.assertRaisesRegex(bundle.ReleaseError, "migration"):
                bundle.require_baseline(
                    manifest, modified, digest(b"name: synthetic\n")
                )
        with self.assertRaisesRegex(bundle.ReleaseError, "configuration"):
            bundle.require_baseline(manifest, baseline, "0" * 64)

    def test_expansion_is_bounded_before_writing_large_entry(self):
        """An entry over the byte limit is refused before it is written."""
        archive(self.artifact, [("image.tar", b"x" * 4096)])
        with self.assertRaisesRegex(bundle.ReleaseError, "limit"):
            bundle.unpack(
                self.artifact,
                self.destination,
                REPOSITORY,
                COMMIT,
                17,
                1,
                maximum_bytes=1024,
            )
        self.assertFalse((self.destination / "image.tar").exists())

    def test_docker_archive_rejects_foreign_tags_and_privileged_runtime(self):
        """The image archive is refused with a foreign tag or a root user."""
        config = {
            "architecture": "amd64",
            "os": "linux",
            "config": {
                "User": "1654:1654",
                "Entrypoint": [
                    "dotnet",
                    "/opt/openetrm/api/OpenEtrm.Api.dll",
                    "--hosted-pilot",
                ],
                "Labels": {
                    "org.opencontainers.image.revision": COMMIT,
                    "org.opencontainers.image.source": "https://github.com/"
                    + REPOSITORY,
                },
            },
        }
        image = self.root / "image.tar"

        def write(tags: list[str]):
            raw = json.dumps(config).encode()
            name = digest(raw) + ".json"
            with tarfile.open(image, "w", format=tarfile.USTAR_FORMAT) as output:
                for filename, data in [
                    (name, raw),
                    (
                        "manifest.json",
                        json.dumps(
                            [{"Config": name, "RepoTags": tags, "Layers": []}]
                        ).encode(),
                    ),
                ]:
                    item = tarfile.TarInfo(filename)
                    item.size = len(data)
                    output.addfile(item, io.BytesIO(data))
            return digest(raw)

        tag = "openetrm-release:" + COMMIT
        expected = write([tag])
        bundle.inspect_image(image, tag, expected, REPOSITORY, COMMIT)
        write([tag, "unrelated:latest"])
        with self.assertRaises(bundle.ReleaseError):
            bundle.inspect_image(image, tag, expected, REPOSITORY, COMMIT)
        config["config"]["User"] = "0"
        expected = write([tag])
        with self.assertRaises(bundle.ReleaseError):
            bundle.inspect_image(image, tag, expected, REPOSITORY, COMMIT)


class AdmissionChecks(unittest.TestCase):
    """Deployment admission rules, failure journaling and schema fingerprints."""

    def test_only_successful_push_of_exact_master_is_admitted(self):
        """Only a successful CI push of the exact master commit is admitted."""
        run = {
            "id": 17,
            "run_attempt": 1,
            "event": "push",
            "head_branch": "master",
            "head_sha": COMMIT,
            "status": "completed",
            "conclusion": "success",
            "path": ".github/workflows/ci.yml",
            "repository": {"full_name": REPOSITORY},
        }
        self.assertTrue(
            deploy.admitted_run(run, REPOSITORY, "master", "ci.yml", COMMIT)
        )
        for key, value in [
            ("event", "pull_request"),
            ("head_branch", "feature"),
            ("head_sha", "b" * 40),
            ("conclusion", "failure"),
            ("status", "in_progress"),
            ("path", ".github/workflows/other.yml"),
        ]:
            with self.subTest(key=key):
                self.assertFalse(
                    deploy.admitted_run(
                        {**run, key: value}, REPOSITORY, "master", "ci.yml", COMMIT
                    )
                )

    def test_failed_candidate_is_quarantined_and_interrupted_switch_blocks(self):
        """Current and quarantined commits are skipped; interrupted phases block."""
        self.assertEqual(
            deploy.next_action({"activeCommit": COMMIT}, COMMIT), "current"
        )
        self.assertEqual(
            deploy.next_action({"quarantined": [COMMIT]}, COMMIT), "quarantined"
        )
        for phase in ["switching", "checking", "blocked"]:
            with (
                self.subTest(phase=phase),
                self.assertRaisesRegex(bundle.ReleaseError, "recovery"),
            ):
                deploy.next_action({"phase": phase}, COMMIT)
        self.assertEqual(deploy.next_action({"phase": "idle"}, COMMIT), "discover")

    def test_attestation_verification_binds_workflow_ref_source_and_hosted_runner(self):
        """The attestation check pins workflow, ref, digest and hosted runners."""
        command = deploy.attestation_command(
            "/usr/bin/gh",
            Path("/tmp/owned"),
            Path("/tmp/bundle"),
            REPOSITORY,
            "master",
            "ci.yml",
            COMMIT,
        )
        for expected in [
            "--bundle",
            "--repo",
            "--signer-workflow",
            "--source-ref",
            "--source-digest",
            "--deny-self-hosted-runners",
        ]:
            self.assertIn(expected, command)
        self.assertEqual(
            command[command.index("--source-ref") + 1], "refs/heads/master"
        )
        self.assertEqual(command[command.index("--source-digest") + 1], COMMIT)

    def test_a_failure_journals_only_its_classification(self):
        """A failure line names only the error class, never its message."""
        # Provider and database output, cookies and private configuration stay out of the journal.
        for error in [
            deploy.InfrastructureError("private detail"),
            deploy.ReleaseError("private detail"),
            OSError("private detail"),
        ]:
            with self.subTest(error=type(error).__name__):
                self.assertEqual(
                    deploy.failure_line(error),
                    "DEPLOYMENT_FAILED " + type(error).__name__,
                )

    def test_schema_fingerprint_ignores_only_the_dump_restrict_key_and_header_versions(
        self,
    ):
        """The fingerprint ignores only the restrict key and version headers."""

        def dump(
            key: bytes, version: bytes, body: bytes = b"CREATE TABLE t(id int);\n"
        ):
            return (
                b"--\n-- PostgreSQL database dump\n--\n\n\\restrict " + key + b"\n\n"
                b"-- Dumped from database version " + version + b"\n"
                b"-- Dumped by pg_dump version "
                + version
                + b"\n\n"
                + body
                + b"\n--\n-- PostgreSQL database dump complete\n--\n\n\\unrestrict "
                + key
                + b"\n\n"
            )

        fingerprint = deploy.schema_fingerprint
        first = dump(b"alpha", b"18.6 (Synthetic 18.6-1)")
        self.assertEqual(
            fingerprint(first), fingerprint(dump(b"beta", b"18.7 (Synthetic 18.7-2)"))
        )
        self.assertNotEqual(
            fingerprint(first), fingerprint(first.replace(b"int", b"text"))
        )
        # After the header the same lines are schema content, here inside a function's string literal.
        for line in (
            b"-- Dumped from database version 1",
            b"-- Dumped by pg_dump version 1",
            b"\\restrict 1",
            b"\\unrestrict 1",
            b"-- Dumped from database version 1\n-- Dumped by pg_dump version 1",
        ):
            with self.subTest(line=line):
                literal = (
                    b"CREATE FUNCTION f() RETURNS text LANGUAGE sql AS $$SELECT '\n"
                    + line
                    + b"\n'$$;\n"
                )
                self.assertNotEqual(
                    fingerprint(dump(b"alpha", b"18.6", literal)),
                    fingerprint(dump(b"alpha", b"18.6", literal.replace(b"1", b"2"))),
                )

    def test_schema_fingerprint_refuses_a_dump_it_does_not_recognize(self):
        """A dump with unrecognized framing is refused."""
        valid = (
            b"--\n-- PostgreSQL database dump\n--\n\n\\restrict alpha\n\n"
            b"-- Dumped from database version 18.6\n-- Dumped by pg_dump version 18.6\n\n"
            b"CREATE TABLE t(id int);\n\n--\n-- PostgreSQL database dump complete\n--\n\n\\unrestrict alpha\n\n"
        )
        deploy.schema_fingerprint(valid)
        for name, data in {
            "empty": b"",
            "text before the header": b"\n" + valid,
            "no server version": valid.replace(
                b"-- Dumped from database version 18.6\n", b""
            ),
            "no pg_dump version": valid.replace(
                b"-- Dumped by pg_dump version 18.6\n", b""
            ),
            "no restrict key": valid.replace(b"\\restrict alpha\n\n", b""),
            "another closing key": valid.replace(
                b"\\unrestrict alpha", b"\\unrestrict beta"
            ),
            "text after the end": valid + b"CREATE TABLE u(id int);\n",
            "carriage returns": valid.replace(b"\n", b"\r\n"),
        }.items():
            with self.subTest(name), self.assertRaises(deploy.ReleaseError):
                deploy.schema_fingerprint(data)


class ApiResourceChecks(unittest.TestCase):
    """Rendered and recorded API container resource limits."""

    complete: ClassVar[dict] = {"mem_limit": "2684354560", "cpus": 2, "pids_limit": 128}

    @staticmethod
    def resources(**api):
        """Returns the resource limits of a Compose API service with `api` keys.

        Args:
            **api: Compose settings of the `api` service.

        Returns:
            The limits `deploy.api_resources` derives from the service.
        """
        return deploy.api_resources({"services": {"api": api}})

    def test_positive_whole_limits_are_the_containers_limits(self):
        """Positive whole limits become the container's recorded limits."""
        self.assertEqual(self.resources(**self.complete), applied("2684354560", 2, 128))
        self.assertEqual(
            self.resources(mem_limit=2684354560, cpus=1.5, pids_limit=96),
            applied(2684354560, 1.5, 96),
        )

    def test_absent_zero_negative_unit_and_boolean_limits_are_refused(self):
        """Zero, negative, unit, boolean or Swarm-only limits are refused."""
        for name, value in [
            ("mem_limit", "0"),
            ("mem_limit", -1),
            ("mem_limit", "3g"),
            ("mem_limit", True),
            ("cpus", 0),
            ("cpus", "0.0"),
            ("cpus", -2),
            ("cpus", True),
            ("pids_limit", 0),
            ("pids_limit", -1),
            ("pids_limit", True),
        ]:
            with (
                self.subTest(**{name: value}),
                self.assertRaisesRegex(deploy.ReleaseError, "resource limits"),
            ):
                self.resources(**{**self.complete, name: value})
        # A limit stated only for Swarm placement is not the Compose container's limit.
        with self.assertRaisesRegex(deploy.ReleaseError, "resource limits"):
            self.resources(
                cpus=2,
                pids_limit=128,
                deploy={"resources": {"limits": {"memory": "2684354560"}}},
            )

    def test_processors_match_within_a_thousandth_and_memory_and_processes_exactly(
        self,
    ):
        """CPUs match within a thousandth; memory and processes match exactly."""
        expected = applied(2684354560, 4.3, 128)

        def recorded(**host):
            deploy.require_resources({"HostConfig": {**expected, **host}}, expected)

        recorded(NanoCpus=4300000256)  # Compose computes NanoCPUs in single precision.
        for host in [
            {"NanoCpus": 4302000000},
            {"Memory": 2684354561},
            {"PidsLimit": 127},
            {"PidsLimit": None},
        ]:
            with (
                self.subTest(**host),
                self.assertRaisesRegex(deploy.ReleaseError, "resource limits"),
            ):
                recorded(**host)


# Exercise the real orchestration with synthetic API/daemon responses. No live services.
import urllib.error
from unittest.mock import patch


class PowerLoss(BaseException):
    """A simulated power loss that interrupts a deployment."""


class EgressFenceChecks(unittest.TestCase):
    """The page assistant's egress fence (docs/hosted-pilot.md): its persisted file, its live rules and the bridge they name."""

    HOOK = "type filter hook forward priority -200; policy accept;"
    RULES: ClassVar[list] = [
        'iifname "br-0123456789ab" oifname != "br-0123456789ab" ct state established,related counter accept',
        'iifname "br-0123456789ab" oifname != "br-0123456789ab" tcp dport 443 counter accept',
        'iifname "br-0123456789ab" oifname != "br-0123456789ab" counter drop',
    ]

    def setUp(self):
        """Writes a persisted fence file and the matching live chain and network."""
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.file = Path(self.temporary.name) / "egress.nft"
        self.file.write_text("synthetic persisted fence\n")
        self.network = {"Id": "0123456789ab" + "c" * 52, "Options": {}}
        self.live = [
            "table inet openetrm_egress {",
            "chain api_egress {",
            self.HOOK,
            *(
                rule.replace(" counter ", " counter packets 3 bytes 180 ")
                for rule in self.RULES
            ),
            "}",
            "}",
        ]

    def command(self, args, **kwargs):
        """Answers the fence's `nft` and `docker network inspect` calls.

        Args:
            args: Command line the fence runs.
            **kwargs: Ignored subprocess options.

        Returns:
            The live chain listing or the network inspection as bytes.
        """
        if args == ["nft", "list", "chain", "inet", "openetrm_egress", "api_egress"]:
            return "\n".join(self.live).encode()
        if args == ["docker", "network", "inspect", "synthetic-ingress"]:
            return json.dumps([self.network]).encode()
        self.fail("unexpected command: " + repr(args))

    def guarded(self, **changes):
        """Runs `egress_fence` with the recorded guard settings and `changes`.

        Args:
            **changes: `egressGuard` settings that override the recorded ones.
        """
        settings = {
            "ingressNetwork": "synthetic-ingress",
            "egressGuard": {
                "file": str(self.file),
                "sha256": digest(self.file.read_bytes()),
                "bridge": "br-0123456789ab",
                "rules": self.RULES,
                **changes,
            },
        }
        with patch.object(deploy, "command", self.command):
            deploy.egress_fence(settings)

    def test_recorded_rules_live_on_the_ingress_networks_bridge_pass(self):
        """The recorded rules live on the ingress network's bridge are accepted."""
        self.guarded()

    def test_a_recreated_network_changed_rules_or_file_are_refused(self):
        """A recreated network, changed live rules or changed file are refused."""
        self.network = {"Id": "fedcba987654" + "c" * 52, "Options": {}}
        with self.assertRaisesRegex(deploy.ReleaseError, "another bridge"):
            self.guarded()
        self.network = {"Id": "0123456789ab" + "c" * 52, "Options": {}}
        self.live[3] = self.live[3].replace("established,related", "new")
        with self.assertRaisesRegex(deploy.ReleaseError, "live egress fence changed"):
            self.guarded()
        with self.assertRaisesRegex(
            deploy.ReleaseError, "persisted egress fence changed"
        ):
            self.guarded(sha256="0" * 64)

    def test_a_named_bridge_is_the_networks_configured_name(self):
        """A bridge named in the network options is matched by that name."""
        self.network = {
            "Id": "fedcba987654" + "c" * 52,
            "Options": {"com.docker.network.bridge.name": "br-0123456789ab"},
        }
        self.guarded()

    def test_a_serving_api_naming_a_provider_check_endpoint_is_refused(self):
        """A serving API with a provider check endpoint variable is refused."""
        actual = {
            "Image": "sha256:" + "b" * 64,
            "State": {"Running": True},
            "Config": {
                "User": "1654:1654",
                "Env": [
                    "OPENETRM_HOSTED_CONFIG=/run/private/host.json",
                    "OPENETRM_PROVIDER_CHECK_ENDPOINT=http://127.0.0.1:9",
                ],
            },
        }
        with self.assertRaisesRegex(deploy.ReleaseError, "check endpoint"):
            deploy.require_actual(actual, {}, actual["Image"])

    def test_a_serving_api_naming_an_issue_tracker_check_endpoint_is_refused(self):
        """A serving API with an issue tracker check endpoint variable is refused."""
        actual = {
            "Image": "sha256:" + "b" * 64,
            "State": {"Running": True},
            "Config": {
                "User": "1654:1654",
                "Env": [
                    "OPENETRM_HOSTED_CONFIG=/run/private/host.json",
                    "OPENETRM_ISSUE_TRACKER_CHECK_ENDPOINT=http://127.0.0.1:9",
                ],
            },
        }
        with self.assertRaisesRegex(deploy.ReleaseError, "check endpoint"):
            deploy.require_actual(actual, {}, actual["Image"])


class StateMachineChecks(unittest.TestCase):
    """Deployment orchestration against synthetic API and daemon responses."""

    def setUp(self):
        """Writes synthetic state, environment and release, and patches all I/O."""
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)
        self.private = self.root / "private"
        (self.private / "application").mkdir(parents=True)
        (self.private / "application/host.json").write_text(
            json.dumps({"trustedProxyNetwork": "192.0.2.1/32"})
        )
        self.env = self.root / "compose.env"
        self.old_image, self.new_image = "sha256:" + "c" * 64, "sha256:" + "b" * 64
        self.values = {
            "STATE_ROOT": str(self.root / "state"),
            "PRIVATE_ROOT": str(self.private),
            "API_IMAGE": self.old_image,
            "GATEWAY_ADDRESS": "192.0.2.2",
            "GATEWAY_PORT": "18080",
            "DEPLOYMENT_PROJECT": "synthetic",
            "DATABASE_CONTAINER": "synthetic-db",
            "API_CONTAINER": "synthetic-api",
        }
        deploy.write_environment(self.env, self.values)
        self.settings = {
            "stateDirectory": str(self.root),
            "environmentFile": str(self.env),
            "composeFile": str(self.root / "compose.yaml"),
            "repository": REPOSITORY,
            "branch": "master",
            "workflow": "ci.yml",
            "gh": "/synthetic/gh",
            "composeSha256": digest(b"name: synthetic\n"),
            "applicationStateRoot": self.values["STATE_ROOT"],
            "privateRoot": str(self.private),
            "apiContainer": "synthetic-api",
            "databaseContainer": "synthetic-db",
            "publicOrigin": "https://synthetic.invalid",
            "ingressNetwork": "synthetic-ingress",
            "databaseNetwork": "synthetic-database",
            "candidatePort": 18081,
            "project": "synthetic",
            "gatewayAddress": "192.0.2.2",
            "gatewayPort": 18080,
        }
        deploy.atomic_json(
            self.root / "state.json",
            {"phase": "idle", "activeCommit": "d" * 40, "activeImage": self.old_image},
        )
        self.artifact = self.root / "input.tar.gz"
        archive(self.artifact, release_entries())
        self.run_record = {
            "id": 17,
            "run_attempt": 1,
            "event": "push",
            "head_branch": "master",
            "head_sha": COMMIT,
            "status": "completed",
            "conclusion": "success",
            "path": ".github/workflows/ci.yml",
            "repository": {"full_name": REPOSITORY},
        }
        self.candidate_exists = False
        self.live_image = self.old_image
        self.promotions = 0
        self.created = 0
        self.head_reads = 0
        self.supersede = False
        self.fail_candidate = False
        self.forced_head = None
        self.power_loss = None
        self.busy_collector = False
        self.transient_download = False
        self.api_resources = {"mem_limit": "2147483648", "cpus": 1.5, "pids_limit": 96}
        self.candidate_drift = {}
        self.serving_drift = {}
        self.commands = []
        for name, replacement in [
            ("command", self.command),
            ("api", self.api),
            ("download", self.download),
            ("http_checks", self.http),
            ("inspect_image", lambda *a: None),
        ]:
            self.enterContext(patch.object(deploy, name, replacement))
        self.enterContext(patch.object(deploy.os, "chown", lambda *a: None))
        self.enterContext(patch.object(deploy.time, "sleep", lambda *a: None))
        self.enterContext(
            patch.object(
                deploy.Deployment,
                "baseline",
                lambda self: {
                    "migrations": [
                        {
                            "name": "0001_baseline.sql",
                            "sha256": digest(b"BEGIN; COMMIT;\n"),
                        }
                    ]
                },
            )
        )

    def state(self):
        """Returns the persisted deployment state.

        Returns:
            The decoded `state.json`.
        """
        return json.loads((self.root / "state.json").read_text())

    def download(self, url: str, target, maximum):
        """Copies the synthetic bundle or attestation, or fails transiently.

        Args:
            url: Asset URL; ignored.
            target: File to write; a `.sigstore.json` target receives `{}`.
            maximum: Byte limit; ignored.

        Raises:
            URLError: When a transient download failure is simulated.
        """
        if self.transient_download:
            raise urllib.error.URLError("synthetic temporary outage")
        if str(target).endswith(".sigstore.json"):
            Path(target).write_text("{}")
        else:
            shutil.copyfile(self.artifact, target)

    def api(self, repository, suffix: str):
        """Answers the repository API reads for commits, releases and runs.

        Args:
            repository: Repository read; must be the synthetic one.
            suffix: API path after the repository.

        Returns:
            The synthetic commit, release, workflow runs or run attempt.
        """
        self.assertEqual(repository, REPOSITORY)
        if suffix.startswith("commits/"):
            self.head_reads += 1
            return {
                "sha": self.forced_head
                or ("e" * 40 if self.supersede and self.head_reads > 1 else COMMIT)
            }
        if suffix.startswith("releases/tags/"):
            return {
                "draft": False,
                "prerelease": False,
                "tag_name": "deploy-" + COMMIT,
                "assets": [
                    {
                        "name": name,
                        "size": 100,
                        "browser_download_url": "https://github.com/"
                        + REPOSITORY
                        + "/releases/download/deploy-"
                        + COMMIT
                        + "/"
                        + name,
                    }
                    for name in [deploy.BUNDLE_NAME, deploy.ATTESTATION_NAME]
                ],
            }
        if suffix.startswith("actions/workflows/"):
            return {"workflow_runs": [self.run_record]}
        if suffix == "actions/runs/17/attempts/1":
            return self.run_record
        self.fail("unexpected API read: " + suffix)

    def http(self, origin, *, port=None, certificate=None):
        """Checks readiness calls; candidate checks see the old serving image.

        Args:
            origin: Public origin; must be the synthetic one.
            port: Local candidate port, or None for the serving origin.
            certificate: CA certificate path; ignored.

        Raises:
            ReleaseError: When a candidate readiness failure is simulated.
        """
        self.assertEqual(origin, "https://synthetic.invalid")
        if port is not None:
            self.assertEqual(port, 18081)
            self.assertEqual(deploy.environment(self.env)["API_IMAGE"], self.old_image)
            if self.fail_candidate:
                raise deploy.ReleaseError("synthetic candidate readiness failure")

    def command(self, args, **kwargs):
        """Simulates the `gh` and Docker commands the deployer runs, recording each.

        Args:
            args: Command line the deployer runs.
            **kwargs: Ignored subprocess options.

        Returns:
            The command's synthetic output as bytes.

        Raises:
            InfrastructureError: When the candidate container is inspected but
                does not exist.
            PowerLoss: When a power loss is simulated at the configured step.
        """
        self.commands.append(args)
        if args[:2] == ["/synthetic/gh", "attestation"]:
            return json.dumps(
                [
                    {
                        "verificationResult": {
                            "statement": {
                                "predicate": {
                                    "runDetails": {
                                        "metadata": {
                                            "invocationId": "https://github.com/"
                                            + REPOSITORY
                                            + "/actions/runs/17/attempts/1"
                                        }
                                    }
                                }
                            }
                        }
                    }
                ]
            ).encode()
        if args[:3] == ["docker", "ps", "-aq"]:
            if any(value.startswith("ancestor=") for value in args):
                return b""
            return (
                ("f" * (64 if "--no-trunc" in args else 12))
                if self.candidate_exists
                else ""
            ).encode()
        if args[:3] == ["docker", "ps", "-q"]:
            return b"owned-collector" if self.busy_collector else b""
        if args[:3] == ["docker", "network", "inspect"]:
            return json.dumps(
                [{"IPAM": {"Config": [{"Gateway": "192.0.2.3"}]}}]
            ).encode()
        if args[:3] == ["docker", "image", "inspect"]:
            return json.dumps(
                [
                    {
                        "Id": self.new_image,
                        "Config": {
                            "Labels": {
                                "org.opencontainers.image.revision": COMMIT,
                                "org.opencontainers.image.source": "https://github.com/"
                                + REPOSITORY,
                            }
                        },
                    }
                ]
            ).encode()
        if args[:3] == ["docker", "image", "rm"]:
            return b""
        if args[:2] == ["docker", "inspect"]:
            name = args[2]
            if name == "synthetic-db":
                value = {
                    "Id": "owned-db",
                    "State": {"StartedAt": "unchanged", "Running": True},
                }
            elif name == "synthetic-api":
                # Compose applies the rendered limits when it promotes; the earlier container ran under the earlier ones.
                limits = (
                    applied(
                        self.api_resources["mem_limit"],
                        self.api_resources["cpus"],
                        self.api_resources["pids_limit"],
                    )
                    if self.live_image == self.new_image
                    else applied("1073741824", 2, 128)
                )
                value = {
                    "Image": self.live_image,
                    "State": {"Running": True},
                    "HostConfig": {
                        "ReadonlyRootfs": True,
                        "PortBindings": {
                            "8080/tcp": [{"HostIp": "192.0.2.2", "HostPort": "18080"}]
                        },
                        **limits,
                        **self.serving_drift,
                    },
                    "NetworkSettings": {
                        "Networks": {"synthetic-database": {}, "synthetic-ingress": {}}
                    },
                    "Mounts": [
                        {
                            "Type": "bind",
                            "Source": str(self.private) + "/application",
                            "Destination": "/run/private",
                            "RW": False,
                        },
                        {
                            "Type": "bind",
                            "Source": self.values["STATE_ROOT"] + "/application",
                            "Destination": "/var/lib/openetrm",
                            "RW": True,
                        },
                    ],
                }
            else:
                if not self.candidate_exists:
                    raise deploy.InfrastructureError(
                        "synthetic container does not exist"
                    )
                flags = self.candidate_args
                value = {
                    "Config": {"Labels": {"io.openetrm.deployment-candidate": COMMIT}},
                    "State": {"Running": True},
                    "HostConfig": {
                        **applied(
                            *(
                                flags[flags.index(flag) + 1]
                                for flag in ["--memory", "--cpus", "--pids-limit"]
                            )
                        ),
                        **self.candidate_drift,
                    },
                }
            value.setdefault("Config", {"User": "1654:1654"})
            return json.dumps([value]).encode()
        if args[:2] == ["docker", "load"]:
            return b""
        if args[:2] == ["docker", "save"]:
            Path(args[args.index("-o") + 1]).write_bytes(b"synthetic exported image")
            return b""
        if args[:2] == ["docker", "create"]:
            self.assertFalse(self.candidate_exists)
            self.assertIn("127.0.0.1:18081:8080", args)
            self.candidate_exists = True
            self.created += 1
            self.candidate_args = args
            if self.power_loss == "created":
                self.power_loss = None
                raise PowerLoss()
            return ("f" * 64).encode()
        if args[:2] == ["docker", "start"]:
            return b""
        if args[:2] == ["docker", "rm"]:
            self.assertEqual(args[-1], "f" * 64)
            self.candidate_exists = False
            return b""
        if args[:2] == ["docker", "compose"]:
            if "config" in args:
                process = {
                    "read_only": True,
                    "cap_drop": ["ALL"],
                    "tmpfs": ["/tmp:size=64m,mode=1777"],
                    "security_opt": ["no-new-privileges:true"],
                }
                return json.dumps(
                    {
                        "name": "synthetic",
                        "services": {
                            "api": {
                                **process,
                                **self.api_resources,
                                "container_name": "synthetic-api",
                                "ports": [
                                    {
                                        "host_ip": "192.0.2.2",
                                        "published": "18080",
                                        "target": 8080,
                                        "protocol": "tcp",
                                    }
                                ],
                                "networks": {"database": {}, "web_ingress": {}},
                                "volumes": [
                                    {
                                        "source": str(self.private) + "/application",
                                        "target": "/run/private",
                                        "read_only": True,
                                    },
                                    {
                                        "source": self.values["STATE_ROOT"]
                                        + "/application",
                                        "target": "/var/lib/openetrm",
                                    },
                                ],
                            },
                            "database": {"container_name": "synthetic-db"},
                            "collector": {
                                **process,
                                "networks": {"database": {}, "collection_egress": {}},
                            },
                        },
                        "networks": {"database": {"internal": True}},
                    }
                ).encode()
            if self.power_loss == "before-switch":
                self.power_loss = None
                raise PowerLoss()
            self.promotions += 1
            self.live_image = self.new_image
            if self.power_loss == "after-switch":
                self.power_loss = None
                raise PowerLoss()
            return b""
        self.fail("unexpected command: " + repr(args))

    def test_success_preflights_before_exact_image_promotion(self):
        """A release preflights, promotes once and is current on the next run."""
        deploy.Deployment(self.settings).run()
        self.assertEqual(self.promotions, 1)
        self.assertFalse(self.candidate_exists)
        self.assertEqual(self.state()["activeCommit"], COMMIT)
        self.assertEqual(
            deploy.environment(self.env), {**self.values, "API_IMAGE": self.new_image}
        )
        deploy.Deployment(self.settings).run()
        self.assertEqual(self.promotions, 1)

    def test_failed_preflight_never_changes_serving_environment_and_is_quarantined(
        self,
    ):
        """A failed preflight leaves serving unchanged and quarantines the commit."""
        self.fail_candidate = True
        with self.assertRaises(deploy.ReleaseError):
            deploy.Deployment(self.settings).run()
        self.assertEqual(deploy.environment(self.env), self.values)
        self.assertEqual(self.promotions, 0)
        self.assertFalse(self.candidate_exists)
        deploy.Deployment(self.settings).run()
        self.assertEqual(self.created, 1)

    def test_transient_fetch_failure_can_retry_same_commit(self):
        """A transient download failure retries the same commit after backoff."""
        self.transient_download = True
        with self.assertRaises(urllib.error.URLError):
            deploy.Deployment(self.settings).run()
        self.assertNotIn(COMMIT, self.state().get("quarantined", []))
        self.assertEqual(self.promotions, 0)
        self.transient_download = False
        with patch.object(
            deploy.time, "time", return_value=self.state()["retryAfter"] + 1
        ):
            deploy.Deployment(self.settings).run()
        self.assertEqual(self.promotions, 1)

    def test_active_collector_defers_then_same_commit_deploys(self):
        """A running collector defers deployment without quarantining the commit."""
        self.busy_collector = True
        deploy.Deployment(self.settings).run()
        self.assertEqual(self.promotions, 0)
        self.assertNotIn(COMMIT, self.state().get("quarantined", []))
        self.busy_collector = False
        deploy.Deployment(self.settings).run()
        self.assertEqual(self.promotions, 1)

    def test_new_head_during_preflight_preserves_current_app(self):
        """A newer head during preflight leaves the serving application unchanged."""
        self.supersede = True
        deploy.Deployment(self.settings).run()
        self.assertEqual(self.promotions, 0)
        self.assertEqual(deploy.environment(self.env), self.values)
        self.assertFalse(self.candidate_exists)

    def test_power_loss_after_create_is_cleaned_before_retry(self):
        """A candidate left by a power loss is removed before the retry deploys."""
        self.power_loss = "created"
        with self.assertRaises(PowerLoss):
            deploy.Deployment(self.settings).run()
        self.assertTrue(self.candidate_exists)
        deploy.Deployment(self.settings).run()
        self.assertEqual(self.promotions, 1)
        self.assertFalse(self.candidate_exists)

    def test_gateway_environment_drift_is_rejected_before_loading_or_creating(self):
        """A drifted gateway address is refused before loading or creating."""
        deploy.write_environment(
            self.env, {**self.values, "GATEWAY_ADDRESS": "0.0.0.0"}
        )
        with self.assertRaisesRegex(deploy.ReleaseError, "environment drift"):
            deploy.Deployment(self.settings).run()
        self.assertFalse(
            any(
                args[:2] in [["docker", "load"], ["docker", "create"]]
                for args in self.commands
            )
        )
        self.assertEqual(self.promotions, 0)

    def test_candidate_runs_under_the_rendered_api_resource_limits(self):
        """The candidate is created with the rendered API resource limits."""
        deploy.Deployment(self.settings).run()
        args = self.candidate_args
        self.assertEqual(
            [
                args[args.index(flag) + 1]
                for flag in ["--memory", "--cpus", "--pids-limit"]
            ],
            ["2147483648", "1.5", "96"],
        )

    def test_api_without_explicit_resource_limits_is_rejected_before_loading_or_creating(
        self,
    ):
        """A missing API resource limit is refused before loading or creating."""
        complete = self.api_resources
        for name in complete:
            with self.subTest(missing=name):
                # Each iteration starts from its own owned state.
                deploy.write_environment(self.env, self.values)
                deploy.atomic_json(
                    self.root / "state.json",
                    {
                        "phase": "idle",
                        "activeCommit": "d" * 40,
                        "activeImage": self.old_image,
                    },
                )
                self.live_image = self.old_image
                self.commands = []
                self.api_resources = {
                    key: value for key, value in complete.items() if key != name
                }
                with self.assertRaisesRegex(deploy.ReleaseError, "resource limits"):
                    deploy.Deployment(self.settings).run()
                self.assertFalse(
                    any(
                        args[:2] in [["docker", "load"], ["docker", "create"]]
                        for args in self.commands
                    )
                )
                self.assertEqual(self.promotions, 0)

    def test_a_candidate_the_host_records_under_other_limits_backs_off_without_quarantining_the_head(
        self,
    ):
        """A candidate recorded under other limits backs off without quarantine."""
        # The rendered limits were already validated, so a candidate under others points at the host, not the release.
        self.candidate_drift = {"Memory": 1073741824}
        with self.assertRaises(deploy.HostResourceMismatch) as raised:
            deploy.Deployment(self.settings).run()
        self.assertIsInstance(raised.exception, deploy.InfrastructureError)
        # The journal tells this cause from other infrastructure failures and names the differing limit.
        self.assertEqual(
            deploy.failure_line(raised.exception),
            "DEPLOYMENT_FAILED HostResourceMismatch: the host records the "
            "candidate under other limits than the rendered API: Memory 1073741824 (rendered 2147483648)",
        )
        self.assertFalse(any(args[:2] == ["docker", "start"] for args in self.commands))
        self.assertFalse(self.candidate_exists)
        self.assertEqual(self.promotions, 0)
        self.assertNotIn(COMMIT, self.state().get("quarantined", []))
        self.assertGreater(self.state()["retryAfter"], 0)

    def test_a_promoted_api_under_other_limits_blocks_for_operator_recovery(self):
        """A promoted API recorded under other limits blocks for recovery."""
        self.serving_drift = {"PidsLimit": 128}
        with self.assertRaisesRegex(deploy.ReleaseError, "resource limits"):
            deploy.Deployment(self.settings).run()
        self.assertEqual(self.promotions, 1)
        self.assertEqual(self.state()["phase"], "blocked")

    def test_stale_preflight_is_cleaned_even_when_head_returns_to_active_commit(self):
        """A stale candidate is removed even when head returns to the active commit."""
        self.power_loss = "created"
        with self.assertRaises(PowerLoss):
            deploy.Deployment(self.settings).run()
        self.forced_head = "d" * 40
        deploy.Deployment(self.settings).run()
        self.assertFalse(self.candidate_exists)
        self.assertEqual(self.created, 1)
        self.assertEqual(self.promotions, 0)

    def test_recovery_confirms_absence_after_candidate_was_deleted_before_receipt(self):
        """Recovery clears a recorded candidate that no longer exists."""
        self.power_loss = "before-switch"
        with self.assertRaises(PowerLoss):
            deploy.Deployment(self.settings).run()
        state = self.state()
        state["candidateId"] = "f" * 64
        deploy.atomic_json(self.root / "state.json", state)
        self.assertFalse(self.candidate_exists)
        deploy.Deployment(self.settings).recover()
        self.assertIsNone(self.state()["candidateId"])
        self.assertEqual(self.state()["phase"], "idle")

    def test_power_loss_around_switch_requires_explicit_recovery(self):
        """A power loss around the switch blocks runs until explicit recovery."""
        for phase in ["before-switch", "after-switch"]:
            with self.subTest(phase=phase):
                # Each iteration starts from its own owned state.
                deploy.write_environment(self.env, self.values)
                deploy.atomic_json(
                    self.root / "state.json",
                    {"phase": "idle", "activeCommit": "d" * 40},
                )
                self.live_image = self.old_image
                self.power_loss = phase
                with self.assertRaises(PowerLoss):
                    deploy.Deployment(self.settings).run()
                before = self.promotions
                with self.assertRaisesRegex(deploy.ReleaseError, "recovery"):
                    deploy.Deployment(self.settings).run()
                self.assertEqual(self.promotions, before)
                deploy.Deployment(self.settings).recover()
                self.assertEqual(self.state()["phase"], "idle")
                self.assertEqual(
                    deploy.environment(self.env)["API_IMAGE"], self.live_image
                )

    def test_recovery_rejects_drifted_serving_boundaries(self):
        """Recovery refuses drifted ports, networks, mounts, user or limits."""
        original = deploy.inspect_container
        for boundary in ["port", "network", "private_mount", "user", "resources"]:
            with self.subTest(boundary=boundary):
                state = {
                    "phase": "checking",
                    "targetCommit": COMMIT,
                    "targetImage": self.new_image,
                    "previousImageId": self.old_image,
                    "previousImage": self.old_image,
                    "previousCommit": "d" * 40,
                }
                deploy.atomic_json(self.root / "state.json", state)
                self.live_image = self.new_image
                deploy.write_environment(
                    self.env, {**self.values, "API_IMAGE": self.new_image}
                )

                def drifted(name: str):
                    value = original(name)
                    if boundary == "port":
                        value["HostConfig"]["PortBindings"]["8080/tcp"][0]["HostIp"] = (
                            "0.0.0.0"
                        )
                    elif boundary == "network":
                        value["NetworkSettings"]["Networks"][
                            "unexpected-public-network"
                        ] = {}
                    elif boundary == "private_mount":
                        value["Mounts"][0]["RW"] = True
                    elif boundary == "resources":
                        value["HostConfig"]["PidsLimit"] = 128
                    else:
                        value["Config"]["User"] = "0:0"
                    return value

                with (
                    patch.object(deploy, "inspect_container", drifted),
                    self.assertRaises(deploy.ReleaseError),
                ):
                    deploy.Deployment(self.settings).recover()
                self.assertEqual(self.state(), state)
                self.assertEqual(
                    deploy.environment(self.env),
                    {**self.values, "API_IMAGE": self.new_image},
                )

    def test_recovery_rejects_drifted_environment(self):
        """Recovery refuses a drifted environment and leaves state unchanged."""
        state = {
            "phase": "checking",
            "targetCommit": COMMIT,
            "targetImage": self.new_image,
            "previousImageId": self.old_image,
            "previousImage": self.old_image,
            "previousCommit": "d" * 40,
        }
        deploy.atomic_json(self.root / "state.json", state)
        self.live_image = self.new_image
        values = {
            **self.values,
            "API_IMAGE": self.new_image,
            "GATEWAY_ADDRESS": "0.0.0.0",
        }
        deploy.write_environment(self.env, values)
        with self.assertRaisesRegex(deploy.ReleaseError, "environment drift"):
            deploy.Deployment(self.settings).recover()
        self.assertEqual(self.state(), state)
        self.assertEqual(deploy.environment(self.env), values)


class RetentionChecks(unittest.TestCase):
    """Pruning of recorded deployment images."""

    def test_only_recorded_owned_unused_images_are_removed(self):
        """Only owned images not active, previous or in use are removed."""
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            records = [
                {"commit": letter * 40, "image": "sha256:" + letter * 64}
                for letter in ["a", "b", "c", "d"]
            ]
            deploy.atomic_json(
                root / "state.json",
                {
                    "phase": "idle",
                    "activeImage": records[3]["image"],
                    "previousImageId": records[2]["image"],
                    "ownedImages": records,
                },
            )
            removed = []

            def command(args, **kwargs):
                if args[:3] == ["docker", "image", "inspect"]:
                    item = next(item for item in records if item["image"] == args[3])
                    return json.dumps(
                        [
                            {
                                "Id": item["image"],
                                "Config": {
                                    "Labels": {
                                        "org.opencontainers.image.revision": item[
                                            "commit"
                                        ],
                                        "org.opencontainers.image.source": "https://github.com/"
                                        + REPOSITORY,
                                    }
                                },
                            }
                        ]
                    ).encode()
                if args[:3] == ["docker", "ps", "-aq"]:
                    return (
                        b"held-container"
                        if args[-1].endswith(records[1]["image"])
                        else b""
                    )
                self.assertEqual(args[:4], ["docker", "image", "rm", "--no-prune"])
                removed.append(args[4])
                return b""

            settings = {
                "stateDirectory": temporary,
                "environmentFile": "/unused",
                "composeFile": "/unused",
                "repository": REPOSITORY,
            }
            with patch.object(deploy, "command", command):
                instance = deploy.Deployment(settings)
                instance.prune_images()
            self.assertEqual(removed, [records[0]["image"]])
            self.assertEqual(instance.state["ownedImages"], records[1:])

    def test_retention_refuses_an_image_with_foreign_ownership(self):
        """Pruning refuses a recorded image without its ownership labels."""
        with tempfile.TemporaryDirectory() as temporary:
            deploy.atomic_json(
                Path(temporary) / "state.json",
                {
                    "phase": "idle",
                    "ownedImages": [{"commit": COMMIT, "image": "sha256:" + "b" * 64}],
                },
            )
            settings = {
                "stateDirectory": temporary,
                "environmentFile": "/unused",
                "composeFile": "/unused",
                "repository": REPOSITORY,
            }
            with (
                patch.object(
                    deploy,
                    "command",
                    return_value=json.dumps(
                        [{"Id": "sha256:" + "b" * 64, "Config": {"Labels": {}}}]
                    ).encode(),
                ) as invoke,
                self.assertRaisesRegex(deploy.ReleaseError, "ownership"),
            ):
                deploy.Deployment(settings).prune_images()
            self.assertEqual(invoke.call_count, 1)


class OperatorInstallChecks(unittest.TestCase):
    """The deployment host holds the deployer beside release_bundle.py, with no tools package (docs/hosted-pilot.md)."""

    def test_installed_deployer_starts_without_the_tools_package(self):
        """The copied deployer prints its help without the `tools` package."""
        with tempfile.TemporaryDirectory(prefix="openetrm-operations-") as operations:
            for name in ("deploy_release.py", "release_bundle.py"):
                shutil.copy(Path(deploy.__file__).with_name(name), operations)
            result = subprocess.run(
                [sys.executable, str(Path(operations) / "deploy_release.py"), "--help"],
                cwd=operations,
                env={k: v for k, v in os.environ.items() if k != "PYTHONPATH"},
                capture_output=True,
                text=True,
                check=False,
            )
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("--config", result.stdout)


if __name__ == "__main__":
    unittest.main()
