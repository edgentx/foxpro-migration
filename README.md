# FoxPro to C# migration demonstrator

This repository takes one Visual FoxPro module from the capital budget system of
the Massachusetts Executive Office for Administration and Finance (A&F) and
rewrites it as a C# web API over SQL. Edgent LLC built it from the files attached
to a public A&F solicitation, called the RFQ in the code. It is a demonstrator,
not a service of the Commonwealth.

**Live:** <https://foxpro-demo.vforce360.ai/swagger>

---

## What is here, and what is not

| | |
|---|---|
| **One module of 199 is translated** | `QR86_26`, in full, from the supplied `QR86_26.PRG`, with both tables it writes. The inventory names 198 others. Their source was not supplied, nothing is known about what they compute, and nothing has been written for them. Each has an endpoint that answers **501** and names the missing file. |
| **What the equivalence test proves** | `tools/vfp_oracle.py` is Edgent's own line-for-line Python transcription of the FoxPro source. The C# translation matches it in every column of all 603 `QR86_26A` and 152 `QR86_26B` records. That is two readings of one source agreeing. It is **not** a comparison with output captured from a FoxPro runtime, because none was available, and a misreading common to both would pass. |
| **Row order is unconfirmed** | Rows are written in the order the module appends them. That order has not been compared with a FoxPro runtime. |
| **SQL Server** | Tested in CI only. `tests/FoxPro.SqlServer.Tests` loads the extract into a SQL Server 2022 container under `db/sqlserver/schema.sql`, and the three adapters and the whole report match the SQLite path and the golden file. It first passed on 2027-01-01. The live demonstration reads SQLite, and the SQL Server path has never run in production or on a server of the Commonwealth's. |
| **`QRCAP1`** | The table it writes was supplied and is readable at `/api/qrcap1/programs`. Its source was not, so the module itself counts among the 198. |

### Whose files these are

These came from the Commonwealth's public solicitation package and are not
Edgent's work:

| File | What it is |
|---|---|
| `prg/QR86_26.prg` | The FoxPro program, as supplied |
| `data/ma.db` | The two supplied tables, `X86_26.DBF` (1,038 journal lines) and `QRCAP1.DBF` (5,655 budget lines), converted to SQLite by `tools/loader.py` |
| `data/module-inventory.csv` | The supplied inventory spreadsheet, converted by `tools/inventory_to_csv.py` |

Three files are derived from them: the golden file, the captured API examples,
and the oracle. The rest is Edgent's.

---

## What QR86_26 does, and what the translation found

`QR86_26.PRG` scans `X86_26` journal lines for FY26, negates `INCDEC=2` amounts,
and accumulates each line into four hierarchy nodes per accept date: account,
department, MPC, application group. It writes two tables:

- **`QR86_26A`** is keyed on `accept+appgrp+mpc+dept+actnum`, with per-level
  running year-to-date columns and a flag where the hierarchy does not balance.
- **`QR86_26B`** is the same rollup with no date dimension, plus a `NO_BUDGET`
  placeholder for every `QRCAP1` budget line that has no movement, and an
  unexpended balance.

Four properties of the FoxPro source and the supplied data are worth knowing:

1. **The level sets are the invariant.** An account node accumulates `{4}`, a
   department node `{3,4}`, an MPC node `{2,3,4}`, an application-group node
   `{1,2,3,4}`. Inverted, they still produce plausible totals, so the unit tests
   and the comparison with the oracle both check them.

2. **`ENCUMBER` and `EXPENDED` are declared and never assigned** by this module,
   so they are zero and `UNEXPENDED` equals the row's own level column.

3. **`ACTNUM` is blank in every supplied journal line**, so the account level
   collapses into the department level and no level-4 rows exist in this
   extract. Unit tests exercise that code path.

4. **`QRCAP1` as supplied has no `MDNUM` column**, but the PRG's third
   no-budget pass reads `c.mdnum`. Against this data, FoxPro would raise
   *Variable MDNUM is not found*. The pass is implemented and skipped, and the
   skip is reported in the API's `diagnostics` and in the batch run's output. No
   department number is invented.

One reading could not be settled. FoxPro's `=` on character expressions under
`SET EXACT OFF` is a prefix match, and a blank right-hand side matches
everything. Every comparison in this PRG puts two same-width blank-padded fields
side by side, where prefix matching and equality coincide, so both the oracle and
the translation use equality. The readings differ only for a blank right-hand
operand, reached through the nine `QRCAP1` rows whose `MPC` is empty. Settling it
needs a FoxPro runtime and the Commonwealth's `SET EXACT` setting.

[`docs/modules/QR86_26.md`](docs/modules/QR86_26.md) describes the module step by
step.

---

## Layout

```
src/FoxPro.Domain/            the translated FoxPro logic: no database, no web
                              framework, no configuration, no packages
  Vfp/                        the FoxPro semantics the module relies on
  Qr86_26/                    the module
  Modules/                    the inventory's own types
src/FoxPro.Ports/             the interfaces the domain's callers read through
src/FoxPro.Adapters.Sql/      the only code that knows a database exists
src/FoxPro.Api/               endpoints, OpenAPI, errors, logging, batch entry
tests/FoxPro.Domain.Tests/    equivalence, module rules, adapters, architecture
tests/FoxPro.Api.Tests/       the real application over HTTP, in process
tests/FoxPro.SqlServer.Tests/ the same report from a real SQL Server
tests/tools/                  the command line tools
db/sqlserver/                 the SQL Server schema
tools/                        DBF loader, oracle, inventory converter, example
                              capture, per-module generator, package check
prg/, data/                   the Commonwealth's files, see above
deploy/helm/                  a Helm chart
```

