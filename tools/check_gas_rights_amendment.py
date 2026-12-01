"""Exercise and daily quantity rights carry across a running gas amendment (D500).

Each binding keeps the swing days and exercise groups its coverage holds and records elections only for them. Its value
is that of a separately booked twin with the same terms over only its days."""
from copy import deepcopy
from fractions import Fraction
from uuid import uuid4

from check_gas_running_amendment import RUNNING
from preview_client import PreviewClient


def restate(draft, day, price=None):
    """The booked terms from a gas day forward, optionally at another fixed price."""
    draft = deepcopy(draft)
    for side in draft['sides']:
        for name in ('delivery_from', 'cash_start', 'floating_start'):
            if name in side['values']: side['values'][name] = day
        if price is not None and 'cash_price' in side['values']: side['values']['cash_price'] = price
    return draft


class Trades:
    def __init__(self, client, context):
        self.c, self.context = client, context
        self.shared = {**context, 'convention': 'trading_workspace_v1'}

    def book(self, body):
        return self.c.call('gas/composition/book', {**body, 'operationId': str(uuid4())})

    def ticket(self, trade, binding, revision):
        return self.c.call('tickets/trade', dict(context=self.context, tradeId=trade, bindingId=binding, revision=revision))

    def amendment(self, saved, effective, price=None, reason='Synthetic terms from a gas day forward'):
        ticket = self.ticket(saved['tradeId'], saved['instrumentId'], 1)
        return dict(context=self.context, draft=restate(ticket['draft'], effective, price), tradeId=saved['tradeId'],
                    bindingId=saved['instrumentId'], expectedRevision=1, definitionRevisionId=ticket['definitionRevisionId'],
                    reason=reason, policy=RUNNING, effectiveDay=effective)

    def amend(self, request, expected=200):
        return self.c.call('tickets/amend', {**request, 'operationId': str(uuid4())}, expected=expected)

    def refused(self, request, code):
        got = self.amend(request, expected=422)
        assert got['code'] == code, (code, got)

    def value(self, trade, binding, revision):
        holding = self.c.call('trading/position', dict(context=self.shared, tradeId=trade, bindingId=binding, revision=revision,
            instrumentType='physical_gas'))['holding']
        assert holding['presentValue'] is not None, holding
        return Fraction(holding['presentValue'])


