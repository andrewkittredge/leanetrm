"""Gateway rendering checks; live routing uses the explicit owned nginx command."""

import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

from tools.gateway_configuration import render_template


class PublicRouteRendering(unittest.TestCase):
    """Checks gateway template rendering and its configuration validation."""

    def setUp(self):
        """Sets valid synthetic gateway configuration values."""
        self.values = {
            "PUBLIC_HOST": "public.example.test",
            "CERTIFICATE_CHAIN": "/private/tls.crt",
            "CERTIFICATE_KEY": "/private/tls.key",
            "UPSTREAM_ADDRESS": "127.0.0.1",
            "UPSTREAM_PORT": 18080,
            "LANDING_ROOT": "/public/site",
            "LANDING_HEADERS": "/public/site/headers.inc",
        }

    def test_only_explicit_placeholders_are_rendered(self):
        """Substitutes `${NAME}` placeholders and leaves nginx variables intact."""
        template = "server_name ${PUBLIC_HOST}; root ${LANDING_ROOT}; include ${LANDING_HEADERS}; return 308 https://${PUBLIC_HOST}$request_uri;"
        self.assertEqual(
            render_template(template, self.values),
            "server_name public.example.test; root /public/site; include /public/site/headers.inc; return 308 https://public.example.test$request_uri;",
        )

    def test_missing_and_unknown_configuration_fail(self):
        """Rejects a missing configuration value or an unknown placeholder."""
        with self.assertRaises(ValueError):
            render_template(
                "${PUBLIC_HOST}",
                {
                    key: value
                    for key, value in self.values.items()
                    if key != "LANDING_ROOT"
                },
            )
        with self.assertRaises(ValueError):
            render_template("${UNKNOWN}", self.values)

    def test_configuration_cannot_inject_nginx_directives(self):
        """Rejects values carrying nginx syntax, whitespace or path traversal."""
        for name, value in [
            ("PUBLIC_HOST", "public.example.test; include /private/config;"),
            ("UPSTREAM_ADDRESS", "127.0.0.1\n}"),
            ("UPSTREAM_PORT", "18080;"),
            ("CERTIFICATE_CHAIN", "/private/file with spaces"),
            ("LANDING_ROOT", "/public/../private"),
            ("LANDING_HEADERS", "/public/$request_uri"),
        ]:
            with self.subTest(name=name), self.assertRaises(ValueError):
                render_template("${PUBLIC_HOST}", {**self.values, name: value})

    def test_upstream_port_is_explicit_and_bounded(self):
        """Accepts upstream ports 1 to 65535 and rejects anything else."""
        for value in [0, 65536, -1, "not-a-port"]:
            with self.subTest(value=value), self.assertRaises(ValueError):
                render_template(
                    "${UPSTREAM_PORT}", {**self.values, "UPSTREAM_PORT": value}
                )
        for value in [1, 65535]:
            self.assertEqual(
                render_template(
                    "${UPSTREAM_PORT}", {**self.values, "UPSTREAM_PORT": value}
                ),
                str(value),
            )

    def test_gateway_uses_the_selected_process_budgets(self):
        """Derives body limits and read timeouts from the process budgets."""
        from tools.gateway_configuration import render_gateway

        limits = {
            "requestBytes": 4096,
            "intervalRevisionBytes": 65536,
            "extendedRequestSeconds": 11,
            "responseGraceSeconds": 3,
        }
        template = (
            Path(__file__).resolve().parents[1] / "deploy/nginx.conf.template"
        ).read_text()
        rendered = render_gateway(template, self.values, limits)
        self.assertIn("client_max_body_size 4096;", rendered)
        self.assertIn("client_max_body_size 65536;", rendered)
        self.assertIn("proxy_read_timeout 20s;", rendered)
        self.assertIn("proxy_read_timeout 63s;", rendered)
        self.assertIn("exceeds its 4 KiB limit", rendered)
        self.assertIn("exceeds its 64 KiB limit", rendered)
        longest = render_gateway(
            template,
            self.values,
            {**limits, "extendedRequestSeconds": 35, "responseGraceSeconds": 5},
        )
        self.assertIn("proxy_read_timeout 40s;", longest)
        self.assertIn("proxy_read_timeout 65s;", longest)
        with self.assertRaises(ValueError):
            render_gateway(
                template, self.values, {**limits, "extendedRequestSeconds": 36}
            )
        for key in limits:
            with self.subTest(missing=key), self.assertRaises(ValueError):
                render_gateway(
                    template, self.values, {k: v for k, v in limits.items() if k != key}
                )

    def test_optimized_python_refuses_verification_before_starting_nginx(self):
        """Refuses verification under `python -O` without executing nginx."""
        with tempfile.TemporaryDirectory() as temporary:
            sentinel = Path(temporary) / "synthetic-nginx"
            sentinel.write_text('#!/bin/sh\n: > "$0.started"\nexit 0\n')
            sentinel.chmod(0o700)
            result = subprocess.run(
                [
                    sys.executable,
                    "-O",
                    "-m",
                    "tools.check_public_routes",
                    "--nginx",
                    str(sentinel),
                ],
                cwd=Path(__file__).resolve().parents[1],
                capture_output=True,
                text=True,
                timeout=20,
                check=False,
            )
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("Assertion-enabled Python is required", result.stderr)
            self.assertFalse(
                Path(str(sentinel) + ".started").exists(),
                "Optimized verification must never execute nginx.",
            )


if __name__ == "__main__":
    unittest.main()
