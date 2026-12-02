"""Explicit calendar terms for synthetic contracts, never application defaults."""

from copy import deepcopy
from typing import Any


def all_dates_policy(*, observation):
    """Select the named synthetic all-dates contract for a dated payment Side."""
    from tools.preview_fixture import RCAT, RREV

    reference = {
        "revision": {"catalogId": RCAT, "revisionId": RREV},
        "code": "test_utc_every_day",
    }
    return side_calendar_policy(
        reference, delivery=True, observation=observation, payment=True
    )


def side_calendar_policy(
    reference: dict[str, Any], *, delivery: bool, observation: bool, payment: bool
):
    """Build policy terms using `reference` for each applicable calendar purpose."""
    return dict(
        implementation="side_calendar_policy_v1",
        **{
            purpose: {
                "applicable": applies,
                "calendar": deepcopy(reference) if applies else None,
            }
            for purpose, applies in [
                ("delivery", delivery),
                ("observation", observation),
                ("payment", payment),
            ]
        },
    )
