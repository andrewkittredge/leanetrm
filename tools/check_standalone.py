#!/usr/bin/env python3
"""Check the standalone dependency boundary without contacting a package registry."""

import json
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def main():
    """Checks managed projects stay within the standalone dependency boundary.

    Raises:
        SystemExit: When a project reference leaves the repository, a project adds a package,
            import or exec, the browser dependencies change, or a native manifest appears.
    """
    projects = [
        project
        for directory in ("src", "tests", "tools")
        for project in (ROOT / directory).glob("**/*.csproj")
    ]
    for project in projects:
        tree = ET.parse(project)
        for reference in tree.iter("ProjectReference"):
            target = (project.parent / reference.attrib["Include"]).resolve()
            if not target.is_relative_to(ROOT) or not target.is_file():
                raise SystemExit(
                    f"Project reference leaves this repository: {project.relative_to(ROOT)}"
                )
        for package in tree.iter("PackageReference"):
            if (package.get("Include"), package.get("Version")) != ("Npgsql", "10.0.3"):
                raise SystemExit(
                    f"Review the new package boundary: {project.relative_to(ROOT)}"
                )
        if list(tree.iter("Import")) or list(tree.iter("Exec")):
            raise SystemExit(
                f"Review the external build boundary: {project.relative_to(ROOT)}"
            )
    web = json.loads((ROOT / "web/package.json").read_text())
    if web.get("dependencies", {}) != {
        "echarts": "6.1.0",
        "klinecharts": "10.0.3",
        "tabulator-tables": "6.6.1",
    } or web.get("devDependencies") != {"typescript": "7.0.2", "esbuild": "0.28.2"}:
        raise SystemExit("Review the new browser dependency boundary.")
    if list(ROOT.glob("**/Cargo.toml")) or list(ROOT.glob("**/base.lock.json")):
        raise SystemExit("Unexpected native or external platform dependency manifest.")
    print(
        f"PASS standalone boundary: {len(projects)} managed projects; public database driver, pinned TypeScript/browser bundler and presentation components."
    )


if __name__ == "__main__":
    main()
