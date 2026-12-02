"""Compare pricing stages and ticket entry on one owned synthetic portfolio.

The portfolio has the standard eight futures, sixteen financial swaps, eight
heat-rate swaps and five short PPAs, plus 26 distinct three-Side gas contracts.
Gas spans 31 days, with two physical Sides and one fixed fee; each contract has
a different fee. All measurements use one retained close and one base scenario.
Stage intervals are client-observed arrival times, including reads, preparation,
pricing and transport; they are not a CPU profile. No production inputs are used.
"""
from datetime import datetime, timezone
from decimal import Decimal
import json
from pathlib import Path
import statistics
import shutil
import time
from uuid import uuid4

from benchmark_blotter_stream import SAMPLES, measure, retained, seeded
from benchmark_interval_series import environment
from benchmark_ppa_http import api_artifacts, ProcessRssSampler
from check_blotter_stream import STREAM, grammar, rows
from preview_fixture import trade_booking
from synthetic_side_calendars import side_calendar_policy


def seed_gas(c, frame, indices=range(26)):
    context = dict(snapshotId=frame['id'], convention='physical_gas_fixed_quantity_v4', knowledgeMode='current')
    catalog = c.call('gas/catalog', context)
    reference = next(v['reference'] for v in catalog['sideCalendars'] if v['code'] == 'test_utc_every_day')

    def physical(code, point, direction, quantity, link):
        location = next(v for v in catalog['locations'] if v['deliveryPoint'] == point)
        return dict(code=code, pipeline=location['pipeline'], zone=location['zone'], deliveryPoint=point,
                    product=location['product'], direction=direction, deliveryFrom='2021-01-01', deliveryTo='2021-02-01',
                    quantityBasis='period_total_equal_days', quantity=quantity, link=link,
                    calendarPolicy=side_calendar_policy(reference, delivery=True, observation=False, payment=False))

    expected = {}
    for index in indices:
        fee = Decimal('0.1') + index * Decimal('0.01')
        body = dict(**context, **trade_booking(), operationId=str(uuid4()), bookId=catalog['books'][0]['id'],
                    definitionRevisionId=catalog['locations'][0]['definitionRevisionId'], gasSetupId=catalog['gasSetupId'],
                    discounting=False, profile='fixed_gas_composition_v1',
                    physicalSides=[physical('receipt', 'synthetic_gas_point_a', 'receive', '1000', None),
                                   physical('delivery', 'synthetic_gas_point_b', 'deliver', None,
                                            dict(source='receipt', formula='gross_less_fraction', fraction='0.02'))],
                    cashSides=[dict(code='usage', role='fee', share='1', direction='pay', source='delivery', stage='delivery',
                                    price=str(fee), tariffCode=None, paymentAt='2021-02-02T00:00:00Z',
                                    calendarPolicy=side_calendar_policy(reference, delivery=True, observation=False, payment=True))])
        booked = c.call('gas/composition/book', body)
        # Independent cash arithmetic from the fixture's 3.2/3.1 gas marks.
        expected[booked['tradeId']] = Decimal('1000') * Decimal('3.2') - Decimal('980') * (Decimal('3.1') + fee)
    return expected


def check_gas_values(rows, expected):
    gas = [row for row in rows if row['instrumentType'] == 'physical_gas']
    identities = [row['tradeId'] for row in gas]
    assert len(identities) == len(set(identities)) == len(expected), 'Every seeded gas trade must appear exactly once'
    assert set(identities) == set(expected), 'Gas holdings differ from the seeded workload'
    for row in gas:
        assert Decimal(row['presentValue']) == expected[row['tradeId']]


def check_gas_preparation(work):
    # All 26 contracts have their own retained terms, but share one exact setup.
    # Loading that setup or planning the header/term query per contract is redundant.
    gas = work['gasPreparation']
    assert gas == dict(composedBindings=26, headerBatches=1, termBatches=1, assignmentReads=1), gas


def run_benchmark(url, manifest, query, *, dotnet, api_pid, run_id, owned_root, output):
    try:
        return measured(url, manifest, query, dotnet=dotnet, api_pid=api_pid, run_id=run_id, owned_root=owned_root, output=output)
    except Exception:
        # Only this disposable synthetic fixture's logs. Retain failure evidence
        # outside the repository before the launcher removes its owned database.
        for name in ('app.log', 'postgres.log'):
            source = Path(owned_root)/name
            if source.is_file():
                shutil.copyfile(source, Path(output).with_suffix('.failure-'+name))
        raise


