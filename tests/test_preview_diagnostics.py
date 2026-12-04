"""Failure diagnostics reveal only known error identifiers from exact log lines."""
from pathlib import Path
import sys
import unittest
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tools'))
from preview_diagnostics import failure_identifiers,database_command_diagnostics


class PreviewDiagnosticsTests(unittest.TestCase):
    def test_sql_diagnostics_keep_only_function_state_and_aggregated_timing(self):
        source=[
            "preview_baseline_lifecycle_runtime 123 00000 LOG:  duration: 1234.500 ms  execute <unnamed>: SELECT automation.capture_lifecycle_source()::text",
            "preview_baseline_lifecycle_runtime 123 57014 STATEMENT:  SELECT automation.capture_lifecycle_source('private-parameter')",
            "preview_baseline_lifecycle_runtime 123 00000 LOG:  duration: 1500.000 ms  statement: SELECT automation.capture_lifecycle_source('another-private-value')",
        ]
        self.assertEqual(database_command_diagnostics(source),(
            ('automation.capture_lifecycle_source','00000',2,1500.0),
            ('automation.capture_lifecycle_source','57014',1,None)))

    def test_sql_parse_bind_and_execute_records_are_all_visible(self):
        source=[f'preview_baseline_lifecycle_runtime 123 00000 LOG:  duration: {duration} ms  {phase} <unnamed>: SELECT automation.capture_lifecycle_source()'
                for phase,duration in [('parse',2000),('bind',3000),('execute',1000)]]
        self.assertEqual(database_command_diagnostics(source),(('automation.capture_lifecycle_source','00000',3,3000.0),))

    def test_sql_timings_only_cover_the_qualified_workers(self):
        source=[f'{actor} 123 00000 LOG:  duration: {duration} ms  statement: SELECT automation.capture_lifecycle_source()'
                for actor,duration in [('preview_baseline_lifecycle_runtime',1500),('preview_authenticator',4500),('preview_owner',6000)]]
        self.assertEqual(database_command_diagnostics(source),(('automation.capture_lifecycle_source','00000',1,1500.0),))

    def test_sql_diagnostic_groups_are_bounded(self):
        source=[f'preview_exchange_scheduler 123 00000 LOG:  duration: 1500 ms  statement: SELECT automation.synthetic_command_{i:02}()'
                for i in range(20)]
        result=database_command_diagnostics(source)
        self.assertEqual(len(result),16)
        self.assertEqual(result[-1][0],'automation.synthetic_command_19')

    def test_sql_diagnostics_never_return_other_log_text(self):
        self.assertEqual(database_command_diagnostics([
            'connection=private-value','preview_runtime 123 57014 ERROR: private-message',
            'preview_runtime 123 57014 STATEMENT: SELECT private_schema.credential()',
            'preview_runtime 123 TOKEN STATEMENT: SELECT automation.capture_lifecycle_source()',
        ]),())

    def test_exact_known_messages_are_extracted_and_deduplicated(self):
        source=['fail: OpenEtrm.Api[0]\n','      Preview operation failed: InvalidOperationException\n',
                '      Database operation rejected: 42702\n','Preview operation failed: InvalidOperationException\n']
        self.assertEqual(failure_identifiers(source),('sqlstate=42702','error_type=InvalidOperationException'))

    def test_single_line_console_prefix_is_exactly_recognized(self):
        self.assertEqual(failure_identifiers([
            'fail: Program[0] Preview operation failed: InvalidOperationException',
            'warn: Program[0] Database operation rejected: 42702',
            'fail: Program[0] Preview failure code: OpenEtrm.Api.SwapStore.Method',
        ]),('error_type=InvalidOperationException','sqlstate=42702','code=OpenEtrm.Api.SwapStore.Method'))
        self.assertEqual(failure_identifiers([
            'secret fail: Program[0] Preview operation failed: InvalidOperationException',
            'fail: Program[0] credential Preview operation failed: InvalidOperationException',
        ]),())

    def test_other_log_material_cannot_escape(self):
        source=['connection=private-value','Stack trace secret/path',
                'Preview operation failed: CustomerSecretException',
                'Database operation rejected: TOKEN',
                'prefix Preview operation failed: InvalidOperationException',
                'Preview operation failed: InvalidOperationException private-value',
                'Database operation rejected: 42702 private-value',
                'Preview operation failed: InvalidOperationException\x1b[31m',
                'Database operation rejected: 42702\ncredential=private-value']
        self.assertEqual(failure_identifiers(source),())

    def test_only_project_code_identifiers_are_accepted(self):
        code='OpenEtrm.Api.SwapStore+<QuantityPeriodBounds>d__42.MoveNext'
        self.assertEqual(failure_identifiers(['Preview failure code: '+code]),('code='+code,))
        for invalid in ('System.IO.File.ReadAllText','OpenEtrm.Api.Method(argument)',
                        'OpenEtrm.Api.Method /private/file','OpenEtrm.Api.Method:password',
                        'OpenEtrm.Api.Method\\file','OpenEtrm.Api.Method\nsecret',
                        'OpenEtrm.Api.'+'A'*241):
            with self.subTest(value=invalid):
                self.assertEqual(failure_identifiers(['Preview failure code: '+invalid]),())

    def test_output_is_bounded_and_keeps_the_latest_failure(self):
        lines=['Database operation rejected: '+value for value in
               ('23505','23503','23514','42501','55000','P0001','42702','42703','42P01','42883',
                '22023','22P02','22003','22007','57014','55P03','40P01','40001')]
        result=failure_identifiers(lines)
        self.assertEqual(len(result),16)
        self.assertEqual(result[-1],'sqlstate=40001')


if __name__=='__main__':unittest.main()
