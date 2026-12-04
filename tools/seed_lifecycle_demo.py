"""Explicit end-of-day examples inside the matching disposable preview only.

Fixture prices are invented observations, distinct from the original trader marks.
Product configuration and enrollment use the normal authenticated HTTP operations.
"""
from copy import deepcopy
from datetime import datetime, timedelta, timezone
import json
from pathlib import Path
from uuid import NAMESPACE_URL, uuid5

from preview_client import PreviewClient
from scheduler_fixture import DEMO_WINDOW

DAYS = {'baseline': '2021-02-01', 'exchange': '2026-12-01'}


def identifier(catalog, name):
    return str(uuid5(NAMESPACE_URL, f'openetrm:eod-demo:{catalog}:{name}'))


def prepare_market(market, manifest, example):
    """Declare separate settlement curves before sealing; never relabel a trader mark."""
    if example != 'exchange':
        return market
    catalog, revision = manifest['catalogId'], manifest['revisionId']
    additions = f"""INSERT INTO market_data.curves
 SELECT(jsonb_populate_record(NULL::market_data.curves,to_jsonb(c)||jsonb_build_object(
 'code',c.code||'_eod_settlement','name','Synthetic EOD settlement: '||c.name,'direct_role','daily_settlement'))).*
 FROM market_data.curves c JOIN ref_data.futures_products p ON(p.catalog_id,p.revision_id,p.code)=(c.reference_catalog_id,c.reference_revision_id,c.code)
 WHERE(c.catalog_id,c.revision_id,c.rule,c.direct_role,p.settlement_method)=('{catalog}','{revision}','direct','trader_mark','cash');
 INSERT INTO market_data.curve_members SELECT m.catalog_id,m.revision_id,m.curve_code||'_eod_settlement',m.contract_id,m.ordinal
 FROM market_data.curve_members m WHERE(m.catalog_id,m.revision_id)=('{catalog}','{revision}')
 AND EXISTS(SELECT 1 FROM market_data.curves c WHERE(c.catalog_id,c.revision_id,c.code)=(m.catalog_id,m.revision_id,m.curve_code||'_eod_settlement'));
"""
    marker = f"UPDATE market_data.revisions SET state='sealed' WHERE catalog_id='{catalog}' AND id='{revision}';"
    if market.count(marker) != 1:
        raise ValueError('The EOD fixture requires its exact draft sealing boundary')
    return market.replace(marker, additions + marker)