The dependency direction is one way: `Api -> Adapters -> Ports -> Domain`.
`ArchitectureTests` fails if the domain or the ports acquire a dependency.

---

## Running it

With the .NET 10 SDK:

```bash
dotnet test FoxPro.sln
DB_PATH="$PWD/data/ma.db" dotnet run --project src/FoxPro.Api --urls http://localhost:8080
```

Or in a container. The image build runs the equivalence test:

```bash
docker build -t foxpro-migration .
docker run --rm -p 8080:8080 foxpro-migration
```

Either way, Swagger is at <http://localhost:8080/swagger>.

`dotnet test` reports the five SQL Server tests as skipped unless it is given a
server. They create a database, load it from `data/ma.db`, and drop it:

```bash
FOXPRO_TEST_SQLSERVER='Server=localhost;User Id=sa;Password=...;TrustServerCertificate=True' \
  dotnet test tests/FoxPro.SqlServer.Tests
```

### Batch execution

The same domain method runs on demand and unattended:

```bash
# Unattended: writes qr86_26a.csv and qr86_26b.csv with the PRG's column names
DB_PATH="$PWD/data/ma.db" dotnet run --project src/FoxPro.Api -- --run QR86_26 --out "$PWD/out"

# On demand
curl -X POST http://localhost:8080/api/qr86_26/run
```

### SQL Server

`Database__Provider=sqlserver` and `Database__ConnectionString=...` point the
adapters at SQL Server. A provider name that is not recognized stops startup.
Each query is written once; row limiting, the record-order column and the
catalog lookup are the three places where the two databases differ, all in
`SqlSource.cs`.

Create the tables with `db/sqlserver/schema.sql`. Money is `decimal(14,2)`, as the
FoxPro tables declare it. This repository has no production loader for SQL
Server; the integration test fills its database with `SqlBulkCopy`, and
`SqlServerDatabase.cs` shows how.

### Loading DBF files

```bash
python3 tools/loader.py --db ma.db X86_26.DBF QRCAP1.DBF
```

The DBF files themselves are not in this repository. The loader writes SQLite,
whose types are looser than the SQL Server schema's.

---

## Adding a module when its source is supplied

```bash
python3 tools/generate_module.py --list              # the 198 awaiting source
python3 tools/generate_module.py --module QRCAP2B
```

The generator creates the domain records and module, the port, the SQL adapter,
the oracle and the test fixture. Every generated file is a stub that fails until
someone writes it. Then, in order:

1. Put the real `.prg` in `prg/`.
2. Transcribe `tools/oracles/<prg>_oracle.py` from it, line for line. Generate the
   golden and read it before trusting it.
3. Write the translation in `src/FoxPro.Domain/<Prg>/`, remove the `Skip` on its
   test, and make it pass.
4. Add the name to `CsvModuleInventory.WithSource` and its run handler to
   `ModuleEndpoints.MapMigratedRun`.
5. Map its endpoints beside `Qr86_26Endpoints` and capture examples.

---

## The API

| | |
|---|---|
| `GET /api/health` | Readiness, proven by reading the migrated table through the adapter |
| `GET /api/modules` | The 199-module inventory with each module's state |
| `GET /api/modules/{prg}` | One module's entry |
| `GET /api/modules/{prg}/run` | One per module: QR86_26 runs and returns its summary, the other 198 answer 501 |
| `GET /api/qr86_26/table-a` | `QR86_26A` in the PRG's column names |
| `GET /api/qr86_26/table-b` | `QR86_26B` in the PRG's column names |
| `POST /api/qr86_26/run` | The same run as the QR86_26 link above, for a scheduler |
| `GET /api/qr86_26/cap-movement` | Application-group totals per accept date |
| `GET /api/qrcap1/programs` | The migrated `QRCAP1` table with a derived unexpended balance |

207 operations in total, 199 of them one per inventory module. Every QR86_26
read runs the module again over the full extract; nothing is cached.

**Examples are captured, not written.** `tools/capture_examples.py` calls the
running API and records the answers, and CI captures them again and fails on a
difference. Three fields differ on every call (`correlation_id`, `started_at`,
`duration_ms`) and are replaced with fixed placeholders. Nothing else is changed.
A 500 cannot be provoked on demand, so it is not documented.

**Errors** are RFC 7807 `application/problem+json` and carry the request's
correlation id. A filter value that cannot be used (an unknown `status`, a `date`
that is not a calendar date, a `level` that is not a whole number from 1 to 4, a
`limit` that is not a whole number in its range) answers 400 and names the
parameter. A well-formed value that matches nothing answers 200 with no rows.

**Every answer carries `X-Correlation-Id`**, a 500 included. An inbound one is
honored after it is capped and stripped to a safe character set. Logs are one
JSON object per line and carry the same id.

---

## Continuous integration

`.github/workflows/ci.yml` runs on every pull request and on every push to
`main`, on GitHub-hosted runners, with no secrets:

- lint the workflow
- restore, and fail on any package with a published advisory
- build with warnings as errors, then run the unit and API tests
- regenerate the golden file from the oracle and compare it byte for byte
- capture the API examples again and compare them with the committed ones
- render the Helm chart
- run the SQL Server integration test against a SQL Server container, and fail if
  any of its tests was skipped
- build the container image, start it, and follow the QR86_26 run link

## Deployment

Deployment is done outside this repository. `deploy/helm/foxpro-migration` is a
chart for the image; it has no defaults for the image, the host name or the TLS
secret, and `values.example.yaml` shows what to supply. Pin the image by digest.
