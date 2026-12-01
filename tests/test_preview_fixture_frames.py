"""Each synthetic frame owns its pins, so a fixture that adds an observation to every frame adds it to each frame once."""

import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from preview_fixture import fixture
from rec_fixture import extend as extend_rec


class FrameTests(unittest.TestCase):
    def test_every_frame_pins_the_certificate_series_once_with_fixing_frames(self):
        reference, market, security, manifest = fixture(ROOT, fixing_frames=True)
        _, _, _, manifest = extend_rec(reference, market, security, manifest)
        # The certificate fixture's observation ids share its series prefix; a close may pin one observation per series.
        for frame in manifest["frames"]:
            with self.subTest(at=frame["at"]):
                self.assertEqual(
                    sum(pin.startswith("fa000000-") for pin in frame["observationIds"]),
                    1,
                )
                self.assertEqual(
                    list(frame["curveContracts"]).count("synthetic_rec_mark"), 1
                )


if __name__ == "__main__":
    unittest.main()
