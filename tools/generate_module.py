"""Scaffold the files a newly supplied FoxPro module needs, in the house layout.

When A&F supplies a .prg, the work has a fixed shape, and this generator lays
that shape out so the engineer's whole job is the part that requires judgement:
reading the FoxPro and writing the translation and the oracle.

It creates, for module <PRG>:

    prg/<PRG>.prg                                   (placeholder for the source)
    src/FoxPro.Domain/<Prg>/<Prg>Records.cs         the module's own row types
    src/FoxPro.Domain/<Prg>/<Prg>Module.cs          the translated logic
    src/FoxPro.Ports/<Prg>Ports.cs                  what the module needs read
    src/FoxPro.Adapters.Sql/Sql<Prg>Source.cs       the SQL that reads it
    tools/oracles/<prg>_oracle.py                   the line-for-line oracle
    tests/FoxPro.Domain.Tests/<Prg>Tests.cs         equivalence + unit tests

Nothing generated here computes anything. Every file is deliberately a stub
that fails loudly until a human fills it in, because a generator that emitted
plausible rollup code would be manufacturing exactly the thing this project
refuses to manufacture: behavior for a module nobody has read.

Once the module is implemented, add its name to CsvModuleInventory.WithSource
and its endpoint moves from 501 to live on the next build.

    python3 tools/generate_module.py --list
    python3 tools/generate_module.py --module QRCAP2B
    python3 tools/generate_module.py --module QRCAP2B --force
"""

import argparse
import csv
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent


def pascal(prg):
    """QRCAP2B -> Qrcap2b, QR86_26 -> Qr86_26. Matches the existing module."""
    return prg[:1].upper() + prg[1:].lower()


DOMAIN_RECORDS = '''namespace FoxPro.Domain.{ns};

/// <summary>
/// The row types {prg}.PRG writes.
/// </summary>
/// <remarks>
/// Mirror the PRG's CREATE TABLE exactly: same column names, same order, same
/// widths in the doc comment. These tables are delivered artifacts and their
/// shape is the contract the Commonwealth's existing consumers read.
/// </remarks>
public sealed class {pascal}Row
{{
    // TODO({prg}): one property per column of the PRG's CREATE TABLE.
}}

/// <summary>The module's output, plus the steps of the PRG that could not run.</summary>
public sealed record {pascal}Result(
    IReadOnlyList<{pascal}Row> Rows,
    IReadOnlyList<string> Diagnostics);
'''

DOMAIN_MODULE = '''namespace FoxPro.Domain.{ns};

/// <summary>
/// {prg}, translated from {prg}.PRG.
/// </summary>
/// <remarks>
/// Pure domain: no database, no HTTP, no configuration, no clock. Follow the
/// PRG section by section rather than tidying it into something shorter; the
/// reviewer on the Commonwealth's side will be reading the original next to
/// this, and lining up beats being clever.
///
/// See Qr86_26Module for the worked example, and FoxPro.Domain.Vfp (VfpTable,
/// VfpValue) for the FoxPro semantics already modelled: SEEK on first match,
/// APPEND BLANK always growing, LEFT, n(14,2) quantization.
/// </remarks>
public static class {pascal}Module
{{
    // TODO({prg}): take the ports this module reads as parameters, the way
    // Qr86_26Module.Run takes IJournalLineSource's and ICapitalProgramSource's
    // output. The signature stays parameterless only until it is written.
    public static {pascal}Result Run()
    {{
        throw new NotImplementedException(
            "{prg}.PRG has been supplied but not yet translated. Translate it here, "
            + "transcribe tools/oracles/{lower}_oracle.py from the same source, and let "
            + "the equivalence test decide when it is done.");
    }}
}}
'''

PORTS = '''namespace FoxPro.Ports;

/// <summary>
/// What {prg} needs read, described without saying where it lives.
/// </summary>
/// <remarks>
/// Add `using FoxPro.Domain.{ns};` when the methods start returning the module's
/// own record types.
/// </remarks>
public interface I{pascal}Source
{{
    // TODO({prg}): one method per table the PRG opens.
}}
'''

ADAPTER = '''using FoxPro.Ports;

namespace FoxPro.Adapters.Sql;

/// <summary>
/// Extracts {prg}'s inputs from SQL. One SQL statement, both providers.
/// </summary>
/// <remarks>
/// Derive from SqlSource so the SQLite and SQL Server paths share their SQL and
/// cannot drift. Name every column explicitly: an explicit projection makes a
/// schema change on the Commonwealth's side fail here, loudly, instead of
/// arriving in the domain as a silently absent field.
/// </remarks>
public sealed class Sql{pascal}Source : SqlSource, I{pascal}Source
{{
    public Sql{pascal}Source(string connectionString, SqlProvider provider)
        : base(connectionString, provider)
    {{
    }}

    // TODO({prg}): implement I{pascal}Source against the PRG's input tables.
}}
'''