def finish_market(query, manifest, example):
    """Supply labelled synthetic daily/final evidence, and one EOD frame with its exact pins."""
    catalog, revision = manifest['catalogId'], manifest['revisionId']
    day, cutoff = DAYS[example], '16:00:00' if example == 'baseline' else '19:30:00'
    at = day + 'T' + cutoff + 'Z'
    source_at = {'baseline':'2020-12-18T16:00', 'exchange':'2026-10-16T16:00'}[example]
    original = next(f for f in manifest['frames'] if f['at'].startswith(source_at))
    pins = ','.join("'"+p+"'::uuid" for p in original['observationIds'])
    # These flat illustrative settlements intentionally use the original fixture's stated numbers.
    # Their own role, event key and observed instant make them new synthetic facts, not conversions of marks.
    query(f"""INSERT INTO market_data.observations
 SELECT o.catalog_id,md5('eod/'||o.id::text||'/{at}/'||r.role)::uuid,o.definition_revision_id,o.series_id,o.reference_catalog_id,o.reference_revision_id,
 o.source_code,'synthetic_eod/'||o.id::text||'/{at}/'||r.role,'1',r.role,'final','{at}',clock_timestamp(),o.value,NULL
 FROM market_data.observations o CROSS JOIN LATERAL(SELECT o.role UNION SELECT 'daily_settlement'
 WHERE o.role='trader_mark' AND EXISTS(SELECT 1 FROM market_data.series s JOIN market_data.curve_members m ON(m.catalog_id,m.revision_id,m.contract_id)=(s.catalog_id,s.revision_id,s.contract_id)
 WHERE(s.catalog_id,s.revision_id,s.id)=(o.catalog_id,o.definition_revision_id,o.series_id) AND m.curve_code LIKE '%_eod_settlement'))r(role)
 WHERE o.catalog_id='{catalog}' AND o.id IN({pins}) AND NOT EXISTS(SELECT 1 FROM market_data.series s JOIN market_data.contracts c ON(c.catalog_id,c.revision_id,c.id)=(s.catalog_id,s.revision_id,s.contract_id)
 WHERE(s.catalog_id,s.revision_id,s.id)=(o.catalog_id,o.definition_revision_id,o.series_id) AND c.futures_option_series_code IS NOT NULL);
 INSERT INTO market_data.observations
 SELECT o.catalog_id,md5('eod/final/'||o.id::text||'/'||r.role)::uuid,o.definition_revision_id,o.series_id,o.reference_catalog_id,o.reference_revision_id,
 o.source_code,'synthetic_eod/final/'||o.id::text||'/'||r.role,'1',r.role,'final',c.expiry_at,clock_timestamp(),o.value,NULL
 FROM market_data.observations o JOIN market_data.series s ON(s.catalog_id,s.revision_id,s.id)=(o.catalog_id,o.definition_revision_id,o.series_id)
 JOIN market_data.contracts c ON(c.catalog_id,c.revision_id,c.id)=(s.catalog_id,s.revision_id,s.contract_id)
 CROSS JOIN unnest(ARRAY['daily_settlement','final_contract_settlement'])r(role)
 WHERE o.catalog_id='{catalog}' AND o.id IN({pins}) AND c.kind='future' AND c.expiry_at<='{at}';""")
    if example == 'exchange':
        query(f"""INSERT INTO market_data.observations
 SELECT o.catalog_id,md5('eod/opening/'||o.id::text)::uuid,o.definition_revision_id,o.series_id,o.reference_catalog_id,o.reference_revision_id,
 o.source_code,'synthetic_eod/opening/'||o.id::text,'1','daily_settlement','final',o.observed_at,clock_timestamp(),o.value,NULL
 FROM market_data.observations o WHERE o.catalog_id='{catalog}' AND o.id IN({pins}) AND o.role='trader_mark'
 AND EXISTS(SELECT 1 FROM market_data.series s JOIN market_data.curve_members m ON(m.catalog_id,m.revision_id,m.contract_id)=(s.catalog_id,s.revision_id,s.contract_id)
 WHERE(s.catalog_id,s.revision_id,s.id)=(o.catalog_id,o.definition_revision_id,o.series_id) AND m.curve_code LIKE '%_eod_settlement');""")
        # The two December NG calls straddle this explicitly invented expiry settlement.
        query(f"""INSERT INTO market_data.observations
 SELECT o.catalog_id,md5('eod/option_expiry/'||o.id::text)::uuid,o.definition_revision_id,o.series_id,o.reference_catalog_id,o.reference_revision_id,
 o.source_code,'synthetic_eod/option_expiry/'||o.id::text,'1','daily_settlement','final','2026-11-24T19:30:00Z',clock_timestamp(),3.25,NULL
 FROM market_data.observations o JOIN market_data.series s ON(s.catalog_id,s.revision_id,s.id)=(o.catalog_id,o.definition_revision_id,o.series_id)
 JOIN market_data.contracts c ON(c.catalog_id,c.revision_id,c.id)=(s.catalog_id,s.revision_id,s.contract_id)
 WHERE o.catalog_id='{catalog}' AND o.id IN({pins}) AND c.futures_series_code='nymex_ng_20261201';""")
    allowed = "AND role IN('daily_settlement','parameter','final_contract_settlement','index_fixing')" if example=='exchange' else ''
    def frame_at(instant):
        selected = json.loads(query(f"SELECT jsonb_agg(id ORDER BY id) FROM(SELECT DISTINCT ON(series_id,CASE WHEN role IN('final_contract_settlement','index_fixing') THEN 'frozen' ELSE 'variable' END) id FROM market_data.observations WHERE catalog_id='{catalog}' AND definition_revision_id='{revision}' AND observed_at<='{instant}' {allowed} AND (source_event_id LIKE 'synthetic_eod/%' OR role='index_fixing' OR id IN({pins})) ORDER BY series_id,CASE WHEN role IN('final_contract_settlement','index_fixing') THEN 'frozen' ELSE 'variable' END,observed_at DESC)selected;"))
        return dict(at=instant, observationIds=selected, curveContracts=deepcopy(original['curveContracts']))
    frame = frame_at(at)
    if example == 'exchange':
        curves = json.loads(query(f"SELECT coalesce(jsonb_object_agg(code,left(code,length(code)-length('_eod_settlement'))),'{{}}') FROM market_data.curves WHERE(catalog_id,revision_id)=('{catalog}','{revision}') AND code LIKE '%_eod_settlement';"))
        frame['curveContracts'].update({curve:deepcopy(original['curveContracts'][source]) for curve,source in curves.items()})
        for source in curves.values():
            del frame['curveContracts'][source]
    manifest['frames'].append(frame)
    close_ats = [at]
    if example == 'exchange':
        first = frame_at('2026-11-24T19:30:00Z')
        first['curveContracts'] = deepcopy(frame['curveContracts'])
        manifest['frames'].append(first)
        close_ats.insert(0, first['at'])
    setup = deepcopy(original)
    setup['at'] = (datetime.fromisoformat(original['at'])+timedelta(seconds=1)).isoformat().replace('+00:00','Z')
    setup.pop('closeId', None)
    manifest['frames'].append(setup)
    manifest['eodDemo'] = dict(day=day, at=at, session='demo_eod', setupAt=setup['at'], sourceAt=original['at'], closeAts=close_ats)


