# MA A&F FoxPro migration

The Commonwealth of Massachusetts Executive Office for Administration and
Finance runs its capital budget reporting on Visual FoxPro. RFQ RQ-27-1003 asks
for those modules as C#.NET Web APIs over SQL Server, preserving functional
behavior, runnable both interactively and unattended, with unit tests per API
and documentation per module.

This repository is that, built on the one module A&F actually attached.

**Live:** <https://foxpro-demo.vforce360.ai/swagger>

---

## What is real, and what is not

This is the section to read first, and it is deliberately the first section.

### Real

| | |
|---|---|
| **QR86_26** | Translated in full from the supplied `QR86_26.PRG`. Both output tables, `QR86_26A` and `QR86_26B`, with the PRG's own column names. Proven against a line-for-line oracle on every build. |
| **The equivalence proof** | `tools/vfp_oracle.py` is a dumb transcription of the FoxPro source. It produces a golden file of 603 `QR86_26A` records and 152 `QR86_26B` records from A&F's own data. `dotnet test` compares the engineered C# translation against it, every column of every row. |
| **The migrated data** | `X86_26.DBF` (1,038 journal lines) and `QRCAP1.DBF` (5,655 budget lines), read straight out of DBF by `tools/loader.py` and landed in SQL. |
| **The architecture** | Hexagonal, four projects: a pure domain holding the translated logic, ports describing what it needs, SQL adapters as the only thing that touches a database, and a composition root. |
| **The SQL Server path** | The adapters share one set of SQL statements between SQLite and SQL Server behind a provider switch. Compiled, selectable, and covered by tests. |
| **The deployment** | Containerized, digest-pinned, Helm-managed, deployed by CI on merge to main, with a smoke test against the public host. |

### Not real, and not pretended to be

| | |
|---|---|
| **198 of the 199 modules** | The inventory spreadsheet names 199 modules. It carries `NAME` and `PRGNAME` and nothing else: no source, no schemas, no descriptions. Exactly one `.prg` was attached. Nothing has been written for the other 198, because nothing is known about them. |
| **What they do instead** | Every one is published, callable, and answers **501** with an RFC 7807 document naming the source file that is missing. `GET /api/modules` is the honest ledger: 199 total, 1 migrated, 198 awaiting source. |
| **SQL Server, live** | The SQL Server adapter has never been run against a live SQL Server, because none was supplied with the RFQ. It is written and compiled; treat it as reviewed and unproven. |
| **`QRCAP1`** | Its *output table* was attached, migrated, and is readable at `/api/qrcap1/programs`. Its *source* was not supplied, so `QRCAP1.PRG`'s logic is not implemented and the module is still listed as awaiting-source. Having a module's output is not having its logic. |

The alternative to all of this, publishing 198 endpoints that return plausible
numbers, would demo better and be indefensible. A migration is judged on whether
the new system agrees with the old one, and there is nothing to agree with until
the source arrives.

---

## What QR86_26 does, and what the translation found

`QR86_26.PRG` scans `X86_26` journal lines for FY26, negates `INCDEC=2` amounts,
and accumulates each line into four hierarchy nodes per accept date: account,
department, MPC, application group. It writes two tables:

- **`QR86_26A`** — keyed on `accept+appgrp+mpc+dept+actnum`, with per-level
  running year-to-date columns and a flag where the hierarchy does not balance.
- **`QR86_26B`** — the same rollup with no date dimension, plus a `NO_BUDGET`
  placeholder for every `QRCAP1` budget line that has no movement, and an
  unexpended balance.

Four things worth knowing, all of them properties of the original rather than of
the translation:

1. **The level sets are the invariant.** An account node accumulates `{4}`, a
   department node `{3,4}`, an MPC node `{2,3,4}`, an application-group node
   `{1,2,3,4}`. The first translation pass had these inverted, produced entirely
   plausible totals, and was caught by the equivalence harness. That is the
   argument for keeping the harness in CI rather than treating it as a one-time
   exercise.

2. **`ENCUMBER` and `EXPENDED` are declared and never assigned** by this module,
   so they are zero and `UNEXPENDED` equals the row's own level column. That is
   the module's behavior, not a gap in the translation.

3. **`ACTNUM` is blank in every supplied journal line**, so the account level
   collapses into the department level and no level-4 rows exist in this
   extract. The code path is implemented and exercised by unit tests.

4. **`QRCAP1` as supplied has no `MDNUM` column**, but the PRG's third
   no-budget pass reads `c.mdnum`. Against this data, VFP would raise
   *Variable MDNUM is not found*. The pass is implemented and skipped, and the
   skip is reported in the API response's `diagnostics` and in the batch run's
   output. It is not silently dropped and no department number is invented.

