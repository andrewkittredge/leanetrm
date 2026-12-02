"""Behavior checks for `run_preview.reserve_port`."""

import socket
import unittest

from tools import run_preview


class PreviewPortChecks(unittest.TestCase):
    """Checks how `reserve_port` holds chosen and requested ports."""

    def test_chosen_port_stays_taken_until_its_reservation_is_closed(self):
        """An automatically chosen port cannot be bound until its reservation closes."""
        port, reservation = run_preview.reserve_port(0)
        with reservation:
            self.assertGreater(port, 0)
            # A fixture's listener starting before the API cannot be given this port.
            with socket.socket() as listener:
                listener.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
                with self.assertRaises(OSError):
                    listener.bind(("127.0.0.1", port))
        with socket.socket() as api:
            api.bind(("127.0.0.1", port))

    def test_requested_port_is_kept_and_left_free(self):
        """A requested port is returned unchanged and stays bindable."""
        with socket.socket() as probe:
            probe.bind(("127.0.0.1", 0))
            requested = probe.getsockname()[1]
        port, reservation = run_preview.reserve_port(requested)
        with reservation:
            self.assertEqual(requested, port)
            # An explicit port belongs to the caller; the reservation does not hold it.
            with socket.socket() as api:
                api.bind(("127.0.0.1", requested))


if __name__ == "__main__":
    unittest.main()