class DemoCommands:
    """Retain timed requests; reconcile bookings by status and configuration by its native receipt."""
    def __init__(self, url, example, root, run_id):
        self.path = root / f'{example}-eod-commands.json'
        self.saved = json.loads(self.path.read_text()) if self.path.exists() else {}
        self.client = PreviewClient(url, example)
        if self.client.call('health') != dict(mode='local-synthetic-preview', runId=run_id):
            raise ValueError('The EOD API does not match the owned database')
        self.bootstrap = self.client.bootstrap()
        self.actor = None

    def profile(self, actor):
        if self.actor != actor:
            self.client.call('profile', dict(profile=actor))
            self.actor = actor

    def write(self, name, path, body, actor='trader'):
        if name in self.saved and (self.saved[name]['path'],self.saved[name]['actor']) != (path,actor):
            raise ValueError('The EOD seed request plan changed')
        self.profile(actor)
        statuses = {'options/book':'options/status', 'gas/composition/book':'gas/composition/status', 'gas/quantities/record':'gas/quantities/status'}
        if name in self.saved and path in statuses:
            prior = self.client.call(statuses[path], dict(operationId=self.saved[name]['body']['operationId']))
            if prior.get('found') is not False:
                return prior
            # A missing status cannot prove that a prior writer has finished. Preserve its exact source and request.
            raise RuntimeError('The EOD seed has an unresolved '+name+' request; reconcile its original outcome before retrying.')
        if name not in self.saved:
            self.saved[name] = dict(path=path, body=body, actor=actor)
            self.path.write_text(json.dumps(self.saved, indent=2)+'\n')
            self.path.chmod(0o600)
        request = self.saved[name]
        return self.client.call(path, request['body'])


def install_close(query, manifest):
    from seed_session_closes import publish_session, record_close
    demo = manifest['eodDemo']
    frame = next(f for f in manifest['frames'] if f['at'] == demo['at'])
    publish_session(query, manifest, 'demo_eod', 'Synthetic end of day', [dict(curves=sorted(frame['curveContracts']),
        cutoff=demo['at'][11:19], **{'from':demo['closeAts'][0][:10], 'to':(datetime.fromisoformat(demo['day'])+timedelta(days=1)).date().isoformat()})])
    for at in demo['closeAts']:
        selected = next(f for f in manifest['frames'] if f['at']==at)
        retained = [(source['revisionId'], f) for source in manifest.get('inputMarkets', []) for f in source['frames'] if f['at']==at]
        demo['closeId'] = record_close(query, manifest, 'demo_eod', 1, selected, retained=retained)


