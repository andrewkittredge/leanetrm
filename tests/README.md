# Tests

This directory holds test payloads: the .NET check executables, the browser
scenarios, shared synthetic fixtures, and the Python unit tests of the tooling.

It is not the whole test suite, and most of it is not run from here. The runner,
the database and preview checks, and the CI group matrix live in
[`tools/`](../tools/README.md); read that page first for how verification is
organized. Frontend unit tests live in `web/tests/`.

| Path | Contents | Run by |
| --- | --- | --- |
| `OpenEtrm.*.Checks/` | Four .NET console executables of managed checks | The `managed` group directly; integration checks through the built assembly |
| `browser/` | Browser scenarios and the owned-browser harness | `tools/run_preview.py --browser-check` and the `*_browser.py` helpers |
| `fixtures/` | Synthetic SQL, JSON cases and independent oracles | .NET check projects, Python checks, frontend tests |
| `test_*.py` | Python `unittest` files for the scripts in `tools/` | The `repository` group |

## .NET check projects

`OpenEtrm.Api.Checks`, `OpenEtrm.MarketData.Checks`, `OpenEtrm.Rates.Checks` and
`OpenEtrm.Shared.Checks` are plain console programs, not a test-framework
project. Each `*Checks.cs` file holds static check methods that throw on
failure. `Program.cs` matches the command line and runs the selected set:

```sh
dotnet run --project tests/OpenEtrm.MarketData.Checks -- --gas-swing
```

Running without a flag executes that project's default set. A flag that is not
listed in `tools/check_all.py` is not part of the gate.

These projects are used in two ways:

- **As managed checks.** The `managed` group runs each listed flag once. These
  need no database.
- **As a component of integration checks.** Python checks in `tools/` execute
  the built `OpenEtrm.Api.Checks` assembly against a disposable database, often
  with a mode that takes a fixture file or connection as an argument.

Because of the second use, an edit to `OpenEtrm.Api.Checks` or
`OpenEtrm.MarketData.Checks` selects every CI group. Edits to
`OpenEtrm.Rates.Checks` and `OpenEtrm.Shared.Checks` select only `managed`.

`OpenEtrm.Api.Checks` also compiles a few source files linked from
`OpenEtrm.MarketData.Checks` and `fixtures/`, so those files have more than one
consumer.

## Browser scenarios

Each scenario in `browser/` exports a `run` function that drives the real
application in an installed Chromium-compatible browser. `owned-browser.mjs`
starts the browser process, hands the scenario its page actions, and stops the
process afterwards.

[`browser/run.mjs`](browser/run.mjs) is the only entry point. It takes the
application URL, the browser path and an optional suite flag, and maps the flag
to a list of scenarios; with no flag it runs the standard suites. It is not run
by hand: a preview check starts the database, API and web application first and
then launches it.

```sh
python3 tools/run_preview.py --pg-bin … --dotnet … --check \
  --gas-swing-check --browser-check --browser /path/to/browser
```

A new scenario must be imported and mapped to a suite flag in `run.mjs`, and
that flag must be reached from a preview check listed in `tools/check_all.py`.

The `*.test.mjs` files in `browser/` are different: they are Node unit tests of
the harness itself and run in the `repository` group with `node --test`.

## Fixtures

`fixtures/` holds data shared across languages: synthetic reference and market
SQL, JSON case tables that both the managed and frontend checks assert, and
independent oracle scripts with their recorded outputs. All of it is synthetic.
Anything here can have consumers in `tests/`, `tools/` and `web/tests/`, so a
change selects every CI group.

## Python unit tests

The `test_*.py` files test the Python in `tools/`: the runner, impact selection,
fixtures, preview startup, migration identity and release scripts. They add
`tools/` to `sys.path` and import its modules; neither directory is a package.

```sh
python3 -m unittest discover -s tests -p 'test_*.py'
```

They start no database, application or browser.
[`test_check_all.py`](test_check_all.py) and
[`test_ci_impact.py`](test_ci_impact.py) define the rules of the group matrix,
described in [`tools/README.md`](../tools/README.md#rules-the-runner-enforces).