One reading could not be settled from the artifacts supplied. VFP's `=` on
character expressions under `SET EXACT OFF` is a prefix match, and a blank
right-hand side matches everything. Every comparison in this PRG puts two
same-width blank-padded fields from the same schema side by side, where prefix
matching and equality coincide, so both the oracle and the translation use
equality. The one place the readings diverge is a blank right-hand operand,
reached via the nine `QRCAP1` rows whose `MPC` is empty. Settling it needs the
VFP runtime and the Commonwealth's `SET EXACT` setting, and it is called out
here rather than guessed at.

---

## Layout

```
src/FoxPro.Domain/          the translated FoxPro logic. No database, no web
                            framework, no configuration, no logging. If a
                            package needs adding here, logic has leaked out.
  Vfp/                      the VFP semantics the modules rely on: SEEK on
                            first match, APPEND BLANK always growing the
                            record list, LEFT, n(14,2) storage
  Qr86_26/                  the module
  Modules/                  the inventory's own types
src/FoxPro.Ports/           interfaces the domain depends on, so it never
                            depends on a driver or a dialect
src/FoxPro.Adapters.Sql/    the only code in the solution that knows a
                            database exists. One SQL text, two providers.
src/FoxPro.Api/             composition root, Swagger, RFC 7807, correlation
                            ids, structured logging, batch entry point
tests/FoxPro.Domain.Tests/  equivalence against the golden, plus unit tests
  golden/                   the oracle's output, committed
tools/                      loader, oracle, inventory converter, example
                            capture, per-module generator
prg/                        the FoxPro sources A&F supplied
data/                       the migrated extract and the module inventory
deploy/helm/                the chart CI deploys
```

The dependency direction is one way: `Api -> Adapters -> Ports -> Domain`. The
domain project has no `PackageReference` at all, and that is the check worth
keeping.

---

## Running it

```bash
# Everything, in a container, including the equivalence test as a build stage
docker build -t foxpro-migration .
docker run --rm -p 8080:8080 foxpro-migration
open http://localhost:8080/swagger

# Or with a local .NET 10 SDK
dotnet test FoxPro.sln          # 48 tests, equivalence included
dotnet run --project src/FoxPro.Api
```

### Batch execution

The RFQ asks for the same logic on demand and unattended. Two entry points, one
domain method, so a nightly job and an interactive call cannot produce different
numbers:

```bash
# Unattended: writes qr86_26a.csv and qr86_26b.csv with the PRG's own headers
dotnet FoxPro.Api.dll --run QR86_26 --out ./out

# On demand
curl -X POST https://foxpro-demo.vforce360.ai/api/qr86_26/run
```

### The SQL Server swap

The adapters derive from a single `SqlSource` that owns the provider switch, so
the SQL text is written once and both providers execute the same statement. The
only dialect-aware fragment is row limiting, kept in one visible method rather
than spread through the queries.

Switching is configuration:

```yaml
database:
  provider: sqlserver
  connectionStringSecret: foxpro-sqlserver   # never a literal, never in git
  connectionStringKey: connection-string
```

or locally, `Database__Provider=sqlserver` and `Database__ConnectionString=...`.
No code changes, and the domain does not know it happened. What is *not* claimed:
this has not been exercised against a live SQL Server instance.

### Loading new DBF extracts

```bash
python3 tools/loader.py            # DBF -> SQL, ~60 lines, stdlib only
```

DBF is a fully documented format. In the target architecture the same load
lands in SQL Server via `SqlBulkCopy`; the schema is identical either way.

---

## Adding a module when A&F supplies its source

The work has a fixed shape, and the generator lays that shape out so the
engineer's whole job is the part that needs judgement:

```bash
python3 tools/generate_module.py --list              # what is still awaiting source
python3 tools/generate_module.py --module QRCAP2B
```

That creates the domain records and module, the port, the SQL adapter, the
oracle, and the test fixture, in the house layout. Every generated file is a
stub that fails loudly. **Nothing generated computes anything**, because a
generator that emitted plausible rollup code would be manufacturing exactly what
this project refuses to manufacture.

Then, in order:

1. Put the real `.prg` in `prg/`.
2. Transcribe `tools/oracles/<prg>_oracle.py` from it, line for line. Keep it
   dumb. Generate the golden and read it before trusting it.
3. Write the translation in `src/FoxPro.Domain/<Prg>/`, remove the `Skip` on its
   test, and make it pass.
4. Add the name to `CsvModuleInventory.WithSource` with a note that is true.
5. Map its endpoints beside `Qr86_26Endpoints`, capture examples, and its status
   flips from `awaiting-source` to `migrated` on the next build.

---

## The API

Swagger is served at `/swagger`, relative to whatever host serves it: the
document's server list is rewritten per request from the forwarded headers, so
Try-it-out calls the address the evaluator is browsing rather than the pod's
internal origin.

