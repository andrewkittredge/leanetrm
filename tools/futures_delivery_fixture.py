"""Explicit saved physical continuation terms for isolated synthetic consumers."""

import json
from collections.abc import Callable
from typing import Any
from uuid import uuid4


def configure(
    query: Callable[[Any], Any],
    manifest: dict[str, Any],
    call: Callable[..., Any],
    capture: Callable[[], Any],
    *,
    curve: str,
    contract,
    book,
    entity: int | str,
    entity_revision: int | str,
    mark_contract,
    account_code: str,
    account_effective_at: str,
    as_of: str,
    delivery_from: str,
    delivery_to: str,
    cash_due: str,
    carrying: str,
    policy_from: str,
    policy_until: str,
    mark_definition_revision_id=None,
    mark_curve: str | None = None,
):
    """Saves an owned account, delivery policy and futures delivery profile.

    Args:
        query: Runs SQL on the owned database as owner and returns its text.
        manifest: Preview fixture manifest naming the catalog and revisions.
        call: Runs SQL as the trader and returns its text result.
        capture: Captures a fresh market context and returns its id.
        curve: Code of the delivered contract's curve.
        contract: Id of the delivered futures contract.
        book: Book id of the owned inventory account.
        entity: Legal entity id of the account.
        entity_revision: Revision of that legal entity.
        mark_contract: Contract id that marks the account's inventory.
        account_code: Code of the owned inventory account.
        account_effective_at: Time the account takes effect.
        as_of: Business time of the account and profile writes.
        delivery_from: Start of the delivery window.
        delivery_to: End of the delivery window.
        cash_due: Time the delivery cash is due.
        carrying: Principal carrying policy of the delivery profile.
        policy_from: Start of the manual delivery action policy.
        policy_until: End of the manual delivery action policy.
        mark_definition_revision_id: Definition revision of the mark; the manifest's when None.
        mark_curve: Curve of the mark; `curve` when None.

    Returns:
        The account id and terms, action policy, delivery profile and its save request.
    """
    catalog = manifest["catalogId"]

    def lit(value: dict[str, Any]):
        return "'" + json.dumps(value).replace("'", "''") + "'::jsonb"

    source = json.loads(
        query(
            "SELECT jsonb_build_object('quantity',q.quantity_code,'currency',q.currency_code,'location',m.location_code) "
            "FROM market_data.contracts c JOIN market_data.curve_members cm ON(cm.catalog_id,cm.revision_id,cm.contract_id)=(c.catalog_id,c.revision_id,c.id) "
            "JOIN market_data.curves m ON(m.catalog_id,m.revision_id,m.code)=(cm.catalog_id,cm.revision_id,cm.curve_code) "
            "JOIN ref_data.quote_specifications q ON(q.catalog_id,q.revision_id,q.code)=(m.reference_catalog_id,m.reference_revision_id,m.quote_code) "
            f"WHERE(c.catalog_id,c.revision_id,c.id,m.code)=('{catalog}','{manifest['revisionId']}','{contract}','{curve}');"
        )
    )
    account = str(uuid4())
    terms = {
        "code": account_code,
        "kind": "owned_inventory",
        "bookId": book,
        "legalEntityId": entity,
        "legalEntityRevision": entity_revision,
        "counterpartyId": None,
        "counterpartyRevision": None,
        "referenceCatalogId": manifest["referenceCatalogId"],
        "referenceRevisionId": manifest["referenceRevisionId"],
        "definitionRevisionId": mark_definition_revision_id or manifest["revisionId"],
        "markCurve": mark_curve or curve,
        "markContractId": mark_contract,
        "quantity": source["quantity"],
        "currency": source["currency"],
        "location": source["location"],
        "titlePolicy": "explicit_accepted_title_v1",
        "lossPolicy": "separate_evidenced_loss_v1",
        "effectiveAt": account_effective_at,
    }
    call(
        f"SELECT security.record_gas_owned('{catalog}','{uuid4()}','account','{account}',{lit(terms)},'{as_of}','{capture()}',NULL,NULL,false);"
    )
    policy = {
        "operationId": str(uuid4()),
        "policyId": str(uuid4()),
        "expectedRevision": 0,
        "action": "gas.futures.delivery",
        "mode": "manual",
        "fromAt": policy_from,
        "untilAt": policy_until,
        "implementation": "explicit_lifecycle_action_policy_v1",
    }
    call(f"SELECT lifecycle.save_policy('{catalog}',{lit(policy)});")
    profile = {
        "id": str(uuid4()),
        "name": "Synthetic gas delivery",
        "implementation": "gas_future_physical_delivery_v1",
        "definitionRevisionId": manifest["revisionId"],
        "contractId": contract,
        "accountId": account,
        "fromAt": delivery_from,
        "toAt": delivery_to,
        "cashDueAt": cash_due,
        "carrying": carrying,
        "principalIncrement": "0.01",
        "principalTie": "to_even",
        "principalScope": "delivery_cumulative_principal_total_v1",
        "correctionDuePolicy": "contractual_principal_due_v1",
        "actionPolicyId": policy["policyId"],
        "actionPolicyRevision": 1,
    }
    request = {
        "operationId": str(uuid4()),
        "expectedRevision": 0,
        "contextId": capture(),
        "asOf": as_of,
        "profile": profile,
    }
    saved = json.loads(
        call(
            f"SELECT settlement_data.save_futures_delivery_profile('{catalog}',{lit(request)})::text;"
        )
    )
    assert saved["revision"] == 1
    return {
        "accountId": account,
        "accountTerms": terms,
        "actionPolicy": policy,
        "profile": profile,
        "request": request,
    }
