"""Dependency cache admission must be identical on cold and warm runners."""

import hashlib
import io
import json
import subprocess
import tarfile
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
from tools.ci_dependencies import prepare_packages, select_installation


def digest(data: bytes):
    """Returns the SHA-256 hex digest of `data`.

    Args:
        data: Bytes to hash.

    Returns:
        The lowercase hexadecimal digest.
    """
    return hashlib.sha256(data).hexdigest()


class DependencyCacheTests(unittest.TestCase):
    """Package cache admission from a mirror bundle or public archives."""

    def setUp(self):
        """Creates a temporary cache, synthetic packages and their lock."""
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.cache = self.root / "cache"
        self.payloads = {
            "server.deb": b"synthetic server",
            "library.deb": b"synthetic library",
        }
        self.lock = {
            "format": 1,
            "platform": "ubuntu-24.04-amd64",
            "postgres_version": "19.0",
            "packages": [
                {
                    "file": name,
                    "sha256": digest(data),
                    "size": len(data),
                    "package": name[:-4],
                    "version": "1.0",
                    "architecture": "amd64",
                    "url": "https://archive.example/" + name,
                }
                for name, data in self.payloads.items()
            ],
        }
        self.archive = self.make_archive(self.payloads)
        self.downloads = []

    def make_archive(self, members: dict[str, bytes]):
        """Builds a gzip tarball of `members` and pins it as the lock's bundle.

        Args:
            members: Archive member names mapped to their contents.

        Returns:
            The archive bytes.
        """
        stream = io.BytesIO()
        with tarfile.open(fileobj=stream, mode="w:gz") as archive:
            for name, data in members.items():
                member = tarfile.TarInfo(name)
                member.size = len(data)
                archive.addfile(member, io.BytesIO(data))
        data = stream.getvalue()
        self.lock["bundle"] = {
            "file": "postgresql.tar.gz",
            "size": len(data),
            "sha256": digest(data),
        }
        return data

    def download(self, url: str, path: Path):
        """Records `url` and writes its synthetic bytes to `path`.

        Args:
            url: Requested URL; a `.tar.gz` URL serves the bundle, any other the
                package named by its last path segment.
            path: File that receives the bytes.
        """
        self.downloads.append(url)
        path.write_bytes(
            self.archive
            if url.endswith(".tar.gz")
            else self.payloads[url.rsplit("/", 1)[1]]
        )

    def test_mirror_miss_then_offline_hit_returns_identical_verified_packages(self):
        """Downloads the bundle once, then serves identical packages offline."""
        cold = prepare_packages(
            self.lock,
            self.cache,
            "https://packages.example/bundle.tar.gz",
            download=self.download,
        )
        self.assertEqual(self.downloads, ["https://packages.example/bundle.tar.gz"])
        self.assertEqual({p.name: p.read_bytes() for p in cold}, self.payloads)
        warm = prepare_packages(
            self.lock,
            self.cache,
            "https://packages.example/bundle.tar.gz",
            download=lambda *_: self.fail("cache hit attempted a download"),
        )
        self.assertEqual(cold, warm)

    def test_public_miss_then_offline_hit_uses_only_locked_package_urls(self):
        """Fetches only the locked package URLs, then reuses them offline."""
        cold = prepare_packages(self.lock, self.cache, None, download=self.download)
        self.assertCountEqual(self.downloads, [p["url"] for p in self.lock["packages"]])
        self.assertEqual({p.name: p.read_bytes() for p in cold}, self.payloads)
        self.assertEqual(
            cold,
            prepare_packages(
                self.lock,
                self.cache,
                None,
                download=lambda *_: self.fail("cache hit attempted a download"),
            ),
        )

    def test_cached_tampering_is_rejected_without_download(self):
        """Rejects a modified cached package instead of replacing it."""
        paths = prepare_packages(self.lock, self.cache, None, download=self.download)
        paths[0].write_bytes(b"changed")
        with self.assertRaises(ValueError):
            prepare_packages(
                self.lock,
                self.cache,
                None,
                download=lambda *_: self.fail(
                    "corruption must not cause silent replacement"
                ),
            )

    def test_corrupt_download_never_enters_cache(self):
        """Rejects corrupt downloads and leaves no package in the cache."""
        for mirror in (None, "https://packages.example/bundle.tar.gz"):
            with self.subTest(mirror=mirror), self.assertRaises(ValueError):
                prepare_packages(
                    self.lock,
                    self.cache,
                    mirror,
                    download=lambda _, path: path.write_bytes(b"corrupted"),
                )
        self.assertEqual(list(self.cache.glob("*.deb")), [])

    def test_mirror_failure_does_not_silently_change_sources(self):
        """Raises on mirror failure without falling back to public archives."""

        def unavailable(url: str, path):
            self.downloads.append(url)
            raise OSError("unavailable")

        with self.assertRaises(OSError):
            prepare_packages(
                self.lock,
                self.cache,
                "https://packages.example/bundle.tar.gz",
                download=unavailable,
            )
        self.assertEqual(self.downloads, ["https://packages.example/bundle.tar.gz"])

    def test_missing_one_package_can_be_repaired_without_trusting_other_files(self):
        """Downloads only the deleted package on the next preparation."""
        paths = prepare_packages(self.lock, self.cache, None, download=self.download)
        paths[0].unlink()
        self.downloads.clear()
        prepare_packages(self.lock, self.cache, None, download=self.download)
        self.assertEqual(len(self.downloads), 1)

    def test_bundle_rejects_unexpected_paths_and_missing_members(self):
        """Rejects bundles with escaping, extra or missing members."""
        for members in (
            {"../escape.deb": b"escape", **self.payloads},
            {"extra.deb": b"extra", **self.payloads},
            {"server.deb": b"synthetic server"},
        ):
            with self.subTest(members=list(members)):
                self.archive = self.make_archive(members)
                with self.assertRaises(ValueError):
                    prepare_packages(
                        self.lock,
                        self.cache,
                        "https://packages.example/bundle.tar.gz",
                        download=self.download,
                    )
                self.assertEqual(list(self.cache.glob("*.deb")), [])

    def test_lock_rejects_unsafe_names_duplicates_and_untrusted_schemes(self):
        """Rejects unsafe names, duplicates, file URLs and invalid pins."""
        for change in (
            {"file": "../escape.deb"},
            {"file": "library.deb"},
            {"url": "file:///etc/passwd"},
            {"sha256": ""},
            {"size": -1},
        ):
            lock = json.loads(json.dumps(self.lock))
            lock["packages"][0].update(change)
            with self.subTest(change=change), self.assertRaises(ValueError):
                prepare_packages(lock, self.cache, None, download=self.download)
        self.assertEqual(self.downloads, [])

    def test_matching_archive_hash_does_not_bypass_individual_package_hashes(self):
        """Rejects a bundle whose package bytes differ from their own pins."""
        self.archive = self.make_archive(
            {**self.payloads, "server.deb": b"changed server!!"}
        )
        with self.assertRaises(ValueError):
            prepare_packages(
                self.lock,
                self.cache,
                "https://packages.example/bundle.tar.gz",
                download=self.download,
            )
        self.assertEqual(list(self.cache.glob("*.deb")), [])

    def test_bundle_rejects_symlinks_and_duplicate_members(self):
        """Rejects bundles containing symlinks or duplicate members."""
        for kind in ("link", "duplicate"):
            stream = io.BytesIO()
            with tarfile.open(fileobj=stream, mode="w:gz") as archive:
                for name, data in self.payloads.items():
                    member = tarfile.TarInfo(name)
                    member.size = len(data)
                    if kind == "link":
                        member.type, member.linkname = tarfile.SYMTYPE, "/etc/passwd"
                    archive.addfile(member, io.BytesIO(data))
                    if kind == "duplicate":
                        archive.addfile(member, io.BytesIO(data))
            self.archive = stream.getvalue()
            self.lock["bundle"].update(
                size=len(self.archive), sha256=digest(self.archive)
            )
            with self.subTest(kind=kind), self.assertRaises(ValueError):
                prepare_packages(
                    self.lock,
                    self.cache,
                    "https://packages.example/bundle.tar.gz",
                    download=self.download,
                )
            self.assertEqual(list(self.cache.glob("*.deb")), [])

    def test_cache_symlink_is_rejected_even_if_target_has_valid_bytes(self):
        """Rejects a cached symlink even when its target bytes are valid."""
        self.cache.mkdir()
        outside = self.root / "outside"
        outside.write_bytes(self.payloads["server.deb"])
        (self.cache / "server.deb").symlink_to(outside)
        with self.assertRaises(ValueError):
            prepare_packages(self.lock, self.cache, None, download=self.download)
        self.assertEqual(self.downloads, [])


