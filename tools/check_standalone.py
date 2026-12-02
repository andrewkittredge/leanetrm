#!/usr/bin/env python3
"""Check the standalone dependency boundary without contacting a package registry."""
import json
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT=Path(__file__).resolve().parents[1]


def main():
    projects=[project for directory in ('src','tests','tools') for project in (ROOT/directory).glob('**/*.csproj')]
    for project in projects:
        tree=ET.parse(project)
        for reference in tree.iter('ProjectReference'):
            target=(project.parent/reference.attrib['Include']).resolve()
            if not target.is_relative_to(ROOT) or not target.is_file():
                raise SystemExit(f'Project reference leaves this repository: {project.relative_to(ROOT)}')
        for package in tree.iter('PackageReference'):
            if (package.get('Include'),package.get('Version'))!=('Npgsql','10.0.3'):
                raise SystemExit(f'Review the new package boundary: {project.relative_to(ROOT)}')
        if list(tree.iter('Import')) or list(tree.iter('Exec')):
            raise SystemExit(f'Review the external build boundary: {project.relative_to(ROOT)}')
    web=json.loads((ROOT/'web/package.json').read_text())
    # The compiler is TypeScript 7 under its side-by-side alias; the name typescript is the 6.0 API the linter's parser imports.
    development={'@typescript/native':'npm:typescript@7.0.2','typescript':'npm:@typescript/typescript6@6.0.2','esbuild':'0.28.2',
                 'eslint':'10.16.0','@eslint/js':'10.0.1','globals':'17.15.0','typescript-eslint':'8.74.0','prettier':'3.10.1'}
    if web.get('dependencies',{})!={'echarts':'6.1.0','klinecharts':'10.0.3','tabulator-tables':'6.6.1'} or web.get('devDependencies')!=development:
        raise SystemExit('Review the new browser dependency boundary.')
    # Installed npm packages are not this repository's manifests: one of the linter's locked packages ships an unbuilt Cargo.toml.
    owned=lambda name:[path for path in ROOT.glob('**/'+name) if 'node_modules' not in path.parts]
    if owned('Cargo.toml') or owned('base.lock.json'):
        raise SystemExit('Unexpected native or external platform dependency manifest.')
    print(f'PASS standalone boundary: {len(projects)} managed projects; public database driver, pinned TypeScript/browser bundler/linter/formatter and presentation components.')


if __name__=='__main__':
    main()