def seed(url, run_id, owned_root, query, manifest, example):
    root = Path(owned_root).resolve()
    if not (root/'data/postmaster.pid').is_file() or (root/'.openetrm-preview').read_text() != run_id:
        raise ValueError('EOD seeding requires the matching live disposable preview')
    if Path(query('SHOW unix_socket_directories;')).resolve() != root:
        raise ValueError('EOD setup must use the owned database socket')
    commands = DemoCommands(url, example, root, run_id)
    c = commands.client
    catalog = manifest['catalogId']
    if (commands.bootstrap['catalogId'],commands.bootstrap['workspaceId']) != (catalog,manifest['workspaceId']):
        raise ValueError('The EOD API catalog/workspace does not match the selected example')
    issuer = {'baseline':'https://preview.invalid', 'exchange':'https://exchange-preview.invalid'}[example]
    # The synthetic author can inspect the exact trade setup it authors. Runtime grants remain unchanged.
    for actor, permissions in [('editor', ['ReadTrades','ReadGasOwnedHoldings']),
                               ('trader', ['RunJobs','ConfigureGasOwnedHoldings','ReadGasOwnedHoldings','RecordGasOwnedHoldings'])]:
        values = ','.join("'"+p+"'" for p in permissions)
        missing = f"SELECT DISTINCT g.role_id,p FROM security.role_grants g JOIN security.identity_bindings b ON b.principal_id=g.principal_id CROSS JOIN unnest(ARRAY[{values}])p WHERE b.issuer='{issuer}' AND b.subject='{actor}' AND NOT EXISTS(SELECT 1 FROM security.role_permissions existing WHERE(existing.role_id,existing.permission)=(g.role_id,p))"
        if query('SELECT EXISTS('+missing+');') == 't':
            query('INSERT INTO security.role_permissions '+missing+' ON CONFLICT DO NOTHING;')
    commands.profile('trader')
    workspace = c.call('workspace')
    frame = next(f for f in workspace['frames'] if canonical_instant(f['at'])==canonical_instant(manifest['eodDemo']['setupAt']))
    selected = dict(snapshotId=frame['id'], convention='trading_workspace_v1', knowledgeMode='current')
    key = lambda name: identifier(catalog, name)
    def view(actor='trader'):
        commands.profile(actor)
        return c.call('lifecycle/view', selected)
    def policy(action):
        return str(uuid5(NAMESPACE_URL, f'openetrm:preview-demo-policy:{catalog}:{action}'))
    def canonical(at):
        return canonical_instant(at).isoformat(timespec='microseconds').replace('+00:00','Z')
    margin_policies, gaps = {}, []
    setup = view()
    futures = setup['futuresSetup']

    def margin(row):
        curve, contract = row['mark_curve'], row['contract_id']
        scope = contract + ':' + row['book_id']
        if scope in margin_policies:
            return margin_policies[scope]
        settlement = curve+'_eod_settlement' if example == 'exchange' and row['settlement_method']=='cash' else curve
        delivery = None
        if row['settlement_method'] == 'physical':
            if curve != 'nymex_ng':
                raise ValueError('The demo has no qualified physical continuation for '+curve)
            account, delivery_id = key('account:'+scope), key('delivery:'+scope)
            last = query(f"SELECT id FROM market_data.contracts WHERE(catalog_id,revision_id) =('{catalog}','{row['definition_revision_id']}') AND futures_series_code LIKE 'nymex_ng_%' ORDER BY expiry_at DESC LIMIT 1;")
            context = view()['context']
            commands.write('account:'+scope, 'lifecycle/gas/configure', dict(operationId=key('save-account:'+scope), context=context,
                accountId=account, action='account', selection=dict(code='synthetic_eod_'+contract.replace('-','')[:16], kind='owned_inventory',
                    bookId=row['book_id'], legalEntityId=row['legal_entity_id'], legalEntityRevision=int(row['legal_entity_revision']),
                    counterpartyId=None, counterpartyRevision=None, referenceCatalogId=row['reference_catalog_id'], referenceRevisionId=row['reference_revision_id'],
                    definitionRevisionId=row['definition_revision_id'], markCurve=curve, markContractId=last,
                    quantity=row['quantity_code'], currency=row['currency_code'], location=row['location_code'],
                    titlePolicy='explicit_accepted_title_v1', lossPolicy='separate_evidenced_loss_v1', effectiveAt='2026-10-01T00:00:00Z')))
            physical_policy = key('physical-evidence-policy')
            commands.write('physical-evidence-policy', 'lifecycle/policies/save', dict(operationId=key('save-physical-evidence-policy'),
                policyId=physical_policy, expectedRevision=0, action='gas.futures.delivery', mode='manual', fromAt=DEMO_WINDOW[0], untilAt=DEMO_WINDOW[1], implementation='explicit_lifecycle_action_policy_v1'))
            bounds = json.loads(query(f"SELECT jsonb_build_object('from',delivery_from,'to',delivery_to) FROM market_data.contracts WHERE(catalog_id,revision_id,id)=('{catalog}','{row['definition_revision_id']}','{contract}');"))
            due = (datetime.fromisoformat(bounds['to']).replace(tzinfo=timezone.utc)+timedelta(days=1,hours=12)).isoformat().replace('+00:00','Z')
            commands.write('delivery:'+scope, 'lifecycle/futures/delivery/configure', dict(operationId=key('save-delivery:'+scope), expectedRevision=0,
                context=view()['context'], profile=dict(id=delivery_id, name='Synthetic EOD gas continuation', implementation='gas_future_physical_delivery_v1',
                    definitionRevisionId=row['definition_revision_id'], contractId=contract, accountId=account,
                    fromAt=bounds['from']+'T00:00:00Z', toAt=bounds['to']+'T00:00:00Z', cashDueAt=due, carrying='currency_curve_v1',
                    principalIncrement='0.01', principalTie='to_even', principalScope='delivery_cumulative_principal_total_v1',
                    correctionDuePolicy='contractual_principal_due_v1', actionPolicyId=physical_policy, actionPolicyRevision=1)))
            delivery = dict(id=delivery_id, revision=1)
        pid = key('margin:'+scope)
        final = canonical(row['expiry_at'])
        daily = canonical(manifest['eodDemo']['sourceAt'])
        occurrences = [dict(id=key('margin:'+scope+':final'), at=final, dueAt=final, phase='final')]
        if daily < final:
            occurrences.insert(0, dict(id=key('margin:'+scope+':daily'), at=daily, dueAt=daily, phase='daily'))
        terms = dict(id=pid, definitionRevisionId=row['definition_revision_id'], contractId=contract, settlementCurve=settlement,
            referenceCatalogId=row['reference_catalog_id'], referenceRevisionId=row['reference_revision_id'], currency=row['currency_code'],
            fromAt='2020-01-01T00:00:00Z' if example=='baseline' else '2026-10-01T00:00:00Z',
            untilAt='2022-01-01T00:00:00Z' if example=='baseline' else '2027-06-01T00:00:00Z', opening='include_opening_instant',
            increment='0.01', tie='to_even', stage='payment_total', roundingScope='held_binding_difference_payment_total_v1',
            implementation='dated_futures_margin_policy_v2', delivery=delivery, occurrences=occurrences)
        commands.write('margin:'+scope, 'lifecycle/futures/policies/save', dict(operationId=key('save-margin:'+scope), expectedRevision=0, context=view('editor')['context'], policy=terms), 'editor')
        margin_policies[scope] = pid
        return pid

    for row in futures:
        if row['settlement_method']=='physical' and row['mark_curve']!='nymex_ng':
            gaps.append(dict(tradeId=row['trade_id'], curve=row['mark_curve'], reason='physical_continuation_adapter_unavailable'))
            continue
        pid = margin(row)
        commands.write('adopt:'+row['trade_id'], 'lifecycle/futures/adopt', dict(operationId=key('adopt:'+row['trade_id']),
            context=view()['context'], tradeId=row['trade_id'], bindingId=row['binding_id'], expectedRevision=int(row['revision']),
            policyId=pid, policyRevision=1, adoption='native_execution_inception_v1'))
    if example == 'baseline':
        for occurrence in view()['swapOccurrences']:
            name = 'swap:'+':'.join(str(occurrence[k]) for k in ('trade_id','membership_ordinal','payment_ordinal'))
            commands.write(name, 'lifecycle/swaps/configure', dict(operationId=key('save:'+name), profileId=key(name),
                tradeId=occurrence['trade_id'], expectedRevision=0, originRevision=int(occurrence['origin_revision']), action='swap.determine',
                policyId=policy('swap.determine'), policyRevision=1, membershipOrdinal=int(occurrence['membership_ordinal']),
                paymentOrdinal=int(occurrence['payment_ordinal']), deliveryFrom=occurrence['delivery_from'], deliveryTo=occurrence['delivery_to'],
                referenceCatalogId=occurrence['reference_catalog_id'], referenceRevisionId=occurrence['reference_revision_id'],
                currency=occurrence['currency_code'], decimalPlaces=int(occurrence['decimal_places']), roundingPolicy='currency_minor_units_to_even_v1',
                duePolicy='swap_due_nominal_v1', recognitionPolicy='swap_completed_period_trading_pnl_v1', correctionPolicy='swap_explicit_correction_due_v1'))
    else:
        seed_options(commands, manifest, frame, futures, margin, view, key, policy, query)
    now = datetime.now(timezone.utc)
    schedule = dict(requestId=key('enroll-sweep'), name='Synthetic end of day · '+example, operation='lifecycle_action_v1',
        dueAt=(now-timedelta(seconds=1)).isoformat(), expiresAt=(now+timedelta(days=30)).isoformat(), intervalSeconds=60,
        timeZone='UTC', misfire='run_once', overlap='forbid', timeoutSeconds=30, maximumAttempts=2, profileId=None, profileVersion=None)
    books = sorted({r['book_id'] for r in futures})
    enrolled = commands.write('enroll-sweep', 'lifecycle/sweeps/enroll', dict(schedule=schedule, enrollmentId=key('sweep'), expectedRevision=0,
        jobId=None, expectedJobVersion=None, source=dict(session='demo_eod', bookIds=books,
            actions=['futures.margin','swap.determine'] if example=='baseline' else ['futures.margin','option.expiry'],
            futuresPolicyId=policy('futures.margin'), futuresPolicyRevision=1, physicalDelivery=True,
            swapDuePolicy='swap_period_ended_by_close_business_day_v1' if example=='baseline' else None,
            discoveryPolicy='lifecycle_close_sweep_v1', knowledgePolicy='current_knowledge_at_execution_v1',
            pageLimit=8, dispatchLimit=8, childTimeoutSeconds=30, childMaximumAttempts=2,
            **{'from':manifest['eodDemo']['closeAts'][0][:10], 'to':(datetime.fromisoformat(DAYS[example])+timedelta(days=1)).date().isoformat()})))
    if example=='baseline':
        seed_daily_gas(commands, manifest, frame, schedule, key, policy)
    receipt = dict(**manifest['eodDemo'], jobId=enrolled['job']['id'], configuredFutures=len(futures)-len(gaps), setupGaps=gaps)
    path = root/f'{example}-eod-demo.json'
    path.write_text(json.dumps(receipt, indent=2)+'\n');path.chmod(0o600)
    return receipt


