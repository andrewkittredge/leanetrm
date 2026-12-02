"""Tests for the risk worker pool service specification."""

import unittest

from tools.risk_worker_pool import specification


def profile():
    """Returns a valid synthetic risk worker pool profile.

    Returns:
        A fresh profile dictionary that tests may modify.
    """
    return {
        "protocol": "bounded_native_risk_pool_v1",
        "id": "54000000-0000-0000-0000-000000000001",
        "image": "registry.invalid/synthetic@sha256:" + "a" * 64,
        "architecture": "amd64",
        "replicas": 2,
        "databaseNetworkId": "synthetic_database",
        "configSecretId": "synthetic_config",
        "connectionSecretId": "synthetic_connection",
        "databaseRootSecretId": "synthetic_root",
        "configSecretName": "config-v3",
        "connectionSecretName": "db-v2",
        "databaseRootSecretName": "root-v1",
    }


class RiskWorkerPoolChecks(unittest.TestCase):
    """Tests for `specification` built from a risk worker pool profile."""

    def test_two_workers_receive_hard_limits_and_no_controller_authority(self):
        """Builds two locked-down replicas with resource limits and no ports."""
        spec = specification(profile())
        task = spec["TaskTemplate"]
        container = task["ContainerSpec"]
        self.assertEqual(spec["Mode"], {"Replicated": {"Replicas": 2}})
        self.assertEqual(
            task["Resources"]["Limits"],
            {"NanoCPUs": 1000000000, "MemoryBytes": 2147483648, "Pids": 128},
        )
        self.assertEqual(task["Placement"]["MaxReplicas"], 1)
        self.assertEqual(task["Networks"], [{"Target": "synthetic_database"}])
        self.assertEqual(container["Command"], ["dotnet"])
        self.assertEqual(
            container["Args"],
            ["/opt/openetrm/api/OpenEtrm.Api.dll", "--risk-worker", "serve"],
        )
        self.assertTrue(container["ReadOnly"])
        self.assertEqual(container["Privileges"], {"NoNewPrivileges": True})
        self.assertEqual(container["User"], "1654:1654")
        self.assertEqual(container["CapabilityDrop"], ["ALL"])
        self.assertEqual(
            {s["SecretID"] for s in container["Secrets"]},
            {"synthetic_config", "synthetic_connection", "synthetic_root"},
        )
        self.assertEqual(spec["UpdateConfig"]["Order"], "stop-first")
        self.assertFalse(spec["EndpointSpec"].get("Ports"))

    def test_engine_secret_references_bind_id_name_and_private_target(self):
        """Binds each secret's id and name to an owner-only target file."""
        secrets = specification(profile())["TaskTemplate"]["ContainerSpec"]["Secrets"]
        self.assertEqual(
            [(s["SecretID"], s["SecretName"], s["File"]) for s in secrets],
            [
                (
                    secret_id,
                    source,
                    {"Name": target, "UID": "1654", "GID": "1654", "Mode": 0o400},
                )
                for secret_id, source, target in [
                    ("synthetic_config", "config-v3", "risk-worker.json"),
                    ("synthetic_connection", "db-v2", "risk-worker.connection"),
                    ("synthetic_root", "root-v1", "database-root.pem"),
                ]
            ],
        )

    def test_swarm_secret_names_match_registered_name_bounds(self):
        """Rejects missing, malformed, overlong or reused secret names."""
        for accepted in ("a", "a-._" + "7" * 60):
            specification({**profile(), "configSecretName": accepted})
        for refused in ("a" * 65, "a-", "a_", "a.", "a/b", "", "db-v2"):
            with self.subTest(refused=refused), self.assertRaises(ValueError):
                specification({**profile(), "configSecretName": refused})
        incomplete = profile()
        del incomplete["configSecretName"]
        with self.assertRaises(ValueError):
            specification(incomplete)

    def test_each_replica_receives_its_swarm_identity(self):
        """Passes task id, node id and slot templates in the environment."""
        env = specification(profile())["TaskTemplate"]["ContainerSpec"]["Env"]
        self.assertIn("OPENETRM_TASK_ID={{.Task.ID}}", env)
        self.assertIn("OPENETRM_NODE_ID={{.Node.ID}}", env)
        self.assertIn("OPENETRM_TASK_SLOT={{.Task.Slot}}", env)

    def test_unknown_or_unbounded_profiles_are_refused(self):
        """Rejects unpinned images, bad replica counts and unknown fields."""
        for change in (
            {"image": "registry.invalid/synthetic:latest"},
            {"replicas": 3},
            {"replicas": 0},
            {"replicas": True},
            {"architecture": "unknown"},
            {"protocol": None},
            {"command": "arbitrary"},
            {"id": "not-a-uuid"},
            {"databaseNetworkId": "/host/path"},
            {"connectionSecretId": ""},
        ):
            with self.subTest(change=change), self.assertRaises(ValueError):
                specification({**profile(), **change})


if __name__ == "__main__":
    unittest.main()