def swing_checks(url, context, base, run_worker):
    """A daily-only swing right is cut at 16 January; a monthly total refuses the same day."""
    from check_gas_swing_activation import january
    c = PreviewClient(url); c.bootstrap(); c.call('profile', dict(profile='trader'))
    t = Trades(c, context)
    def body(first, last, price='3', daily=True):
        booked = january(base)
        booked['physicalSides'][0].update(deliveryFrom=first, deliveryTo=last)
        booked['cashSides'][0]['price'] = price
        if daily:
            for key in ('totalMaximum', 'totalBasis', 'changeCount', 'countRule'): booked['swingRights'][0].pop(key)
        return booked
    def read(ids):
        return c.call('gas/swing/read', dict(context=context, **ids))
    def command(ids, revision, *days, effective='2020-12-17T16:00:00Z'):
        heads = [dict(day=h['day'], revisionId=h['revisionId']) for h in read(ids)['heads']]
        return dict(context=context, **ids, expectedRevision=revision, operationId=str(uuid4()), right=0, expectedHeads=heads,
            elections=[dict(day=day, quantity=quantity, exercisingParty='us', evidence='Synthetic swing election',
                submittedAt='2020-12-17T16:00:00Z', effectiveAt=effective) for day, quantity in days])
    def elect(ids, revision, *days, expected=200, effective='2020-12-17T16:00:00Z'):
        return c.call('gas/swing/record', command(ids, revision, *days, effective=effective), expected=expected)
    def ids(saved, binding=None):
        return dict(tradeId=saved['tradeId'], instrumentId=binding or saved['instrumentId'])

    # A monthly total couples every January day: the month cannot be cut.
    monthly = t.book(body('2021-01-01', '2021-02-01', daily=False))
    t.refused(t.amendment(monthly, '2021-01-16'), 'gas_amendment_rights')
    # A withdrawal that takes effect only after the amendment's instant leaves the election in force: it still refuses.
    pending = t.book(body('2021-01-01', '2021-02-01'))
    elect(ids(pending), 1, ('2021-01-20', '1050'))
    elect(ids(pending), 1, ('2021-01-20', None), effective='2020-12-19T00:00:00Z')
    t.refused(t.amendment(pending, '2021-01-16'), 'gas_amendment_elected')
    # So does an election recorded now that takes effect only after the amendment's instant.
    future = t.book(body('2021-01-01', '2021-02-01'))
    elect(ids(future), 1, ('2021-01-20', '1050'), effective='2020-12-19T00:00:00Z')
    t.refused(t.amendment(future, '2021-01-16'), 'gas_amendment_elected')

    saved = t.book(body('2021-01-01', '2021-02-01'))
    elect(ids(saved), 1, ('2021-01-02', '1050'), ('2021-01-20', '1050'))
    # A recorded election bars only the whole replacement: the ticket offers the amendment from a gas day.
    offered = c.call('trading/gas', dict(context=t.shared, tradeId=saved['tradeId'], bindingId=saved['instrumentId'], revision=1,
        instrumentType='physical_gas'))['amend']
    assert offered == {'allowed': True, 'reason': None, 'policy': RUNNING}, offered
    request = t.amendment(saved, '2021-01-16', '3.05')
    # An election for 20 January would be left on terms that no longer hold it; withdrawn, it no longer refuses.
    t.refused(request, 'gas_amendment_elected')
    elect(ids(saved), 1, ('2021-01-20', None))
    amended = t.amend(request)
    kept, successor = saved['instrumentId'], amended['instrumentId']
    assert amended['revision'] == 2 and successor != kept, amended
    assert [(b['instrumentId'], b['coverageFrom'], b['coverageTo']) for b in t.ticket(saved['tradeId'], kept, 2)['bindings']] == [
        (kept, None, '2021-01-16'), (successor, '2021-01-16', None)]
    # Each binding records elections for its own days only.
    elect(ids(saved, kept), 2, ('2021-01-03', '1100'))
    late = elect(ids(saved, kept), 2, ('2021-01-20', '1000'), expected=422)
    assert (late['code'], late['field']) == ('swing_election', 'day'), late
    successor_election = command(ids(saved, successor), 2, ('2021-01-21', '900'))
    first_outcome = c.call('gas/swing/record', successor_election)
    # The withdrawal of 20 January stays on the kept binding, which no longer governs that day.
    assert [(e['day'], e['quantity']) for e in read(ids(saved, kept))['elections']] == [
        ('2021-01-02', '1050'), ('2021-01-03', '1100'), ('2021-01-20', None)]
    assert [(e['day'], e['quantity']) for e in read(ids(saved, successor))['elections']] == [('2021-01-21', '900')]

    # Twins: the same terms booked over each binding's days alone, with the same elections.
    early = t.book(body('2021-01-01', '2021-01-16'))
    elect(ids(early), 1, ('2021-01-02', '1050'), ('2021-01-03', '1100'))
    later = t.book(body('2021-01-16', '2021-02-01', '3.05'))
    elect(ids(later), 1, ('2021-01-21', '900'))
    values = {kept: t.value(saved['tradeId'], kept, 2), successor: t.value(saved['tradeId'], successor, 2)}
    assert values[kept] == t.value(early['tradeId'], early['instrumentId'], 1), values
    assert values[successor] == t.value(later['tradeId'], later['instrumentId'], 1), values
    assert values[kept] != 0 and values[successor] != 0, values
    worker_values(c, context, run_worker, (saved['tradeId'], kept, early['tradeId'], early['instrumentId']),
                  (saved['tradeId'], successor, later['tradeId'], later['instrumentId']))

    # The kept binding's ticket acts on its own days and the budget of its own periods.
    action = t.ticket(saved['tradeId'], kept, 2)['actions']['recordSwing']
    assert [d['day'] for d in action['days']] == [f'2021-01-{n:02d}' for n in range(1, 16)], action['days']
    assert [(p['from'], p['through'], p['days']) for p in action['periods']] == [('2021-01-01', '2021-01-15', 15)], action['periods']
    choice = dict(context=context, readContextId=action['readContextId'], **ids(saved, kept), expectedRevision=2, operationId=str(uuid4()),
        right=0, firstDay='2021-01-20', lastDay='2021-01-20', decision='elect', quantity='1000', exercisingParty='us',
        submittedAt='2020-12-17T16:00:00Z', effectiveAt='2020-12-17T16:00:00Z', evidence='Synthetic ticket election')
    outside = c.call('gas/swing/prepare', choice, expected=422)
    assert (outside['code'], outside['field']) == ('swing_election', 'firstDay'), outside
    prepared = c.call('gas/swing/prepare', {**choice, 'firstDay': '2021-01-04', 'lastDay': '2021-01-04'})['command']
    c.call('gas/swing/record', prepared)
    assert ('2021-01-04', '1000') in [(e['day'], e['quantity']) for e in read(ids(saved, kept))['elections']]

    # A later amendment from 10 January drops the successor. Its recorded command still returns its first outcome.
    elect(ids(saved, successor), 2, ('2021-01-21', None))
    ticket = t.ticket(saved['tradeId'], successor, 2)
    again = t.amend(dict(context=context, draft=restate(ticket['draft'], '2021-01-10', '3.05'), tradeId=saved['tradeId'], bindingId=successor,
        expectedRevision=2, definitionRevisionId=ticket['definitionRevisionId'], reason='Synthetic terms from an earlier gas day',
        policy=RUNNING, effectiveDay='2021-01-10'))
    assert again['revision'] == 3, again
    assert c.call('gas/swing/record', successor_election) == first_outcome
    print(f'PASS swing right across a running amendment: a monthly total refuses a cut month; an election refuses until its withdrawal '
          f'is in force; each binding elects its own days, its ticket offers only them, and it is worth its twin ({values[kept]}, '
          f'{values[successor]}) in base, up and down risk; a command replays after its binding is dropped', flush=True)
    unshared_source(c, t, context, base, body, run_worker)


