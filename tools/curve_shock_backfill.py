"""D502: record a first default price shock, in trading ticks, for each curve that the selected books' risk targets are priced
from and that has never stated one. It uses the same authorized operations as the Risk view's Record these defaults action: the
risk catalog names the curves, and each default is recorded from the curve's start with the stated reason. Custom curves need an
absolute amount and are only listed. Without --record it lists what it would record and changes nothing."""
import argparse
from uuid import uuid4

from preview_client import PreviewClient


def missing_owners(catalog):
    """The catalog's source curves that state no default, each once: those ticks can size, and custom curves apart."""
    seen, ticked, custom = set(), [], []
    for target in catalog['scenarioTargets']:
        for source in target['shockDefault']['sources']:
            key = repr(sorted(source['owner'].items()))
            if source['default'] is not None or key in seen:
                continue
            seen.add(key)
            (custom if source['owner']['kind'] == 'custom_curve' else ticked).append(source['owner'])
    return ticked, custom


def backfill(url, snapshot_id, ticks, reason, record, books=(), reader='risk', writer='approver'):
    if not isinstance(ticks, int) or not 1 <= ticks <= 1000:
        raise ValueError('State a whole number of trading ticks from 1 to 1000.')
    if not reason.strip():
        raise ValueError('State why these defaults apply.')
    def client(profile):
        value = PreviewClient(url); value.bootstrap(); value.call('profile', {'profile': profile}); return value
    catalog = client(reader).call('portfolio/risk/catalog', {'context': {'snapshotId': snapshot_id, 'convention': 'trading_workspace_v1',
                                                                        'knowledgeMode': 'current'}, 'bookIds': list(books), 'portfolioIds': []})
    ticked, custom = missing_owners(catalog)
    recorded, kept = [], []
    if ticked:
        publisher = client(writer)
        opened = publisher.call('curve-shock-defaults/setup', {'snapshotId': snapshot_id, 'owners': ticked})
        for state in opened['states']:
            # A curve with any revision keeps its own history; only one with none gets a first default from its start.
            if state['headRevision'] != 0:
                kept.append(state['owner']); continue
            if record:
                publisher.call('curve-shock-defaults/record', {'context': opened['context'], 'asOf': opened['asOf'], 'command': {
                    'requestId': str(uuid4()), 'owner': state['owner'], 'expectedRevision': 0,
                    'default': {'basis': 'trading_ticks', 'amount': None, 'ticks': ticks}, 'effectiveAt': None, 'reason': reason.strip()}})
            recorded.append(state['owner'])
    return {'recorded' if record else 'wouldRecord': recorded, 'keptWithRevisions': kept, 'customNeedingAmount': custom}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--url', required=True, help='A preview application URL')
    parser.add_argument('--snapshot', required=True, help='The close (snapshot id) whose held risk targets name the curves')
    parser.add_argument('--ticks', required=True, type=int, help='Trading ticks each recorded default states')
    parser.add_argument('--reason', required=True, help='Why these defaults apply, recorded with each')
    parser.add_argument('--book', action='append', default=[], help='A book to read; repeat for several, or omit for all visible books')
    parser.add_argument('--record', action='store_true', help='Record the defaults; without it, only list them')
    args = parser.parse_args()
    result = backfill(args.url, args.snapshot, args.ticks, args.reason, args.record, args.book)
    for key, owners in result.items():
        print(f'{key}: {len(owners)}')
        for owner in owners:
            print('  ' + (owner['curve']['code'] if owner['kind'] == 'native_curve' else f"{owner['kind']} {owner.get('definitionId') or owner.get('curveId')} v{owner['version']}"))


if __name__ == '__main__':
    main()
