"""Explicit synthetic PPA contract terms shared by demo booking and acceptance."""

from typing import Any

from tools.synthetic_side_calendars import side_calendar_policy


def profile_terms(manifest: dict[str, Any], strike: str = "40"):
    """Returns synthetic PPA terms with energy delivery and strike payment Sides.

    Args:
        manifest: Preview manifest naming the definition revision and the
            reference catalog and revision.
        strike: Strike price of the payment Side.

    Returns:
        The PPA booking terms.
    """
    payment = {
        "frequency": "monthly",
        "rule": "day_of_following_month",
        "days": None,
        "dayOfMonth": 10,
        "dayBasis": None,
        "shortMonth": "reject",
        "adjustment": "unadjusted",
        "calendar": None,
        "implementation": "monthly_payment_date_rules_v1",
    }
    quantity = {
        "kind": "profile",
        "sources": [],
        "stage": None,
        "capacity": "test_capacity_quantity",
        "energy": "test_power_quantity",
        "hours": {
            "membership": "all",
            "touProduct": None,
            "touVersion": None,
            "calendar": None,
        },
        "slots": [],
        "assets": [],
    }
    slot = {
        "kind": "slots",
        "sources": [],
        "stage": None,
        "capacity": None,
        "energy": None,
        "hours": None,
        "slots": [{"role": "energy_delivery", "ordinal": 0}],
        "assets": [],
    }
    physical = {
        "kind": "energy",
        "quantity": quantity,
        "paymentRule": payment,
        "location": "test_hub_a",
        "fixedPrice": None,
        "indexPrice": None,
        "attribute": None,
    }
    cash = {
        "kind": "fixed",
        "quantity": slot,
        "paymentRule": payment,
        "location": None,
        "fixedPrice": {
            "kind": "flat",
            "quantity": "test_power_quantity",
            "multiplier": "1",
            "price": strike,
            "rate": None,
            "baseDate": None,
            "basis": None,
            "steps": [],
        },
        "indexPrice": None,
        "attribute": None,
    }
    reference = {
        "revision": {
            "catalogId": manifest["referenceCatalogId"],
            "revisionId": manifest["referenceRevisionId"],
        },
        "code": "test_utc_every_day",
    }
    physical["calendarPolicy"] = side_calendar_policy(
        reference, delivery=True, observation=False, payment=True
    )
    cash["calendarPolicy"] = side_calendar_policy(
        reference, delivery=False, observation=False, payment=True
    )
    return {
        "definitionRevisionId": manifest["revisionId"],
        "referenceCatalogId": manifest["referenceCatalogId"],
        "referenceRevisionId": manifest["referenceRevisionId"],
        "delivery": {
            "clock": "synthetic_eastern",
            "intervalMinutes": 60,
            "from": "2031-11-01",
            "to": "2031-12-01",
        },
        "currency": "usd",
        "unitQuantity": "test_capacity_quantity",
        "discounting": False,
        "implementation": "ppa_instrument_v2",
        "normalizationAssets": [],
        "memberships": [
            {
                "role": "energy_delivery",
                "ordinal": 0,
                "coefficient": "1",
                "side": physical,
            },
            {"role": "strike_payment", "ordinal": 0, "coefficient": "-1", "side": cash},
        ],
    }
