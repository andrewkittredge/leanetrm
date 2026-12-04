"""Seed safety and receipt reconciliation without a database or network."""
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]/'tools'))
from seed_lifecycle_demo import DemoCommands


class Client:
    def __init__(self, *_):
        self.calls = []
        self.accepted = {'tradeId':'synthetic-trade'}

    def bootstrap(self):
        self.calls.append(('bootstrap', None))

    def call(self, path, body=None):
        self.calls.append((path, body))
        if path == 'health':
            return {'mode':'local-synthetic-preview', 'runId':'synthetic-run'}
        if path.endswith('/status'):
            return self.accepted
        if path == 'profile':
            return {}
        return {'tradeId':'synthetic-trade'}


class SeedReceipts(unittest.TestCase):
    def test_health_is_checked_before_starting_a_session(self):
        client = Client()
        with tempfile.TemporaryDirectory() as root, patch('seed_lifecycle_demo.PreviewClient', return_value=client):
            with self.assertRaisesRegex(ValueError, 'does not match'):
                DemoCommands('http://127.0.0.1:1', 'baseline', Path(root), 'another-run')
        self.assertEqual(client.calls, [('health', None)])

    def test_accepted_booking_replays_by_status_after_a_new_session(self):
        with tempfile.TemporaryDirectory() as root, patch('seed_lifecycle_demo.PreviewClient', Client):
            a = DemoCommands('http://127.0.0.1:1', 'exchange', Path(root), 'synthetic-run')
            body = {'operationId':'synthetic-operation', 'snapshotId':'original-session-frame'}
            first = a.write('option', 'options/book', body)
            b = DemoCommands('http://127.0.0.1:1', 'exchange', Path(root), 'synthetic-run')
            self.assertEqual(b.write('option', 'options/book', {**body, 'snapshotId':'new-session-frame'}), first)
            self.assertEqual([p for p, _ in b.client.calls if p.startswith('options/')], ['options/status'])

    def test_missing_status_cannot_replace_an_unresolved_requests_source(self):
        with tempfile.TemporaryDirectory() as root, patch('seed_lifecycle_demo.PreviewClient', Client):
            a = DemoCommands('http://127.0.0.1:1', 'baseline', Path(root), 'synthetic-run')
            body = {'operationId':'synthetic-operation', 'snapshotId':'original-session-frame'}
            a.write('gas', 'gas/composition/book', body)
            b = DemoCommands('http://127.0.0.1:1', 'baseline', Path(root), 'synthetic-run')
            b.client.accepted = {'found':False}
            changed = {**body, 'snapshotId':'new-session-frame'}
            with self.assertRaisesRegex(RuntimeError, 'unresolved'):
                b.write('gas', 'gas/composition/book', changed)
            self.assertEqual(b.client.calls[-1], ('gas/composition/status', {'operationId':'synthetic-operation'}))
            self.assertEqual(b.saved['gas']['body'], body)

    def test_configuration_retries_preserve_the_original_timed_body(self):
        with tempfile.TemporaryDirectory() as root, patch('seed_lifecycle_demo.PreviewClient', Client):
            a = DemoCommands('http://127.0.0.1:1', 'baseline', Path(root), 'synthetic-run')
            body = {'schedule':{'requestId':'synthetic-operation', 'dueAt':'2026-12-03T00:00:00Z'}}
            a.write('sweep', 'lifecycle/sweeps/enroll', body)
            b = DemoCommands('http://127.0.0.1:1', 'baseline', Path(root), 'synthetic-run')
            b.write('sweep', 'lifecycle/sweeps/enroll', {'schedule':{'dueAt':'2026-12-04T00:00:00Z'}})
            self.assertEqual(b.client.calls[-1], ('lifecycle/sweeps/enroll', body))

    def test_another_actor_cannot_reuse_a_saved_seed_command_name(self):
        with tempfile.TemporaryDirectory() as root, patch('seed_lifecycle_demo.PreviewClient', Client):
            a = DemoCommands('http://127.0.0.1:1', 'exchange', Path(root), 'synthetic-run')
            body = {'operationId':'synthetic-operation', 'snapshotId':'original-session-frame'}
            a.write('option', 'options/book', body)
            b = DemoCommands('http://127.0.0.1:1', 'exchange', Path(root), 'synthetic-run')
            with self.assertRaisesRegex(ValueError, 'plan changed'):
                b.write('option', 'options/book', body, actor='another-actor')
            self.assertFalse(any(path.startswith('options/') for path, _ in b.client.calls))


if __name__ == '__main__':
    unittest.main()
