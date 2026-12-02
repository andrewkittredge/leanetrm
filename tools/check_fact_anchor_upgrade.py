"""The bounded fact-anchor upgrade refuses changed definer boundaries."""

import json
from collections.abc import Callable
from pathlib import Path
from typing import Any

from tools.assistant_context import check_guard, migration_body


def run_checks(
    query: Callable[..., Any],
    migration: Path,
    *,
    number: str = "0223",
    guard: str = "fact_anchor_upgrade",
    signatures: list[str] | tuple | None = None,
    preserve_identity: bool = False,
    private_copies: dict[str, str] | None = None,
):
    """Checks migration `number` refuses drifted helpers and can keep their identity.

    Args:
        query: Runs SQL on the owned preview database and returns its text result.
        migration: Migration file whose guard and body are checked.
        number: Migration number the guard reports.
        guard: Name of the migration's upgrade guard.
        signatures: Guarded helper signatures; the two fact-anchor helpers when
            omitted.
        preserve_identity: Whether to also check that applying the migration
            keeps each public helper's identity, grants and parsed dependencies.
        private_copies: Private copy signature per public helper whose
            implementation and authority must match it.
    """
    changes = []
    signatures = signatures or (
        "security.read_observation_facts(uuid,uuid,uuid[])",
        "security.observation_visibility_scope(uuid,uuid,uuid[])",
    )
    for signature in signatures:
        contract = json.loads(
            query(
                f"SELECT json_build_object('strict',proisstrict,'leakproof',proleakproof,'parallel',proparallel,'volatile',provolatile,'definer',prosecdef,'public',EXISTS(SELECT 1 FROM aclexplode(coalesce(proacl,acldefault('f',proowner))) a WHERE a.grantee=0 AND a.privilege_type='EXECUTE')) FROM pg_proc WHERE oid='{signature}'::regprocedure;"
            )
        )
        strict = "CALLED ON NULL INPUT" if contract["strict"] else "STRICT"
        leakproof = "NOT LEAKPROOF" if contract["leakproof"] else "LEAKPROOF"
        parallel = "UNSAFE" if contract["parallel"] == "s" else "SAFE"
        volatility = "VOLATILE" if contract["volatile"] != "v" else "STABLE"
        security = "INVOKER" if contract["definer"] else "DEFINER"
        public = (
            f"REVOKE EXECUTE ON FUNCTION {signature} FROM PUBLIC;"
            if contract["public"]
            else f"GRANT EXECUTE ON FUNCTION {signature} TO PUBLIC;"
        )
        for change in (
            f"ALTER FUNCTION {signature} SET work_mem='64kB';",
            f"ALTER FUNCTION {signature} {strict};",
            f"ALTER FUNCTION {signature} {leakproof};",
            f"ALTER FUNCTION {signature} PARALLEL {parallel};",
            f"ALTER FUNCTION {signature} {volatility};",
            f"ALTER FUNCTION {signature} SECURITY {security};",
            public,
            f"ALTER FUNCTION {signature} OWNER TO openetrm_runtime;",
            f"DO $$DECLARE d text=pg_get_functiondef('{signature}'::regprocedure);BEGIN EXECUTE replace(d,'AS $function$','AS $function$ /* synthetic drift */ ');END$$;",
        ):
            changes.append((change, signature))
    check_guard(query, migration.read_text(), number, guard, changes)

    if preserve_identity:
        selected = ",".join(
            "('" + signature + "','" + (private_copies or {}).get(signature, "") + "')"
            for signature in signatures
        )
        query(f"""BEGIN;
          CREATE TEMP TABLE public_helper_identity AS
          SELECT signature,private_copy,p.oid,p.proowner,p.proacl,p.prosrc,p.prolang,p.prosecdef,p.proconfig,
           p.proargtypes,p.proargnames,p.prorettype,p.provolatile,p.proparallel,p.proisstrict,p.proleakproof,
           row_number() OVER(ORDER BY signature) probe FROM(VALUES {selected})v(signature,private_copy)
          JOIN pg_proc p ON p.oid=to_regprocedure(signature);
          DO $$DECLARE item record;arguments text;BEGIN
           FOR item IN SELECT old.*,p.proname,n.nspname FROM public_helper_identity old
            JOIN pg_proc p USING(oid) JOIN pg_namespace n ON n.oid=p.pronamespace LOOP
            SELECT string_agg('NULL::'||format_type(t,NULL),',' ORDER BY i) INTO arguments
             FROM unnest(item.proargtypes) WITH ORDINALITY a(t,i);
            EXECUTE format('CREATE TEMP VIEW public_helper_probe_%s AS SELECT %I.%I(%s) AS value',
             item.probe,item.nspname,item.proname,coalesce(arguments,''));
           END LOOP;
          END$$;
          {migration_body(migration.read_text())}
          DO $$DECLARE item record;copy pg_proc;BEGIN
           IF EXISTS(SELECT FROM public_helper_identity old LEFT JOIN pg_proc current
             ON current.oid=to_regprocedure(old.signature)
             WHERE(current.oid,current.proowner,current.proacl) IS DISTINCT FROM(old.oid,old.proowner,old.proacl))
           THEN RAISE EXCEPTION 'Public helper identity or grants changed';END IF;
           FOR item IN SELECT * FROM public_helper_identity LOOP
            IF NOT EXISTS(SELECT FROM pg_rewrite r JOIN pg_depend d ON d.classid='pg_rewrite'::regclass AND d.objid=r.oid
             WHERE r.ev_class=to_regclass('pg_temp.public_helper_probe_'||item.probe)
             AND d.refclassid='pg_proc'::regclass AND d.refobjid=to_regprocedure(item.signature))
            THEN RAISE EXCEPTION 'Existing parsed dependency lost the public helper';END IF;
            IF item.private_copy='' THEN CONTINUE;END IF;
            SELECT * INTO STRICT copy FROM pg_proc WHERE oid=to_regprocedure(item.private_copy);
            IF(copy.proowner,copy.prosrc,copy.prolang,copy.prosecdef,copy.proconfig,copy.proargtypes,copy.proargnames,
               copy.prorettype,copy.provolatile,copy.proparallel,copy.proisstrict,copy.proleakproof)
             IS DISTINCT FROM(item.proowner,item.prosrc,item.prolang,item.prosecdef,item.proconfig,item.proargtypes,item.proargnames,
               item.prorettype,item.provolatile,item.proparallel,item.proisstrict,item.proleakproof)
             OR has_function_privilege('openetrm_runtime',copy.oid,'EXECUTE')
             OR has_function_privilege('openetrm_risk_worker',copy.oid,'EXECUTE')
             OR EXISTS(SELECT FROM aclexplode(coalesce(copy.proacl,acldefault('f',copy.proowner))) a WHERE a.grantee=0 AND a.privilege_type='EXECUTE')
            THEN RAISE EXCEPTION 'Private helper implementation or authority changed';END IF;
           END LOOP;
          END$$;ROLLBACK;""")
        print(
            f"PASS migration {number} preserves public helper identities, parsed dependencies and private implementation authority",
            flush=True,
        )