def seed_options(commands, manifest, frame, futures, margin, view, key, policy, query):
    from decimal import Decimal
    from preview_fixture import futures_brokers
    c = commands.client
    commands.profile('trader')
    context = dict(snapshotId=frame['id'], convention='futures_option_premium_v1', knowledgeMode='current')
    choices = c.call('options/catalog', context)
    gas = next(r for r in futures if r['mark_curve']=='nymex_ng')
    linked = deepcopy(gas)
    linked.update(json.loads(query(f"SELECT jsonb_build_object('contract_id',id,'expiry_at',expiry_at) FROM market_data.contracts WHERE(catalog_id,revision_id,futures_series_code)=('{manifest['catalogId']}','{gas['definition_revision_id']}','nymex_ng_20261201');")))
    pid = margin(linked)
    commands.profile('trader')
    parties = dict(legalEntityId=gas['legal_entity_id'], legalEntityRevision=int(gas['legal_entity_revision']),
        counterpartyId=choices['counterparties'][0]['id'], counterpartyRevision=int(choices['counterparties'][0]['revision']))
    for strike in ('3.15','3.35'):
        option = next(o for o in choices['options'] if o['series'].startswith('nymex_on_20261201_') and o['right']=='call' and Decimal(o['strike'])==Decimal(strike))
        name = 'option:'+strike
        result = commands.write(name, 'options/book', dict(**context, **parties, **futures_brokers(parties), operationId=key('book:'+name),
            bookId=gas['book_id'], definitionRevisionId=option['definitionRevisionId'], series=option['series'], side='buy', lots='1',
            premium='0.125', premiumPaymentDate='2026-10-19', premiumStyle='premium_paid_up_front', memo='Synthetic EOD expiry example'))
        commands.write('configure:'+name, 'lifecycle/options/configure', dict(operationId=key('configure:'+name), tradeId=result['tradeId'],
            action='option.expiry', expectedRevision=0, policyId=policy('option.expiry'), policyRevision=1,
            marginPolicyId=pid, marginPolicyRevision=1, futureMarkCurve='nymex_ng', expiryCurve='nymex_ng'))