class WorkflowCacheTests(unittest.TestCase):
    """CI workflow dependency caching."""

    def test_verification_and_publication_both_use_explicit_lockfile_caches(self):
        """Both CI jobs key their .NET and npm caches on lockfiles."""
        workflow = (ROOT / ".github/workflows/ci.yml").read_text()
        for section in ("verification", "publish"):
            job = workflow.split(f"  {section}:\n", 1)[1].split("\n  checks:\n", 1)[0]
            self.assertIn("          cache: true\n", job)
            for pattern in (
                "global.json",
                "src/**/packages.lock.json",
                "tests/**/packages.lock.json",
            ):
                self.assertIn("            " + pattern + "\n", job)
            self.assertIn(
                "          cache: npm\n          cache-dependency-path: web/package-lock.json",
                job,
            )
        self.assertNotIn("node_modules\n", workflow)

    def test_postgresql_consumers_verify_bytes_on_hits_and_misses(self):
        """The PostgreSQL step verifies package bytes on cache hits and misses."""
        workflow = (ROOT / ".github/workflows/ci.yml").read_text()
        step = workflow.split("      - name: Verify and install PostgreSQL 19\n")[
            1
        ].split("      - name: ")[0]
        self.assertIn(
            "if: matrix.group != 'repository' && matrix.group != 'frontend' && matrix.group != 'managed'",
            step,
        )
        self.assertNotIn("cache-hit", step)
        self.assertIn("python3 -m tools.ci_dependencies", step)
        self.assertIn("hashFiles('tools/ci/postgresql.lock.json')", workflow)
        self.assertNotIn("restore-keys:", workflow)
        self.assertNotIn("ACCC4CF8.asc", workflow)

    def test_producer_uses_checked_in_key_and_signature_verification(self):
        """The package producer pins its signing key and verifies signatures."""
        key = (ROOT / "tools/ci/pgdg.asc").read_bytes()
        self.assertEqual(
            digest(key),
            "0144068502a1eddd2a0280ede10ef607d1ec592ce819940991203941564e8e76",
        )
        recipe = (ROOT / "tools/ci/postgresql.Dockerfile").read_text()
        self.assertIn("B97B0AFCAA1A47F044F244A07FCC7D46ACCC4CF8", recipe)
        self.assertNotIn("curl", recipe)
        self.assertNotIn("--allow-unauthenticated", recipe)

    def test_producer_sources_offer_the_pinned_major_client_library_component(self):
        """The producer's archive source offers the pinned major's component."""
        # Keep the selected major's client-library component available alongside main.
        stanzas = (ROOT / "tools/ci/postgresql.sources").read_text().split("\n\n")
        (pgdg,) = (s for s in stanzas if "apt.postgresql.org" in s)
        self.assertIn("Components: main 19\n", pgdg + "\n")


