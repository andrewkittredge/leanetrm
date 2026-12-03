"""One retained synthetic close: 22 distinct American option series and 22 distinct
two-month swaps, in separate books and together. Each swap observes one explicitly
selected futures contract daily. Prices are synthetic fixture observations. The
same option/premium/commission rows must result with and without overlapping swap
work. One warm-up and five alternating full/streamed samples use fresh request
state; no calibration result is cached between requests. RSS is sampled at 10Hz.
"""
from datetime import date, datetime, timedelta, timezone
from decimal import Decimal, localcontext, ROUND_HALF_EVEN
from fractions import Fraction
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
from uuid import uuid4

from benchmark_blotter_stream import measure, timed_stream
from check_blotter_stream import grammar
from benchmark_interval_series import environment
from benchmark_ppa_http import api_artifacts
from preview_client import PreviewClient
from preview_fixture import futures_brokers
from synthetic_side_calendars import side_calendar_policy


def prepare(market, manifest):
    # This workload explicitly adds synthetic first-trading facts. The ordinary
    # exchange example leaves them unknown and offers no contract sequence.
    market, count = re.subn(r"('nymex_ng_[0-9]+','first_trading',)'unknown',NULL,NULL,NULL,NULL",
        r"\1'known','2026-10-01','2026-10-01T00:00:00Z','test_utc','execution_qualification'", market)
    from exchange_fixture import MONTHS
    assert count == len(MONTHS), count
    manifest['schedules'] = [dict(curve='nymex_ng', **{'from': '2026-10-01T00:00:00Z'},
                                  to='2027-01-27T00:00:00Z', exampleAt='2026-10-16T16:00:00Z')]
    return market


def run_benchmark(url, manifest, query, *, dotnet, api_pid, owned_root, output,managed_processors):
    try:
        return measured(url, manifest, query, dotnet=dotnet, api_pid=api_pid, output=output,managed_processors=managed_processors)
    except Exception:
        for name in ('app.log', 'postgres.log'):
            source = Path(owned_root)/name
            if source.is_file():
                shutil.copyfile(source, Path(output).with_suffix('.failure-'+name))
        raise