def seed_daily_gas(commands, manifest, frame, schedule, key, policy):
    from preview_fixture import gas_purchase
    c = commands.client
    commands.profile('trader')
    before = dict(snapshotId=frame['id'], convention='physical_gas_fixed_quantity_v4', knowledgeMode='current')
    choices = c.call('gas/catalog', before)
    body = gas_purchase(before, choices, fee=None)
    body['operationId'] = key('daily-gas-booking')
    body['physicalSides'][0].update(deliveryTo='2021-01-02', quantityBasis='per_operating_day', quantity='100')
    result = commands.write('daily-gas-booking', 'gas/composition/book', body)
    eod = next(f for f in c.call('workspace')['frames'] if f['at'].startswith(manifest['eodDemo']['day']+'T'))
    after = dict(snapshotId=eod['id'], convention='physical_gas_fixed_quantity_v4', knowledgeMode='current')
    quantities = c.call('gas/quantities/read', dict(context=after, tradeId=result['tradeId'], selectionPolicy='operational_projection_v1'))
    obligation = quantities['rows'][0]['obligationId']
    for kind, status in [('scheduled','provisional'),('allocated','final')]:
        commands.write('daily-gas-'+kind, 'gas/quantities/record', dict(context=after, tradeId=result['tradeId'], expectedRevision=1,
            operationId=key('daily-gas-'+kind), obligationId=obligation, day='2021-01-01', quantity='100', kind=kind,
            status=status, expectedPreviousId=None, evidence='Synthetic EOD example: independently supplied '+kind+' quantity'))
    source = dict(bookIds=[body['bookId']], **{'from':'2021-01-01','to':'2021-01-02'},
        discoveryPolicy='gas_billing_scope_reassessment_v1', selectionPolicy='final_allocated_billing_v1',
        billingProfile='gas_final_daily_entry_cash_v1', roundingPolicy='currency_minor_units_to_even_v1',
        scheduledPolicy='manual_scheduled_quantity_v1', processingConvention='gas_processing_instant_utc_v1',
        knowledgePolicy='current_knowledge_at_execution_v1', policyId=policy('gas.bill_daily'), policyRevision=1, mode='review',
        readinessDelaySeconds=0, pageLimit=8, dispatchLimit=8, childTimeoutSeconds=30, childMaximumAttempts=2)
    commands.write('enroll-daily-gas', 'gas/billing/enroll', dict(enrollmentId=key('daily-gas-enrollment'), expectedRevision=0,
        jobId=None, expectedJobVersion=None, source=source,
        schedule={**schedule, 'requestId':key('enroll-daily-gas'), 'name':'Synthetic daily gas · review'}))


def canonical_instant(at):
    value = datetime.fromisoformat(at)
    if value.tzinfo is None or value.utcoffset()!=timedelta(0):
        raise ValueError('An EOD source requires an explicit UTC instant')
    return value.astimezone(timezone.utc)