def unshared_source(c, t, context, base, body, run_worker):
    """The swing right is on a second source that starts on the effective day: the kept binding governs none of its days."""
    two = body('2021-01-01', '2021-02-01')
    gas, strike = two['physicalSides'][0], two['cashSides'][0]
    two['physicalSides'].append({**gas, 'code': 'late', 'deliveryFrom': '2021-01-16'})
    two['cashSides'].append({**strike, 'code': 'late_strike', 'source': 'late'})
    two['swingRights'][0].update(side='late', entries=['late', 'late_strike'])
    saved = t.book(two)
    amended = t.amend(t.amendment(saved, '2021-01-16'))
    kept = saved['instrumentId']
    assert t.ticket(saved['tradeId'], kept, 2)['actions'].get('recordSwing') is None
    plain = {k: v for k, v in body('2021-01-01', '2021-01-16').items() if k != 'swingRights'}
    twin = t.book(plain)
    value = t.value(saved['tradeId'], kept, 2)
    assert value == t.value(twin['tradeId'], twin['instrumentId'], 1) and value != 0, value
    worker_values(c, context, run_worker, (saved['tradeId'], kept, twin['tradeId'], twin['instrumentId']))
    print(f'PASS a kept binding that governs none of the swing right\'s days takes nothing of it: worth its plain twin {value}, '
          f'in base, up and down risk, with no swing action; the successor {amended["instrumentId"]} keeps the right', flush=True)