ORACLE = '''"""The equivalence oracle for {prg}.PRG.

This file exists to be DUMB. Transcribe the PRG line for line, in the same
order, with the same variable names. Do not factor it, do not optimize it, do
not make it idiomatic. The engineered translation lives in
src/FoxPro.Domain/{ns}; this is the independent thing it has to agree with.

See tools/vfp_oracle.py for the worked example, including how VFP's SEEK,
APPEND BLANK, LOCATE FOR and n(14,2) storage are modelled.

Emit the golden with:
    python3 tools/oracles/{lower}_oracle.py --db data/ma.db \\
        --out tests/FoxPro.Domain.Tests/golden/{lower}.golden.json
"""

import argparse
import json
import sqlite3


def run(db_path):
    conn = sqlite3.connect(db_path)
    conn.row_factory = sqlite3.Row
    raise NotImplementedError("transcribe {prg}.PRG here, line for line")


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--db", default="data/ma.db")
    ap.add_argument("--out", default="tests/FoxPro.Domain.Tests/golden/{lower}.golden.json")
    args = ap.parse_args()
    rows, diagnostics = run(args.db)
    with open(args.out, "w") as f:
        json.dump({{"rows": rows, "diagnostics": diagnostics}}, f, indent=1, sort_keys=True)
        f.write("\\n")
    print(f"{{len(rows)}} records -> {{args.out}}")


if __name__ == "__main__":
    main()
'''

TESTS = '''using FoxPro.Domain.{ns};
using Xunit;

namespace FoxPro.Domain.Tests;

/// <summary>
/// {prg}: equivalence against the oracle, then the individual rules.
/// </summary>
/// <remarks>
/// The equivalence test tells you the whole module is right today. The unit
/// tests tell you which rule broke when it stops being right. Both are needed;
/// see EquivalenceTests and Qr86_26ModuleTests for the worked pair.
/// </remarks>
public sealed class {pascal}Tests
{{
    [Fact(Skip = "{prg} is not translated yet: no source, or no oracle. Remove the skip when both exist.")]
    public void Matches_the_vfp_oracle_row_for_row()
    {{
        // TODO({prg}): load golden/{lower}.golden.json and compare every column
        // of every row against {pascal}Module.Run, the way EquivalenceTests does.
    }}
}}
'''


FILES = [
    ("prg/{prg}.prg", "* {prg}.PRG has not been supplied by A&F. Drop the FoxPro source here.\n"),
    ("src/FoxPro.Domain/{ns}/{pascal}Records.cs", DOMAIN_RECORDS),
    ("src/FoxPro.Domain/{ns}/{pascal}Module.cs", DOMAIN_MODULE),
    ("src/FoxPro.Ports/{pascal}Ports.cs", PORTS),
    ("src/FoxPro.Adapters.Sql/Sql{pascal}Source.cs", ADAPTER),
    ("tools/oracles/{lower}_oracle.py", ORACLE),
    ("tests/FoxPro.Domain.Tests/{pascal}Tests.cs", TESTS),
]


def inventory():
    path = ROOT / "data" / "module-inventory.csv"
    with open(path, newline="") as f:
        return {row["prgname"].upper(): row["name"] for row in csv.DictReader(f)}


def migrated():
    """The modules the API reports as migrated, read from the one place that says so."""
    source = (ROOT / "src" / "FoxPro.Adapters.Sql" / "CsvModuleInventory.cs").read_text()
    declared = re.search(r"WithSource = new\(.*?\) \{(.*?)\};", source, re.DOTALL)
    if declared is None:
        raise SystemExit("CsvModuleInventory.cs no longer declares WithSource the way this tool reads it")
    return {name.upper() for name in re.findall(r'"([^"]+)"', declared.group(1))}


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    what = ap.add_mutually_exclusive_group(required=True)
    what.add_argument("--module", help="a program name from data/module-inventory.csv, e.g. QRCAP2B")
    ap.add_argument("--force", action="store_true", help="overwrite files that already exist")
    what.add_argument("--list", action="store_true", help="list every module still awaiting source and exit")
    args = ap.parse_args()

    inv = inventory()
    if args.list:
        done = migrated()
        for prg, group in sorted(inv.items()):
            if prg in done:
                continue
            print(f"{prg:12s} {group}")
        return

    prg = args.module.strip().upper()
    if prg not in inv:
        print(f"{prg} is not in data/module-inventory.csv. The inventory is the "
              f"authority on which modules exist; adding one means A&F sent a new list.",
              file=sys.stderr)
        raise SystemExit(2)

    subs = {"prg": prg, "pascal": pascal(prg), "ns": pascal(prg), "lower": prg.lower()}

    written, skipped = [], []
    for template_path, template_body in FILES:
        path = ROOT / template_path.format(**subs)
        if path.exists() and not args.force:
            skipped.append(path)
            continue
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(template_body.format(**subs))
        written.append(path)

    for p in written:
        print(f"created  {p.relative_to(ROOT)}")
    for p in skipped:
        print(f"exists   {p.relative_to(ROOT)}  (pass --force to overwrite)")

    print(f"""
Next, in this order:
  1. Put the real {prg}.PRG in prg/{prg}.prg.
  2. Transcribe tools/oracles/{prg.lower()}_oracle.py from it, line for line.
     Generate the golden and READ it before trusting it.
  3. Write the translation in src/FoxPro.Domain/{subs['ns']}/, then remove the
     Skip on {subs['pascal']}Tests and make it pass.
  4. Add "{prg}" to CsvModuleInventory.WithSource and give it a note that is true.
  5. Map its endpoints beside Qr86_26Endpoints, with captured examples
     (tools/capture_examples.py), and its status flips from awaiting-source
     to migrated on the next build.""")


if __name__ == "__main__":
    main()
