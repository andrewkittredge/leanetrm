#!/usr/bin/env python3
"""Select conservative CI groups from the complete local Git diff."""
import json
import os
from pathlib import Path, PurePosixPath
import re
import subprocess
import urllib.parse
import urllib.request

from check_all import ALL_GROUPS, GROUPS

# Only independently invoked browser scenarios are narrowed. Shared helpers and
# new scenarios deliberately take the full gate until their consumers are known.
BROWSER_GROUPS = {
    'ai-settings.mjs': ('assistant',),
    'agent-settings.mjs': ('assistant',),
    'usage-settings.mjs': ('assistant',),
    'assistant-panel.mjs': ('assistant',),
    'swaps.mjs': ('frontend', 'standard', 'trading'),
    'swap-observations.mjs': ('trading',),
    'factor-swaps.mjs': ('trading',),
    'demo-instruments.mjs': ('trading',),
    'position-popout.mjs': ('trading',),
    'scheduled-authoring.mjs': ('settlement',),
    'scheduled-swaps.mjs': ('settlement',),
    'swap-settlement.mjs': ('settlement',),
    'swap-netting.mjs': ('settlement',),
    'ppa.mjs': ('ppa',),
    'pilot-close.mjs': ('portfolio',),
    'valuation-status.mjs': ('portfolio',),
    'risk.mjs': ('frontend', 'standard', 'risk'),
    'risk-closes.mjs': ('risk',),
    'jobs.mjs': ('workspace',),
}
# API and MarketData check projects also export fixtures and execute database
# modes. Until those relationships are narrower, their edits require every group.
MANAGED_CHECKS = frozenset(('OpenEtrm.Rates.Tests', 'OpenEtrm.Shared.Tests', 'OpenEtrm.Benchmarks'))
ROOT_DOCUMENTS = frozenset(('README.md', 'CONTRIBUTING.md', 'CLA.md', 'SECURITY.md'))
WORKFLOW = 'ci.yml'
# Enough recent master runs to pass over cancelled and failed pushes. When none
# of them is in the pushed history, the push takes the full gate.
VERIFIED_PUSH_CANDIDATES = 30


def consumers(path):
    parts = PurePosixPath(path).parts
    if path in ROOT_DOCUMENTS or (path.startswith('docs/') and path.endswith('.md')):
        return ('repository',)
    if path.startswith('site/'):
        return ('repository',)
    if path.startswith('specs/settlement/'):
        # The PPA settlement previews import this reference model as their oracle.
        return ('repository', 'ppa')
    if len(parts) == 2 and parts[0] == 'tests' and parts[1].startswith('test_') and path.endswith('.py'):
        return ('repository',)
    if path.startswith('web/tests/'):
        return ('frontend',)
    if len(parts) >= 3 and parts[0] == 'tests' and parts[1] in MANAGED_CHECKS:
        return ('managed',)
    if len(parts) == 3 and parts[:2] == ('tests', 'browser') and parts[2] in BROWSER_GROUPS:
        return BROWSER_GROUPS[parts[2]]
    if path.startswith('web/src/'):
        # The shared shell and bundles serve every preview, including the owned
        # database integration consumers. Managed unit tests do
        # not consume presentation source.
        return ('repository', 'frontend', 'database', *GROUPS)
    return ALL_GROUPS


def release_neutral(path):
    """Whether a master push may change `path` without a new complete gate.

    Stated here, apart from `consumers`, so that mapping another path to the
    repository checks for pull requests cannot also exempt it from the gate
    that precedes publication. No release input is under these paths."""
    parts = PurePosixPath(path).parts
    return consumers(path) == ('repository',) and (
        path in ROOT_DOCUMENTS or (path.startswith('docs/') and path.endswith('.md'))
        or path.startswith('site/')
        or (len(parts) == 2 and parts[0] == 'tests' and parts[1].startswith('test_') and path.endswith('.py')))


def plan(paths, *, event, verified=False):
    """`verified` states that `paths` are every change since the last
    successfully verified master push, as `verified_push_paths` returns them."""
    selected = {'repository'}
    reason = 'Selected the union of declared path consumers.'
    documentation_push = (event == 'push' and verified and bool(paths)
                          and all(release_neutral(path) for path in paths))
    if documentation_push:
        # The runtime inputs are those of that verified push, so its gate stands
        # for them and this head may be published.
        reason = 'Every change since the last verified master push is documentation the release does not read.'
    elif event != 'pull_request' or not paths:
        selected.update(ALL_GROUPS)
        reason = 'Master pushes, manual/unknown events and unavailable/empty diffs require the full gate.'
    else:
        for path in paths:
            selected.update(consumers(path))
    groups = [group for group in ALL_GROUPS if group in selected]
    full = groups == list(ALL_GROUPS)
    return {'groups': groups, 'full': full, 'publish': full or documentation_push, 'reason': reason}


def _git(root, *arguments):
    return subprocess.check_output(['git', *arguments], cwd=root, stderr=subprocess.PIPE)


def _revision(root, value):
    if not isinstance(value, str) or not re.fullmatch(r'[0-9a-f]{40}', value) or value == '0' * 40:
        raise ValueError('Missing commit identity')
    _git(root, 'cat-file', '-e', value + '^{commit}')
    return value