def worker_values(c, context, run_worker, *pairs):
    """The risk worker values each binding of an amended trade, base, up and down, as it values the binding's twin."""
    risk = PreviewClient(c.url); risk.bootstrap(); risk.call('profile', dict(profile='risk'))
    trades = sorted({p[0] for p in pairs} | {p[2] for p in pairs})
    scope = dict(context={**context, 'convention': 'trading_workspace_v1'}, bookIds=[], portfolioIds=[], tradeIds=trades)
    catalog = risk.call('portfolio/risk/catalog', scope)
    assert not catalog['excludedPositions'], catalog['excludedPositions']
    request = {**scope, 'context': {**scope['context'], 'knowledgeMode': 'retained', 'contextId': catalog['context']['contextId']},
               'detail': 'holdings', 'convention': catalog['convention'], 'numericalPolicy': catalog['numericalPolicy'],
               'pricingPolicy': catalog['pricingPolicy'], 'stress': [],
               'bumps': [dict(factor=catalog['factors'][0]['factor'], size='0.1', convention=catalog['bumpConvention'])]}
    job = risk.call('portfolio/risk/jobs', dict(requestId=str(uuid4()), request=request))
    run_worker()
    done = risk.call('portfolio/risk/jobs/' + job['id'])
    assert done['state'] == 'completed', done
    rows = {(p['tradeId'], p['bindingId']): tuple(Fraction(p['values'][k]) for k in ('base', 'up', 'down'))
            for p in done['result']['factors'][0]['positions']}
    for trade, binding, twin_trade, twin_binding in pairs:
        assert rows[(trade, binding)] == rows[(twin_trade, twin_binding)], (rows[(trade, binding)], rows[(twin_trade, twin_binding)])
        assert rows[(trade, binding)][1] != rows[(trade, binding)][2], rows[(trade, binding)]


