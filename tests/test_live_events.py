"""The live-check SSE reader distinguishes heartbeat comments from updates."""

import io
import queue
import unittest

from tools.check_live_calculation import Events


class LiveEventTests(unittest.TestCase):
    """Server-sent event parsing in the live calculation check."""

    def read(self, payload: bytes):
        """Parses `payload` with an `Events` reader and returns the reader.

        Args:
            payload: Raw server-sent event stream bytes.

        Returns:
            The reader with parsed events queued.
        """
        stream = Events.__new__(Events)
        stream.response = io.BytesIO(payload)
        stream.events = queue.Queue()
        stream.read()
        return stream

    def test_heartbeat_before_update_does_not_replace_update(self):
        """Skips a leading heartbeat and yields only the following update."""
        stream = self.read(b': ping\n\nevent: context\ndata: {"generation":2}\n\n')
        self.assertEqual(
            stream.next(0.01), {"event": "context", "data": {"generation": 2}}
        )
        with self.assertRaises(queue.Empty):
            stream.next(0.01)

    def test_comment_inside_event_preserves_payload(self):
        """A comment inside an event keeps the event's payload."""
        stream = self.read(b'event: context\n: ping\ndata: {"generation":3}\n\n')
        self.assertEqual(
            stream.next(0.01), {"event": "context", "data": {"generation": 3}}
        )

    def test_heartbeat_only_stream_has_no_business_events(self):
        """A stream of heartbeats alone yields no events."""
        stream = self.read(b": ping\n\n: ping\r\n\r\n")
        with self.assertRaises(queue.Empty):
            stream.next(0.01)


if __name__ == "__main__":
    unittest.main()