def measured(url, manifest, query, *, dotnet, api_pid, run_id, owned_root, output):
    c = seeded(url, manifest, run_id, owned_root)
    frame = next(f for f in c.call('workspace')['frames'] if f['at'].startswith('2020-12-18T16:00:00'))
    expected = seed_gas(c, frame)
    print('BLOTTER_STAGE seeded 63 synthetic positions', flush=True)
    context = dict(snapshotId=frame['id'], convention='trading_workspace_v1', knowledgeMode='current')
    view = dict(mode='trades', bookIds=[], portfolioIds=[], groupBy=[], measures=[], pivotConvention=None, priceNumericalPolicy=None)
    body = retained(c, context, view)
    result = measure(c, body, api_pid)
    print('BLOTTER_STAGE workspace/stream parity and samples complete: '+json.dumps(result['p50']), flush=True)
    assert result['positions'] == 63 and result['unvalued'] == 0, result['positions']
    check_gas_values(result['rows'], expected)
    check_gas_preparation(result['evaluatedWork'])
    stages, catalog_ms = [], []
    with ProcessRssSampler(api_pid) as memory:
        for _ in range(SAMPLES):
            started = previous = time.perf_counter()
            arrivals, frames = {}, []
            for event in c.stream(STREAM, body):
                now = time.perf_counter()
                if event['type'] == 'rows':
                    kinds = {row['instrumentType'] for row in event['rows']}
                    key = '+'.join(sorted(kinds))
                    arrivals[key] = arrivals.get(key, 0) + (now - previous) * 1000
                    previous = now
                elif event['type'] == 'start':
                    arrivals['preparation'] = (now - started) * 1000
                    previous = now
                elif event['type'] == 'complete':
                    arrivals['completion'] = (now - previous) * 1000
                frames.append(event)
            grammar(frames)
            assert rows(frames) == result['rows']
            stages.append(arrivals)
            print('BLOTTER_STAGE arrival intervals: '+json.dumps(arrivals), flush=True)
            started = time.perf_counter()
            catalog = c.call('futures/catalog', {**body['context'], 'convention': manifest['futuresConvention']})
            catalog_ms.append((time.perf_counter() - started) * 1000)
            assert catalog['kind'] == 'priced_contracts' and catalog['contracts']
            assert catalog['context'] == frames[-1]['catalog']['context']
    report = dict(measuredAtUtc=datetime.now(timezone.utc).isoformat(), protocol=__doc__.strip(), sampleCount=SAMPLES,
                  scenarios=1, context='retained 2020-12-18 close', gas=dict(uniqueContracts=26, physicalDaysPerContract=62, fixedPaymentsPerContract=1),
                  **{k: v for k, v in result.items() if k != 'rows'},
                  stageSamplesMs=stages, stageP50Ms={key: statistics.median(sample.get(key, 0) for sample in stages)
                                                   for key in sorted({key for sample in stages for key in sample})},
                  futuresCatalog=dict(samplesMs=catalog_ms, p50Ms=statistics.median(catalog_ms)),
                  stageApiRss=memory.report(), environment=environment(query, dotnet), apiArtifacts=api_artifacts(api_pid))
    # Unmeasured correctness case: cross the bounded read size, then verify that
    # the original knowledge cut still excludes the seven later-known bookings.
    later = seed_gas(c, frame, range(26, 33))
    old = c.call('trading/workspace', body)['blotter']
    assert old['holdings'] == result['rows'], 'Later-known gas bindings leaked into the retained read'
    current = c.call('trading/workspace', {**body, 'context': context})['blotter']
    check_gas_values(current['holdings'], {**expected, **later})
    assert current['work']['gasPreparation'] == dict(composedBindings=33, headerBatches=2, termBatches=2, assignmentReads=2)
    report['crossBatchProof'] = dict(uniqueGasContracts=33, earlierCutGasContracts=26, preparation=current['work']['gasPreparation'])
    print('PASS gas input batches: 33 exact values across two bounded batches; the original cut retains only its 26 known bindings', flush=True)
    Path(output).write_text(json.dumps(report, indent=2))
    print('BLOTTER_STAGE_BENCHMARK=' + json.dumps({key: report[key] for key in ('positions', 'uniqueContracts', 'evaluatedWork', 'p50', 'stageP50Ms', 'futuresCatalog', 'apiRss')}), flush=True)
