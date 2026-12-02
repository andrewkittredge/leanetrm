"""Trading fixtures select their original market inputs across additional closes and history."""

import unittest

from tools.check_recorded_cash import working_frame_at
from tools.seed_preview_positions import EXECUTIONS, execution_frames


class PreviewExecutionFramesTests(unittest.TestCase):
    """Checks selection of the example trades' execution frames."""

    def workspace(self):
        """Returns a workspace with one initial frame per example execution.

        Returns:
            The workspace's `frames` and their `initialFrameIds`.
        """
        frames = [
            {"id": str(i), "at": day + "T16:00:00Z"}
            for i, (day, *_) in enumerate(EXECUTIONS)
        ]
        return {"frames": frames, "initialFrameIds": [row["id"] for row in frames]}

    def test_selects_only_the_explicit_trade_example_dates(self):
        """Ignores an extra history frame when selecting execution frames."""
        workspace = self.workspace()
        extra = {"id": "history", "at": "2020-12-01T16:00:00Z"}
        workspace["frames"].append(extra)
        workspace["initialFrameIds"].append(extra["id"])
        self.assertEqual(
            [frame["at"][:10] for frame in execution_frames(workspace)],
            [row[0] for row in EXECUTIONS],
        )

    def test_missing_duplicate_and_wrong_time_remain_rejected(self):
        """Rejects missing, duplicated or wrongly timed execution frames."""
        for mode in ("missing", "duplicate", "wrong_time"):
            with self.subTest(mode=mode):
                workspace = self.workspace()
                if mode == "missing":
                    workspace["initialFrameIds"].pop()
                elif mode == "duplicate":
                    workspace["frames"].append(dict(workspace["frames"][0]))
                else:
                    workspace["frames"][0]["at"] = "2020-12-15T17:00:00Z"
                with self.assertRaises(ValueError):
                    execution_frames(workspace)


class RecordedCashFrameTests(unittest.TestCase):
    """Checks selection of the recorded-cash working frame."""

    def test_original_working_frame_is_selected_independently_of_order(self):
        """Selects the initial non-close frame at the instant in either order."""
        at = "2026-10-16T16:00:00Z"
        working = {"id": "working", "at": "2026-10-16T16:00:00+00:00"}
        recorded = {"id": "close", "at": at, "close": {"session": "synthetic_west"}}
        variant = {"id": "variant", "at": at}
        later = {"id": "later", "at": "2026-10-16T16:30:00Z"}
        frames = [recorded, variant, later, working]
        for order in (frames, frames[::-1]):
            with self.subTest(first=order[0]["id"]):
                workspace = {
                    "frames": order,
                    "initialFrameIds": ["working", "later", "close"],
                }
                self.assertEqual(working_frame_at(workspace, at), working)

    def test_missing_or_ambiguous_working_frame_is_refused(self):
        """Refuses when no frame or several frames match the instant."""
        at = "2026-10-13T16:00:00Z"
        for ids in ([], ["one", "two"]):
            with self.subTest(ids=ids), self.assertRaises(AssertionError):
                working_frame_at(
                    {
                        "frames": [{"id": i, "at": at} for i in ids],
                        "initialFrameIds": ids,
                    },
                    at,
                )


if __name__ == "__main__":
    unittest.main()