Every operation carries worked examples **captured from real calls** against
A&F's own extract by `tools/capture_examples.py`. None of it is hand-typed, and
CI re-captures and diffs on every run, so an example that has drifted from
reality fails a build instead of misleading a reader. Parameters arrive
prefilled with values that exist in the data (`appgrp=DCAM`, `date=2025-06-27`,
`q=park`), and both success and RFC 7807 failure bodies are shown.

Two rules keep that claim precise:

- **A status that cannot be provoked is not documented.** The 400 example is a
  real response to `?limit=abc`. There is no 500 example, because nothing can
  produce one on demand and a fabricated one would be exactly the thing this
  repository refuses to ship. An earlier version derived the 400 from the 404
  by editing fields, and it went out carrying the 404's `instance` path beside
  a message about `limit`: an example that could not have come from any real
  call, on the page whose whole job is to show what real calls look like.
- **Three fields are normalized, and only three.** `correlation_id`,
  `started_at` and `duration_ms` are per-request by nature and would differ on
  every capture, which would make the CI diff fail every run and teach everyone
  to ignore it. They carry fixed placeholder values, recorded in the file's
  `_meta`. Nothing else in any example is touched.

| | |
|---|---|
| `GET /api/health` | Readiness, proven by reading the migrated table through the adapter |
| `GET /api/modules` | The 199-module inventory with each module's true state |
| `GET /api/modules/{prg}` | One module's entry |
| `GET /api/modules/{prg}/run` | One per module: QR86_26 runs and returns its summary, the other 198 answer 501 |
| `GET /api/qr86_26/table-a` | `QR86_26A` in the PRG's column names |
| `GET /api/qr86_26/table-b` | `QR86_26B` in the PRG's column names |
| `POST /api/qr86_26/run` | The same run as the QR86_26 link above, for a scheduler |
| `GET /api/qr86_26/cap-movement` | Application-group totals per accept date |
| `GET /api/qrcap1/programs` | The migrated `QRCAP1` table with a derived unexpended balance |

207 operations in total, 199 of them one per inventory module.

A filter value that cannot be used (an unknown `status`, a `date` that is not a
calendar date, a `level` outside 1 to 4, a `limit` outside its range) answers 400
and names the parameter. A well-formed value that matches nothing answers 200
with no rows.

Errors are RFC 7807 `application/problem+json`, always, with the request's
correlation id in an extension member. Every request is stamped with
`X-Correlation-Id` (an inbound one is honored, length-capped and sanitized
first) and it is pushed into the logging scope, so every line emitted while
handling a request carries it. Logs are one JSON object per line. No PII is
logged.

---

## CI/CD

`ci.yml` on every pull request:

- build and test on `vforce360-arc` with `actions/setup-dotnet`
- **regenerate the golden from the oracle and diff it against the committed
  one**, so nobody can quietly move the golden to make a divergence go away
- build the real image, run it, re-capture the Swagger examples and diff
- assert the published document has 199 module endpoints and that every
  parameter and every response carries an example

`deploy.yml` on merge to `main`, on `vforce360-deploy`:

- build (the Dockerfile runs the equivalence test as a build stage, so a
  divergent module fails before anything is pushed)
- push to `192.168.0.118:32000/edgent/foxpro-migration` with an auto-incremented
  tag
- resolve the digest the registry accepted and deploy by digest, never by tag:
  microk8s caches by tag and will happily serve a stale image for one it has
  seen before
- adopt the live objects into the Helm release, then `helm upgrade --install
  --wait`
- smoke test the public host end to end: health, 199 modules in the served
  document, and a relative server list

### Two deployment details worth knowing

**The Service is headless, on purpose.** This cluster's service CIDR is
exhausted and cannot allocate new ClusterIPs (cockpit#1142), so a Service with a
virtual IP does not create at all. ingress-nginx resolves the headless Service
to its endpoints and proxies to the pod. Do not "fix" this to `ClusterIP`.

**The chart adopts rather than recreates.** The live `Deployment`, `Service` and
`Ingress` named `foxpro-demo` were created with `kubectl apply` before this
repository existed. Helm refuses to adopt an object lacking its ownership
metadata, so the deploy job stamps that metadata first, idempotently. The
alternative, delete and recreate, takes the host down and would let two
immutable fields (the Deployment's selector and the Service's `clusterIP`)
change silently.

---

## Provenance

Everything here derives from artifacts A&F attached to the RFQ: `qr86_26.prg`,
`x86_26.DBF`, `qrcap1.DBF`, `inventory.xlsx`, and the RFQ document. The module
inventory in `data/module-inventory.csv` is regenerated from the spreadsheet by
`tools/inventory_to_csv.py` rather than maintained by hand, so nobody can pad it.

Where an artifact does not support a claim, this repository says so instead of
making the claim.