def measured(url, manifest, query, *, dotnet, api_pid, output,managed_processors):
    artifacts=api_artifacts(api_pid)  # Also verifies that this is the runner's marked, disposable API.
    proc=Path('/proc')/str(api_pid)/'environ'
    if proc.is_file():
        entries=proc.read_bytes().decode().split('\0')
        configured=[entry.split('=',1)[1] for entry in entries if entry.startswith('DOTNET_PROCESSOR_COUNT=')]
    else:
        command=subprocess.run(['ps','eww','-p',str(api_pid),'-o','command='],capture_output=True,text=True,check=True,timeout=10).stdout
        configured=re.findall(r'(?:^|\s)DOTNET_PROCESSOR_COUNT=([^\s]+)',command)
    assert configured==[str(managed_processors)], 'The actual owned API did not retain the selected managed processor setting'
    print('OPTION_BLOTTER verified API managed processor environment '+configured[0]+'; no OS CPU cap',flush=True)
    base = PreviewClient(url); base.bootstrap()
    c = PreviewClient(url, 'exchange'); c.opener = base.opener; c.bootstrap(); c.call('profile', {'profile': 'trader'})
    frame = next(f for f in c.call('workspace')['frames'] if f['at'].startswith('2026-10-16'))
    context = dict(snapshotId=frame['id'], knowledgeMode='current')
    catalog = c.call('options/catalog', {**context, 'convention': 'futures_option_premium_v1'})
    option_book, swap_book = catalog['books'][0]['id'], catalog['books'][-1]['id']
    assert option_book != swap_book
    parties = {name+'Id': catalog[plural][0]['id'] for name, plural in [('legalEntity', 'legalEntities'), ('counterparty', 'counterparties')]}
    parties.update({name+'Revision': catalog[plural][0]['revision'] for name, plural in [('legalEntity', 'legalEntities'), ('counterparty', 'counterparties')]})
    selected = sorted((o for o in catalog['options'] if o['settlementPrice'] is not None and o['product'] in ('nymex_on', 'nymex_lo')),
                      key=lambda o: (o['underlyingSeries'], o['right'], Decimal(o['strike'])))[:22]
    assert len(selected) == 22
    options = {}
    for index, option in enumerate(selected):
        signed = 1 if index % 2 == 0 else -1
        premium = str(Decimal(option['premiumTick'])*10)
        booked = c.call('options/book', dict(operationId=str(uuid4()), **context, convention='futures_option_premium_v1',
            bookId=option_book, series=option['series'], definitionRevisionId=option['definitionRevisionId'],
            side='buy' if signed > 0 else 'sell', lots='1', premium=premium, premiumPaymentDate='2026-10-19',
            premiumStyle='premium_paid_up_front', **parties, **futures_brokers(parties)))
        options[booked['tradeId']] = (option, signed, premium)
    print('OPTION_BLOTTER seeded 22 distinct series', flush=True)
    futures = c.call('futures/catalog', {**context, 'convention': 'contract_lot_execution_pnl_v2'})
    underlying = next(k for k in futures['contracts'] if k['curve'] == 'nymex_ng' and k['deliveryFrom'] == '2027-02-01')
    reference = dict(catalogId=manifest['referenceCatalogId'], revisionId=manifest['referenceRevisionId'])
    calendar = dict(revision=reference, code='test_utc_every_day')
    quantity = dict(revision=reference, code='test_gas_quantity')
    payment = dict(frequency='monthly', rule='days_after_period_end', days=2, dayOfMonth=None,
                   dayBasis='calendar_days', shortMonth=None, adjustment='unadjusted', calendar=None,
                   implementation='monthly_payment_date_rules_v1')
    months = [('2026-11-01', '2026-12-01'), ('2026-12-01', '2027-01-01')]

    def side(fixed, strike):
        periods = []
        for start, end in months:
            common = dict(deliveryFrom=start, deliveryTo=end, currency='usd', paymentSchedule=payment)
            if fixed:
                terms = dict(**common, price=strike)
            else:
                observations = []
                day = date.fromisoformat(start)
                while day < date.fromisoformat(end):
                    observations.append(dict(ordinal=len(observations), **{'from': day.isoformat()},
                                             to=(day+timedelta(days=1)).isoformat(), fixingAt=day.isoformat()+'T12:00:00Z'))
                    day += timedelta(days=1)
                terms = dict(**common, curve='nymex_ng', index=None, settlement=None, spread='0', resetFrequency='daily', averagingMethod='arithmetic',
                    contractObservations=dict(implementation='contract_observation_source_v1', historyPolicy='visible_corrections_at_cutoff_v1',
                        role='daily_settlement', expiryPolicy='require_live', selection=dict(mode='exact',
                            contract=dict(revision=dict(catalogId=manifest['catalogId'], revisionId=manifest['revisionId']), id=underlying['id']),
                            promptOffset=None, roll=None, boundaries=None), observations=observations))
            periods.append(dict(amount='3000', fixed=terms if fixed else None, floating=None if fixed else terms))
        return dict(basis='period_total', amount=None, allocation=None, quantity=quantity,
                    priceApplication='period_average_times_quantity_v1', periods=periods,
                    calendarPolicy=side_calendar_policy(calendar, delivery=True, observation=not fixed, payment=True))

    for index in range(22):
        strike = str(Decimal('3') + Decimal(index)/100)
        body = dict(**context, convention='independent_side_financial_swap_v2', operationId=str(uuid4()),
            definitionRevisionId=manifest['revisionId'], bookId=swap_book, commodity='test_gas', swapType='scheduled_financial_swap',
            firstCoefficient='-1', discounting=True, **parties, reason='Synthetic load measurement',
            scheduled=dict(implementation='whole_term_scheduled_financial_swap_v1', first=side(True, strike), second=side(False, strike)))
        c.call('swaps/book', body)
    print('OPTION_BLOTTER seeded 22 distinct swaps with 1,342 daily observations', flush=True)
    view = dict(mode='trades', bookIds=[], portfolioIds=[], groupBy=[], measures=[], pivotConvention=None, priceNumericalPolicy=None)
    current = dict(context={**context, 'convention': 'trading_workspace_v1'}, view=view, bookingCatalog='directory', summaries=[])
    frames, first, complete = timed_stream(c, current)
    print('OPTION_BLOTTER initial mixed stream '+json.dumps(dict(firstRowsMs=first, completeMs=complete)), flush=True)
    grammar(frames)
    common = {**current, 'context': {**current['context'], 'knowledgeMode': 'retained',
                                    'contextId': frames[-1]['catalog']['context']['contextId']}}
    reports = {}
    held = {}
    for name, books in [('options', [option_book]), ('swaps', [swap_book]), ('mixed', [option_book, swap_book])]:
        result = measure(c, {**common, 'view': {**view, 'bookIds': books}}, api_pid)
        assert result['unvalued'] == 0, result
        held[name] = {(r['tradeId'], r['bindingId']): r for r in result['rows']}
        assert len(held[name]) == result['positions'], 'A duplicate trade/binding row was returned'
        reports[name] = {k: v for k, v in result.items() if k != 'rows'}
        print('OPTION_BLOTTER '+name+' '+json.dumps(dict(p50=result['p50'],stageP50Ms=result['stageP50Ms'])), flush=True)
    baseline = os.environ.get('OPENETRM_BENCHMARK_EXPECTATION') == 'serial_baseline'
    report = dict(protocol=__doc__.strip(), measuredAtUtc=datetime.now(timezone.utc).isoformat(), scenarios=1,
                  optionSeries=22, uniqueSwaps=22, swapObservationTerms=1342, scopes=reports,
                  exactScopeParity=False, optionAndPremiumOracles=False, expectation='serial_baseline' if baseline else 'prefetched_candidate',
                  environment=environment(query,dotnet), apiArtifacts=artifacts,
                  processorLimit=dict(managedProcessorCount=managed_processors,verifiedApiEnvironment=configured[0],osCpuCap=False))
    # Preserve completed timings if a later numerical or work-count oracle fails.
    # Such a receipt explicitly remains unqualified.
    Path(output).write_text(json.dumps(report, indent=2))
    assert len(held['options']) == 44 and len(held['swaps']) == 22 and len(held['mixed']) == 66
    assert held['mixed'] == held['options'] | held['swaps'], 'Overlapping calibration changed exact rows, premiums or commissions'
    for row in held['options'].values():
        option, signed, premium = options[row['tradeId']]
        multiplier = Fraction(option['multiplier'])
        if row['component'] == 'option':
            expected = Fraction(option['settlementPrice'])*multiplier*signed
            assert abs(Fraction(row['presentValue'])-expected) <= multiplier*Fraction(option['premiumTick'])/2
        else:
            # The selected curve's rate_curve_lattice30_to_even_18_v1 policy
            # publishes the simple ACT/365F discount factor at eighteen places.
            # Round the factor once, before applying the exact premium quantity.
            with localcontext() as arithmetic:
                arithmetic.prec=80
                factor=(Decimal(1)/(1+Decimal('0.04')*Decimal(3)/365)).quantize(Decimal('1e-18'),rounding=ROUND_HALF_EVEN)
            expected = -Fraction(premium)*multiplier*signed*Fraction(factor)
            assert Fraction(row['presentValue']) == expected, (row['presentValue'], expected)
    work = reports['mixed']['evaluatedWork']
    if not baseline:
        assert work['options']['pricing']['uniqueSeries'] == 22 and work['options']['sources'] == 1
        assert work['swapPreparation'] == dict(contextReads=1, discountReads=1), work
        assert reports['options']['evaluatedWork']['options']['prefetchedSources'] == 0
        assert work['options']['prefetchedSources'] == 1, 'Run the candidate with at least two managed processors; mixed calibration must prefetch'
        assert work['options']['pricing']==reports['options']['evaluatedWork']['options']['pricing'], 'Overlap must not duplicate calibration or scenario tree work'
    report.update(exactScopeParity=True,optionAndPremiumOracles=True)
    Path(output).write_text(json.dumps(report, indent=2))
    print('PASS option prefetch: exact separate/mixed scope parity, settlement and premium oracles', flush=True)