def exercise_checks(c, context, fixed, cash, cross):
    """A daily physical right is cut at 14 January; a monthly group refuses inside it and carries at a month boundary."""
    t = Trades(c, context)
    path = next(p for p in c.call('gas/catalog', context)['locations'] if p['deliveryPoint'] == 'synthetic_exercise_point')
    def body(first, last, price='3'):
        booked = deepcopy(fixed)
        booked['physicalSides'][0].update({k: path[k] for k in ('pipeline', 'zone', 'deliveryPoint', 'product')}, deliveryFrom=first, deliveryTo=last)
        booked['cashSides'][0]['price'] = price
        booked['exerciseRights'] = [dict(entries=['gas', 'fixed'], period='delivery_day', holder='us', settlement='physical', leadHours=8)]
        return booked
    def ids(saved, binding=None):
        return dict(tradeId=saved['tradeId'], instrumentId=binding or saved['instrumentId'])
    def read(ids):
        return c.call('gas/exercise/read', dict(context=context, **ids))
    def elect(ids, revision, *groups, expected=200, effective='2020-12-18T16:00:00Z'):
        heads = {e['fromDate']: e['revisionId'] for e in read(ids)['elections']}
        return c.call('gas/exercise/record', dict(context=context, **ids, expectedRevision=revision, operationId=str(uuid4()),
            elections=[dict(right=0, fromDate=day, outcome=outcome, expectedPreviousId=heads.get(day), effectiveAt=effective,
                evidence='Synthetic exercise instruction') for day, outcome in groups]), expected=expected)

    # One delivery-month group holds 14 January: it cannot be cut. At 1 February each month's group stays whole.
    t.refused(t.amendment(cash, '2021-01-14'), 'gas_amendment_rights')
    crossed = t.amend(t.amendment(cross, '2021-02-01'))
    assert crossed['revision'] == 2, crossed

    # An instruction that takes effect only after the amendment's instant, and a withdrawal not yet in force, both refuse.
    future = t.book(body('2021-01-13', '2021-01-16'))
    elect(ids(future), 1, ('2021-01-15', 'exercised'), effective='2020-12-19T00:00:00Z')
    t.refused(t.amendment(future, '2021-01-14'), 'gas_amendment_elected')
    pending = t.book(body('2021-01-13', '2021-01-16'))
    elect(ids(pending), 1, ('2021-01-15', 'exercised'))
    elect(ids(pending), 1, ('2021-01-15', None), effective='2020-12-19T00:00:00Z')
    t.refused(t.amendment(pending, '2021-01-14'), 'gas_amendment_elected')

    saved = t.book(body('2021-01-13', '2021-01-16'))
    elect(ids(saved), 1, ('2021-01-15', 'exercised'))
    request = t.amendment(saved, '2021-01-14', '3.1')
    t.refused(request, 'gas_amendment_elected')
    elect(ids(saved), 1, ('2021-01-15', None))
    amended = t.amend(request)
    kept, successor = saved['instrumentId'], amended['instrumentId']
    # The kept binding instructs the group it keeps and refuses one it no longer governs.
    elect(ids(saved, kept), 2, ('2021-01-13', 'exercised'))
    late = elect(ids(saved, kept), 2, ('2021-01-14', 'abandoned'), expected=422)
    assert late['code'] == 'exercise_election', late
    elect(ids(saved, successor), 2, ('2021-01-14', 'abandoned'), ('2021-01-15', 'exercised'))
    # The withdrawn instruction for 15 January stays on the kept binding, which no longer governs that day.
    assert [(e['fromDate'], e['outcome']) for e in read(ids(saved, kept))['elections']] == [('2021-01-13', 'exercised'), ('2021-01-15', None)]
    assert [(e['fromDate'], e['outcome']) for e in read(ids(saved, successor))['elections']] == [('2021-01-14', 'abandoned'), ('2021-01-15', 'exercised')]
    periods = t.ticket(saved['tradeId'], kept, 2)['actions']['recordExercise']['periods']
    assert [p['from'] for p in periods] == ['2021-01-13'], periods

    early = t.book(body('2021-01-13', '2021-01-14'))
    elect(ids(early), 1, ('2021-01-13', 'exercised'))
    later = t.book(body('2021-01-14', '2021-01-16', '3.1'))
    elect(ids(later), 1, ('2021-01-14', 'abandoned'), ('2021-01-15', 'exercised'))
    values = (t.value(saved['tradeId'], kept, 2), t.value(saved['tradeId'], successor, 2))
    assert values == (t.value(early['tradeId'], early['instrumentId'], 1), t.value(later['tradeId'], later['instrumentId'], 1)), values
    # A whole replacement leaves an instruction on the instrument it retires. That instrument governs no day of the trade, so
    # the instruction no longer refuses an amendment.
    retired = t.book(body('2021-01-13', '2021-01-16'))
    elect(ids(retired), 1, ('2021-01-15', 'exercised'))
    def change(saved, binding, revision, day, price, policy, effective=None):
        ticket = t.ticket(saved['tradeId'], binding, revision)
        return dict(context=context, draft=restate(ticket['draft'], day, price), tradeId=saved['tradeId'], bindingId=binding,
            expectedRevision=revision, definitionRevisionId=ticket['definitionRevisionId'], reason='Synthetic exercise terms',
            policy=policy, **({'effectiveDay': effective} if effective else {}))
    replaced = t.amend(change(retired, retired['instrumentId'], 1, '2021-01-13', '3.2', 'future_gas_composition_replace_v1'))
    assert replaced['revision'] == 2 and replaced['instrumentId'] != retired['instrumentId'], replaced
    carried = t.amend(change(retired, replaced['instrumentId'], 2, '2021-01-14', '3.2', RUNNING, '2021-01-14'))
    assert carried['revision'] == 3, carried
    print(f'PASS exercise right across a running amendment: a monthly group refuses a cut and carries at a month boundary; an unwithdrawn '
          f'later instruction refuses until withdrawn; each binding instructs its own groups and is worth its twin ({values[0]}, {values[1]}); '
          f'an instruction on a retired instrument does not refuse', flush=True)