def _names(root, before, after):
    # A submodule pointer is a change whatever its configured `ignore` says.
    raw = _git(root, 'diff', '--no-ext-diff', '--no-renames', '--ignore-submodules=none', '--name-only', '-z',
               before, after, '--')
    return [os.fsdecode(path) for path in raw.split(b'\0') if path]


class _NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *arguments, **options):
        return None


def _open(request, timeout):
    # The token is for this one listing. A redirect is an answer that cannot be
    # read, and the token is never sent on to another address.
    return urllib.request.build_opener(_NoRedirect).open(request, timeout=timeout)


def successful_master_pushes(branch, *, environ=os.environ, opener=_open):
    """Head commits of this workflow's successful pushes to `branch`, as listed.

    Each such run completed the gate its own selection required. Whatever goes
    wrong here names no commit, which leaves the push on the full gate; it must
    never fail the job that the required check depends on."""
    try:
        token = environ.get('GH_TOKEN') or environ.get('GITHUB_TOKEN')
        repository = environ.get('GITHUB_REPOSITORY', '')
        if not token or not re.fullmatch(r'[\w.-]+/[\w.-]+', repository) or not re.fullmatch(r'[\w.-]+', branch):
            return []
        query = urllib.parse.urlencode({'branch': branch, 'event': 'push', 'status': 'success',
                                        'per_page': VERIFIED_PUSH_CANDIDATES})
        url = f"{environ.get('GITHUB_API_URL', 'https://api.github.com')}/repos/{repository}/actions/workflows/{WORKFLOW}/runs?{query}"
        request = urllib.request.Request(url, headers={'Authorization': 'Bearer ' + token,
                                                       'Accept': 'application/vnd.github+json'})
        with opener(request, timeout=20) as response:
            runs = json.loads(response.read())['workflow_runs']
        return [run['head_sha'] for run in runs if isinstance(run, dict)
                and run.get('event') == 'push' and run.get('head_branch') == branch
                and run.get('status') == 'completed' and run.get('conclusion') == 'success'
                and run.get('path') == '.github/workflows/' + WORKFLOW
                and (run.get('repository') or {}).get('full_name') == repository
                and isinstance(run.get('head_sha'), str)]
    except Exception:
        return []


def verified_push_paths(root, payload, candidates):
    """Every path changed since the last verified push to the default branch.

    `candidates` are verified head commits as listed. The comparison starts at
    the first of them that is a strict ancestor of the pushed head, so a
    cancelled or failed push between them stays in the comparison. An older
    ancestor listed first only widens it. None means no verified ancestor is
    known."""
    try:
        if payload['ref'] != 'refs/heads/' + payload['repository']['default_branch']:
            return None
        after = _revision(root, payload['after'])
        if _git(root, 'rev-parse', 'HEAD').decode('ascii').strip() != after:
            return None
        for candidate in candidates or ():
            try:
                if _revision(root, candidate) != after:
                    _git(root, 'merge-base', '--is-ancestor', candidate, after)
                    return _names(root, candidate, after)
            except (ValueError, subprocess.CalledProcessError):
                continue
        return None
    except (KeyError, TypeError, ValueError, OSError, subprocess.CalledProcessError):
        return None


def changed_paths(root, event, payload):
    def git(*arguments):
        return _git(root, *arguments)

    def revision(value):
        return _revision(root, value)

    try:
        if event == 'pull_request':
            request = payload['pull_request']
            base, head = (revision(request[side]['sha']) for side in ('base', 'head'))
            # A later change of target runs no CI, so a result computed against
            # another branch must already be the complete gate.
            if request['base']['ref'] != payload['repository']['default_branch']:
                raise ValueError('Not a pull request to the default branch')
            # Checkout must be the PR merge result: the target first, the reported
            # head second. The reported base is not that target once the target
            # moves on, so compare the merge with its own first parent. That is
            # exactly what this pull request changes in the tested result.
            target, *others = git('rev-list', '--parents', '-n', '1', 'HEAD').decode('ascii').split()[1:]
            if others != [head]:
                raise ValueError('Checkout is not the reported merge result')
            git('merge-base', '--is-ancestor', base, target)
            before, after = target, 'HEAD'
        elif event == 'push':
            before, after = (revision(payload[key]) for key in ('before', 'after'))
        else:
            return None
        return _names(root, before, after)
    except (KeyError, TypeError, ValueError, OSError, subprocess.CalledProcessError):
        return None


def main():
    event = os.environ.get('GITHUB_EVENT_NAME', '')
    verified = False
    try:
        payload = json.loads(Path(os.environ['GITHUB_EVENT_PATH']).read_text())
        paths = None
        if event == 'push':
            try:
                branch = payload['repository']['default_branch']
                paths = verified_push_paths(Path.cwd(), payload, successful_master_pushes(branch))
            except Exception:
                # Narrowing is an optimisation. Its failure is the full gate.
                paths = None
            verified = paths is not None
        if paths is None:
            paths = changed_paths(Path.cwd(), event, payload)
    except (AttributeError, KeyError, ValueError, OSError):
        paths, verified = None, False
    result = plan(paths, event=event, verified=verified)
    print(json.dumps(result))
    if output := os.environ.get('GITHUB_OUTPUT'):
        with Path(output).open('a') as stream:
            stream.write('groups=' + json.dumps(result['groups'], separators=(',', ':')) + '\n')
            stream.write('full=' + str(result['full']).lower() + '\n')
            stream.write('publish=' + str(result['publish']).lower() + '\n')


if __name__ == '__main__':
    main()