class InstalledPackageTests(unittest.TestCase):
    """Selection of PostgreSQL packages to install."""

    def test_only_server_and_client_are_requested_without_forcing_library_upgrades(
        self,
    ):
        """Selects only the server and client, leaving libraries to apt."""
        packages = [
            {"package": name, "version": "2"}
            for name in ("postgresql-19", "postgresql-client-19", "libc6", "libpq5")
        ]
        paths = [Path("/cache") / (p["package"] + ".deb") for p in packages]
        installed = {"postgresql-client-19": "1", "libc6": "1", "libpq5": "3"}

        def run(command, **kwargs):
            if command[0] == "dpkg-query":
                self.assertIn(command[-1], ("postgresql-19", "postgresql-client-19"))
                version = installed.get(command[-1])
                return subprocess.CompletedProcess(
                    command,
                    0 if version else 1,
                    "installed\t" + version if version else "",
                )
            self.assertEqual(command[:2], ["dpkg", "--compare-versions"])
            self.assertEqual(command[3], "ge")
            return subprocess.CompletedProcess(
                command, 0 if int(command[2]) >= int(command[4]) else 1
            )

        self.assertEqual(
            select_installation({"packages": packages}, paths, run=run), paths[:2]
        )

    def test_incompatible_newer_server_is_refused_before_installation(self):
        """Refuses installation when a newer server is already installed."""
        packages = [{"package": "postgresql-19", "version": "19.0-1"}]

        def run(command, **kwargs):
            if command[0] == "dpkg-query":
                return subprocess.CompletedProcess(command, 0, "installed\t19.1-1")
            return subprocess.CompletedProcess(command, 0)

        with self.assertRaises(ValueError):
            select_installation(
                {"packages": packages}, [Path("/cache/server.deb")], run=run
            )


if __name__ == "__main__":
    unittest.main()
