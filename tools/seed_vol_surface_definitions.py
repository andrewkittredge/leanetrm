"""Explicit synthetic volatility surface definition publishing helper for disposable checks and demo previews.
Publishes through the real editor (WriteMarketDefinitions) and approver (SealMarketDefinitions, no ReadTrades)
security functions; never invoked from database migrations."""
import json
from uuid import uuid4

MODEL = 'smile_quadratic_log_moneyness_v1'
SOLVERS = {
    'american': 'american_futures_option_crr_v1',
    'european': 'european_futures_option_black76_v1',
}


def publish_definition(query, manifest, product_code, code, name, *, amount='0.01', exercise_style='american', model=MODEL, transport_wing_rule=None):
    catalog, tenant, workspace = (manifest[k] for k in ('catalogId', 'tenantId', 'workspaceId'))
    issuer = manifest['identityIssuer']
    product = {
        'referenceCatalogId': manifest['referenceCatalogId'],
        'referenceRevisionId': manifest['referenceRevisionId'],
        'code': product_code,
    }
    solver = SOLVERS[exercise_style]

    def run_as(subject, sql):
        token = query(f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
                      f"'{issuer}','{subject}','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);")
        return query(f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{sql}COMMIT;")

    def jlit(value):
        return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"

    definition = {'code': code, 'name': name, 'product': product, 'model': model, 'solverPolicy': solver}
    if transport_wing_rule is not None:
        definition['transportWingRule'] = transport_wing_rule
    save_body = {
        'requestId': str(uuid4()),
        'definition': definition,
        'id': None, 'version': None, 'generation': None, 'expectedState': None,
    }
    saved = json.loads(run_as('editor', f"SELECT security.save_vol_surface_definition('{catalog}',{jlit(save_body)})::text;"))
    pub_body = {
        'requestId': str(uuid4()),
        'id': saved['id'],
        'version': saved['version'],
        'generation': saved['generation'],
        'shockDefault': {'basis': 'absolute', 'amount': amount},
    }
    published = json.loads(run_as('approver', f"SELECT security.publish_vol_surface_definition('{catalog}',{jlit(pub_body)})::text;"))
    return {
        'id': published['id'],
        'version': published['version'],
        'code': code,
        'name': name,
        'shockDefault': {
            'id': published['shockDefault']['id'],
            'revision': published['shockDefault']['revision'],
            'basis': published['shockDefault']['default']['basis'],
            'amount': published['shockDefault']['default']['amount'],
        },
    }


def bind_product(query, manifest, product_code, definition_id, definition_version, *, as_of=None, effective_at=None, expected_revision=0, reason='Explicit product binding'):
    """Records a certified per-product volatility surface binding as approver (SealMarketDefinitions, no ReadTrades)."""
    catalog, tenant, workspace = (manifest[k] for k in ('catalogId', 'tenantId', 'workspaceId'))
    issuer = manifest['identityIssuer']
    product = {
        'referenceCatalogId': manifest['referenceCatalogId'],
        'referenceRevisionId': manifest['referenceRevisionId'],
        'code': product_code,
    }
    at = as_of or manifest['frames'][0]['at']
    day = at[:10]

    def run_as(subject, sql):
        token = query(f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context("
                      f"'{issuer}','{subject}','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',60);")
        return query(f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{sql}COMMIT;")

    def jlit(value):
        return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"

    ctx = run_as('approver', f"SELECT security.resolve_operation_context('{catalog}','{day}',NULL);")
    cmd = {
        'requestId': str(uuid4()),
        'product': product,
        'expectedRevision': expected_revision,
        'definition': {'id': definition_id, 'version': definition_version},
        'effectiveAt': effective_at,
        'reason': reason,
    }
    return json.loads(run_as('approver', f"SELECT security.record_vol_surface_binding('{catalog}','{ctx}','{at}'::timestamptz,{jlit(cmd)})::text;"))

