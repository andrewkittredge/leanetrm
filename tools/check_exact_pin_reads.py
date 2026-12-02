"""Native managed point reads in an owned synthetic database; broad-read fault always restored."""

import json
import subprocess
from pathlib import Path
from typing import Any
from uuid import UUID


def run_checks(
    query,
    manifest: dict[str, Any],
    dotnet,
    environment: dict[str, str],
    owned_root: Path,
    psql: list[Path | str],
    psql_environment: dict[str, str],
):
    """Checks exact-pin observation reads never fall back to a broad scan.

    Args:
        query: Runs SQL on the owned preview database; its `read_sources` holds the
            captured read sources.
        manifest: Preview manifest with the synthetic catalog, revision, tenant and
            workspace ids.
        dotnet: dotnet executable that runs the managed read checks.
        environment: Environment for the managed checks and side sessions.
        owned_root: Directory of the owned preview.
        psql: psql command for side sessions.
        psql_environment: Environment for the fact authority side sessions.
    """
    root = Path(owned_root).resolve()
    assert (root / ".openetrm-preview").is_file()
    catalog, revision, tenant, workspace = (
        str(UUID(manifest[k]))
        for k in ("catalogId", "revisionId", "tenantId", "workspaceId")
    )
    pins = json.loads(
        query(
            f"SELECT json_agg(observation_id ORDER BY observation_id) FROM market_data.market_close_pins WHERE(catalog_id,close_id)=('{catalog}',(SELECT id FROM market_data.market_closes WHERE catalog_id='{catalog}' AND session_code='test_utc_close' AND business_date='2020-12-18' ORDER BY publication_order DESC LIMIT 1));"
        )
    )
    candidates = [
        s
        for s in query.read_sources.values()
        if s["catalog_id"] == catalog and s["effective_on"] == "2020-12-18"
    ]
    assert candidates, (
        "The close fixture must provide an explicitly captured input value"
    )
    context = min(candidates, key=lambda s: (s["known_at"], s["id"]))["id"]
    assert context and len(pins) > 1
    selected = "ARRAY[" + ",".join("'" + str(UUID(p)) + "'::uuid" for p in pins) + "]"
    original = query(
        "SELECT pg_get_functiondef('security.visible_observations()'::regprocedure);"
    )
    legacy = (
        Path(__file__).resolve().parents[1] / "db/migrations/0202_regional_closes.sql"
    ).read_text()
    legacy = (
        "CREATE OR REPLACE FUNCTION security.visible_observations()"
        + legacy.split("CREATE OR REPLACE FUNCTION security.visible_observations()", 1)[
            1
        ].split("END$$;", 1)[0]
        + "END$$;"
    )
    legacy = legacy.replace(
        "market_data.temporal_contexts", "security.operation_knowledge"
    ).replace("market_data.market_contexts", "security.operation_markets")
    samples = []
    try:
        query(legacy)
        for retained, session in (
            (None, "test_utc_close"),
            (context, "test_utc_close"),
            (context, "test_late_close"),
        ):
            token = query(
                f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context('https://preview.invalid','viewer','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',120);"
            )
            bind = (
                ""
                if retained is None
                else f"SELECT security.use_market_context('{catalog}','{retained}');"
            )
            expected = query(
                f"SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{bind}SELECT security.use_close_session('{catalog}','{session}');SELECT coalesce(json_agg(to_jsonb(t)||jsonb_build_object('value',t.value::text) ORDER BY t.observed_at,t.received_at,t.id),'[]')::text FROM market_data.observations t WHERE catalog_id='{catalog}' AND definition_revision_id='{revision}' AND id=ANY({selected});ROLLBACK;"
            )
            facts = query(f"""SET SESSION AUTHORIZATION preview_runtime;BEGIN;SELECT security.use_context('{token}');{bind}SELECT security.use_close_session('{catalog}','{session}');
              WITH anchors AS MATERIALIZED(SELECT DISTINCT series_id,source_code,source_event_id,observed_at,role
                FROM market_data.observations WHERE catalog_id='{catalog}' AND definition_revision_id='{revision}' AND id=ANY({selected}))
              SELECT coalesce(json_agg(to_jsonb(o)||jsonb_build_object('value',o.value::text) ORDER BY o.observed_at,o.received_at,o.id),'[]')::text
              FROM market_data.observations o JOIN anchors a USING(series_id,source_code,source_event_id,observed_at,role)
              WHERE o.catalog_id='{catalog}' AND o.definition_revision_id='{revision}';ROLLBACK;""")
            samples.append(
                {
                    "contextId": retained,
                    "session": session,
                    "pins": pins,
                    "expectedJson": expected,
                    "expectedFactsJson": facts,
                }
            )
    finally:
        query(original)
    fixture = root / "exact-pin-reads.json"
    fixture.write_text(json.dumps(samples))

    def managed(mode: str = "--exact-pin-reads"):
        try:
            query(
                "CREATE OR REPLACE FUNCTION security.visible_observations() RETURNS TABLE(catalog uuid,revision uuid,observation uuid) LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog AS $$BEGIN RAISE EXCEPTION 'synthetic_broad_observation_scan';END$$;"
            )
            result = subprocess.run(
                [
                    str(dotnet),
                    "run",
                    "--no-restore",
                    "--project",
                    "tests/OpenEtrm.Api.Checks",
                    "--",
                    mode,
                    str(fixture),
                ],
                cwd=Path(__file__).resolve().parents[1],
                env=environment,
                capture_output=True,
                text=True,
                timeout=120,
                check=False,
            )
            assert result.returncode == 0, result.stdout + result.stderr
        finally:
            query(original)
        print(result.stdout.strip(), flush=True)

    managed()
    managed("--observation-fact-reads")
    stats = "SELECT 'CLOSE_CALLS|'||coalesce(sum(calls),0) FROM pg_stat_xact_user_functions WHERE schemaname='security' AND funcname='market_close_visible';"
    for mode in ("force_custom_plan", "force_generic_plan"):
        token = query(
            f"SET SESSION AUTHORIZATION preview_authenticator;SELECT security.issue_context('https://preview.invalid','viewer','human_interactive','{tenant}','{workspace}',NULL,'preview_runtime',120);"
        )
        output = query(f"""SET track_functions='all';BEGIN;SET LOCAL plan_cache_mode={mode};SET LOCAL SESSION AUTHORIZATION preview_runtime;
          SELECT security.use_context('{token}');SELECT security.use_market_context('{catalog}','{context}');SELECT security.use_close_session('{catalog}','test_utc_close');
          {stats}SELECT 'PIN_ROWS|'||count(*) FROM market_data.observations WHERE catalog_id='{catalog}' AND definition_revision_id='{revision}' AND id=ANY({selected});
          {stats}ROLLBACK;""").splitlines()
        calls = [
            int(line.split("|")[1])
            for line in output
            if line.startswith("CLOSE_CALLS|")
        ]
        rows = int(
            next(line.split("|")[1] for line in output if line.startswith("PIN_ROWS|"))
        )
        assert rows > 1 and calls[1] - calls[0] == 0, {
            "mode": mode,
            "rows": rows,
            "closeVisibilityCalls": calls[1] - calls[0],
        }
        print(
            f"PASS observation read: {mode}, {rows} exact pins obey the certified prefix without close-based releases",
            flush=True,
        )
    from tools.check_exact_pin_authority import run_checks as authority

    authority(query, manifest, context, pins, legacy, original)
    managed()
    managed("--observation-fact-reads")
    print(
        "PASS later unrelated history does not add a broad scan to native exact-pin retrieval",
        flush=True,
    )
    from tools.check_observation_fact_authority import run_checks as fact_authority
    from tools.check_observation_fact_authority import run_frame_checks

    run_frame_checks(
        query, manifest, context, pins, psql, environment, owned_root, dotnet
    )
    fact_authority(query, manifest, context, pins, psql, psql_environment, owned_root)
