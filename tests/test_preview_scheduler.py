"""EOD qualification waits for bounded dispatch recovery without accepting incomplete work."""
from copy import deepcopy
from pathlib import Path
import sys
import unittest
from unittest.mock import Mock, patch

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tools'))
from check_preview_scheduler import wait_for_close


def report(reason=None,*,state='ready',scanned=True,task='completed'):
    return dict(rows=[dict(session='demo_eod',issues=int(reason is not None),
        exceptions=[dict(state=state,reason=reason)] if reason else [],
        enrollments=[dict(scanned=scanned)],tasks=[dict(state=task)])])


class EndOfDayPolling(unittest.TestCase):
    def client(self,*reports):
        client=Mock()
        client.call.side_effect=deepcopy(reports)
        return client

    def query(self,sql):
        return 'futures.margin=review' if 'r.mode' in sql else ''

    def wait(self,client,query=None):
        return wait_for_close(client,query or self.query,'synthetic-catalog','2021-02-01',{'futures.margin'})

    def test_quota_recovers_before_the_scope_is_accepted(self):
        for reason in ('owner_quota','dispatch_limit'):
            with self.subTest(reason=reason),patch('check_preview_scheduler.time.sleep') as sleep:
                client=self.client(report(reason),report(scanned=False,task='active'),report())
                self.assertEqual(self.wait(client),{'futures.margin':'review'})
                self.assertEqual(client.call.call_count,3)
                self.assertEqual(sleep.call_count,2)

    def test_configuration_or_refused_dispatch_still_fails_immediately(self):
        for reason,state in [('lifecycle_profile_revision','ready'),('owner_quota','configuration_required')]:
            with self.subTest(reason=reason,state=state),patch('check_preview_scheduler.time.sleep') as sleep:
                with self.assertRaises(AssertionError):self.wait(self.client(report(reason,state=state)))
                sleep.assert_not_called()

    def test_terminal_job_failure_is_never_treated_as_backpressure(self):
        def failed(sql):
            return 'Synthetic child:job_expired' if "j.state IN('blocked'" in sql else self.query(sql)
        with patch('check_preview_scheduler.time.sleep') as sleep:
            with self.assertRaisesRegex(AssertionError,'job_expired'):self.wait(self.client(report('owner_quota')),failed)
            sleep.assert_not_called()

    def test_quota_that_does_not_clear_hits_the_original_deadline(self):
        with patch('check_preview_scheduler.time.monotonic',side_effect=[0,901]),patch('check_preview_scheduler.time.sleep') as sleep:
            with self.assertRaisesRegex(AssertionError,'required outcomes'):
                self.wait(self.client(report('owner_quota')))
            sleep.assert_not_called()


if __name__=='__main__':unittest.main()
