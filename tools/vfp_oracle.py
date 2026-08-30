"""The equivalence oracle: a line-for-line transcription of QR86_26.PRG.

This file exists to be DUMB. It is deliberately not factored, not optimized and
not idiomatic Python: every block below maps to a contiguous block of the
Visual FoxPro source, in the same order, using the same variable names. That is
the whole point. The C# in src/FoxPro.Domain is the engineered translation; this
is the thing it has to agree with, and if the two ever disagree the oracle is
right until a human says otherwise.

Fidelity notes, all of them deliberate and all of them documented in the README:

1. `seek()` in VFP finds the FIRST record matching an index key, and
   `append blank` creates a new physical record even when the key already
   exists. So the tables here are a record LIST plus a first-occurrence index,
   not a dict. Modelling them as a dict would silently collapse duplicate-key
   appends and change the row count of the delivered table.

2. VFP's `=` on character expressions under SET EXACT OFF is a prefix match, and
   a blank right-hand side matches everything. Every comparison in the PRG
   compares two same-width, blank-padded fields drawn from the same schema, for
   which prefix matching and equality coincide, so this transcription uses
   equality. The one place the two readings diverge is a BLANK right-hand
   operand (see `locate_b`), which the PRG reaches via qrcap1 rows whose MPC is
   empty. Equality is used there too, and the divergence is called out in the
   README rather than guessed at: settling it needs the VFP runtime and the
   Commonwealth's SET EXACT setting, neither of which was supplied.

3. QRCAP1.DBF as supplied has no MDNUM column, but the PRG's third no-budget
   pass reads `c.mdnum`. Against the attached data that pass would raise
   "Variable MDNUM is not found" in VFP. It is implemented here and skipped when
   the column is absent, and the skip is reported rather than hidden.

4. ENCUMBER and EXPENDED in qr86_26b are declared by the PRG and never
   assigned by it, so they are zero, and UNEXPENDED therefore equals the row's
   own level column. That is what the module does; it is not a translation gap.
"""

import argparse
import json
import sqlite3


class Table:
    """A VFP free table: physical records in append order, plus an index.

    `seek` resolves against the first record carrying a key, exactly as a VFP
    index does; `append_blank` always grows the record list.
    """

    def __init__(self, fields, key_fields):
        self.fields = fields
        self.key_fields = key_fields
        self.records = []
        self._index = {}

    def _key(self, rec):
        return tuple(rec[f] for f in self.key_fields)

    def append_blank(self):
        rec = {f: v for f, v in self.fields.items()}
        self.records.append(rec)
        return rec

    def reindex(self, rec):
        k = self._key(rec)
        if k not in self._index:
            self._index[k] = rec

    def seek(self, key):
        return self._index.get(key)


BLANK_A = {
    "flag": "", "accept": "", "appgrp": "", "mpc": "", "dept": "", "actnum": "",
    "level": 0,
    "ytd_lvl1": 0.0, "ytd_lvl2": 0.0, "ytd_lvl3": 0.0, "ytd_lvl4": 0.0,
    "level1": 0.0, "level2": 0.0, "level3": 0.0, "level4": 0.0,
}

BLANK_B = {
    "flag": "", "no_budget": "", "appgrp": "", "mpc": "", "dept": "", "actnum": "",
    "level": 0,
    "level1": 0.0, "level2": 0.0, "level3": 0.0, "level4": 0.0,
    "encumber": 0.0, "expended": 0.0, "unexpended": 0.0,
}


def _s(v):
    return "" if v is None else str(v)


def run(db_path):
    conn = sqlite3.connect(db_path)
    conn.row_factory = sqlite3.Row

    # create table qr86_26a FREE (...) / index on accept+appgrp+mpc+dept+actnum
    a = Table(BLANK_A, ("accept", "appgrp", "mpc", "dept", "actnum"))
    # create table qr86_26b FREE (...) / index on appgrp+mpc+dept+actnum
    b = Table(BLANK_B, ("appgrp", "mpc", "dept", "actnum"))

    diagnostics = []

    # select e / use x86_26 / SCAN for lineamt<>0
    for e in conn.execute("SELECT * FROM x86_26"):
        e = dict(e)
        if not e["lineamt"]:
            continue

        # if type('accept')='D' ... XACCEPT is always the ISO form
        raw = e["accept"]
        xaccept = raw.isoformat() if hasattr(raw, "isoformat") else _s(raw)[:10]
        xdate = xaccept
        xamt = e["lineamt"] * (-1 if e["incdec"] == 2 else 1)
        xmd = _s(e["mdnum"])[:3]
        xact = _s(e["actnum"])[:8]
        xlevel = e["level0"]
        egrp = _s(e["app_grp"])
        empc = _s(e["mpc"])

        # ---- table A, four hierarchy nodes ------------------------------
        r = a.seek((xdate, egrp, empc, xmd, xact))
        if r is None:
            r = a.append_blank()
            r["accept"], r["appgrp"], r["mpc"], r["dept"], r["actnum"] = xdate, egrp, empc, xmd, xact
            a.reindex(r)
        r["level4"] += xamt if xlevel == 4 else 0

        r = a.seek((xdate, egrp, empc, xmd, ""))
        if r is None:
            r = a.append_blank()
            r["accept"], r["appgrp"], r["mpc"], r["dept"] = xdate, egrp, empc, xmd
            a.reindex(r)
        r["level3"] += xamt if xlevel == 3 else 0
        r["level4"] += xamt if xlevel == 4 else 0

        r = a.seek((xdate, egrp, empc, "", ""))
        if r is None:
            r = a.append_blank()
            r["accept"], r["appgrp"], r["mpc"] = xdate, egrp, empc
            a.reindex(r)
        r["level2"] += xamt if xlevel == 2 else 0
        r["level3"] += xamt if xlevel == 3 else 0
        r["level4"] += xamt if xlevel == 4 else 0

        r = a.seek((xdate, egrp, "", "", ""))
        if r is None:
            r = a.append_blank()
            r["accept"], r["appgrp"] = xdate, egrp
            a.reindex(r)
        r["level1"] += xamt if xlevel == 1 else 0
        r["level2"] += xamt if xlevel == 2 else 0
        r["level3"] += xamt if xlevel == 3 else 0
        r["level4"] += xamt if xlevel == 4 else 0

        # ---- table B, same four nodes without the accept dimension ------
        r = b.seek((egrp, empc, xmd, xact))
        if r is None:
            r = b.append_blank()
            r["appgrp"], r["mpc"], r["dept"], r["actnum"] = egrp, empc, xmd, xact
            b.reindex(r)
        r["level4"] += xamt if xlevel == 4 else 0

        r = b.seek((egrp, empc, xmd, ""))
        if r is None:
            r = b.append_blank()
            r["appgrp"], r["mpc"], r["dept"] = egrp, empc, xmd
            b.reindex(r)
        r["level3"] += xamt if xlevel == 3 else 0
        r["level4"] += xamt if xlevel == 4 else 0

        r = b.seek((egrp, empc, "", ""))
        if r is None:
            r = b.append_blank()
            r["appgrp"], r["mpc"] = egrp, empc
            b.reindex(r)
        r["level2"] += xamt if xlevel == 2 else 0
        r["level3"] += xamt if xlevel == 3 else 0
        r["level4"] += xamt if xlevel == 4 else 0

        r = b.seek((egrp, "", "", ""))
        if r is None:
            r = b.append_blank()
            r["appgrp"] = egrp
            b.reindex(r)
        r["level1"] += xamt if xlevel == 1 else 0
        r["level2"] += xamt if xlevel == 2 else 0
        r["level3"] += xamt if xlevel == 3 else 0
        r["level4"] += xamt if xlevel == 4 else 0
    # ENDSCAN

    # The PRG's money columns are n(14,2): VFP rounds on every REPLACE into the
    # field, so the stored value never carries sub-cent noise. Quantizing here
    # reproduces that, and it matters because the flag rules below compare these
    # columns for INEQUALITY, which is not a safe thing to do on unrounded
    # binary floats. The C# side uses decimal and quantizes at the same points.
    for r in a.records:
        for c in ("level1", "level2", "level3", "level4"):
            r[c] = round(r[c], 2)
    for r in b.records:
        for c in ("level1", "level2", "level3", "level4"):
            r[c] = round(r[c], 2)

    # select a / the four sequential level replaces: the deepest non-blank wins
    for r in a.records:
        if r["appgrp"]:
            r["level"] = 1
        if r["mpc"]:
            r["level"] = 2
        if r["dept"]:
            r["level"] = 3
        if r["actnum"]:
            r["level"] = 4

    # The YTD SCAN. Each record contributes its own level1..4 to the ytd_lvl1..4
    # of every record sharing its (appgrp, mpc, dept, actnum) whose accept is on
    # or after its own, itself included. level1..4 are not touched by the
    # replace, so there is no feedback and the pass is order independent.
    by_group = {}
    for r in a.records:
        by_group.setdefault((r["appgrp"], r["mpc"], r["dept"], r["actnum"]), []).append(r)
    for r in a.records:
        for s in by_group[(r["appgrp"], r["mpc"], r["dept"], r["actnum"])]:
            if s["accept"] >= r["accept"]:
                s["ytd_lvl1"] += r["level1"]
                s["ytd_lvl2"] += r["level2"]
                s["ytd_lvl3"] += r["level3"]
                s["ytd_lvl4"] += r["level4"]

    for r in a.records:
        for c in ("ytd_lvl1", "ytd_lvl2", "ytd_lvl3", "ytd_lvl4"):
            r[c] = round(r[c], 2)

    for r in a.records:
        if r["level"] == 1 and r["ytd_lvl1"] != r["ytd_lvl2"]:
            r["flag"] = "X"
    for r in a.records:
        if r["level"] == 2 and (r["ytd_lvl2"] != r["ytd_lvl3"] and r["ytd_lvl3"] != 0):
            r["flag"] = "X"

    # select b / the same level assignment, then B's flags off the plain levels
    for r in b.records:
        if r["appgrp"]:
            r["level"] = 1
        if r["mpc"]:
            r["level"] = 2
        if r["dept"]:
            r["level"] = 3
        if r["actnum"]:
            r["level"] = 4

    for r in b.records:
        if r["level"] == 1 and r["level1"] != r["level2"]:
            r["flag"] = "X"
    for r in b.records:
        if r["level"] == 2 and (r["level2"] != r["level3"] and r["level3"] != 0):
            r["flag"] = "X"

    # select c / use qrcap1 / SCAN: mark the budget lines that have no movement
    cap_cols = {d[1] for d in conn.execute("PRAGMA table_info(qrcap1)")}
    has_mdnum = "mdnum" in cap_cols
    if not has_mdnum:
        diagnostics.append(
            "qrcap1 has no MDNUM column, so the PRG's level-3 no-budget pass "
            "(locate for level=3 ... and dept=c.mdnum) cannot run against the "
            "supplied extract; it is implemented and skipped, not fabricated."
        )

    def locate_b(pred):
        for rec in b.records:
            if pred(rec):
                return rec
        return None

    for c in conn.execute("SELECT * FROM qrcap1"):
        c = dict(c)
        cgrp = _s(c.get("apprgrp"))
        cmpc = _s(c.get("mpc"))
        cmd = _s(c.get("mdnum"))[:3] if has_mdnum else ""

        if locate_b(lambda r: r["level"] == 1 and r["appgrp"] == cgrp) is None:
            r = b.append_blank()
            r["level"], r["appgrp"], r["no_budget"] = 1, cgrp, "X"
            b.reindex(r)

        if locate_b(lambda r: r["level"] == 2 and r["appgrp"] == cgrp and r["mpc"] == cmpc) is None:
            r = b.append_blank()
            r["level"], r["appgrp"], r["mpc"], r["no_budget"] = 2, cgrp, cmpc, "X"
            b.reindex(r)

        if has_mdnum:
            if locate_b(lambda r: r["level"] == 3 and r["appgrp"] == cgrp
                        and r["mpc"] == cmpc and r["dept"] == cmd) is None:
                r = b.append_blank()
                r["level"], r["appgrp"], r["mpc"], r["dept"], r["no_budget"] = 3, cgrp, cmpc, cmd, "X"
                b.reindex(r)
    # ENDSCAN

    # select b / unexpended is the row's own level column less EXPENDED, which
    # this module never populates.
    for r in b.records:
        if r["level"] in (1, 2, 3, 4):
            r["unexpended"] = round(r[f"level{r['level']}"] - r["expended"], 2)

    conn.close()
    return a.records, b.records, diagnostics


def _round(rec, cols):
    out = dict(rec)
    for c in cols:
        out[c] = round(out[c] + 0.0, 2)
    return out


A_MONEY = ("ytd_lvl1", "ytd_lvl2", "ytd_lvl3", "ytd_lvl4", "level1", "level2", "level3", "level4")
B_MONEY = ("level1", "level2", "level3", "level4", "encumber", "expended", "unexpended")


def main():
    ap = argparse.ArgumentParser(description="Run the QR86_26 VFP oracle and emit the golden file.")
    ap.add_argument("--db", default="data/ma.db")
    ap.add_argument("--out", default="tests/FoxPro.Domain.Tests/golden/qr86_26.golden.json")
    args = ap.parse_args()

    a, b, diagnostics = run(args.db)
    golden = {
        "source": "QR86_26.PRG, transcribed line for line by tools/vfp_oracle.py",
        "table_a": [_round(r, A_MONEY) for r in a],
        "table_b": [_round(r, B_MONEY) for r in b],
        "diagnostics": diagnostics,
    }
    with open(args.out, "w") as f:
        json.dump(golden, f, indent=1, sort_keys=True)
        f.write("\n")
    print(f"qr86_26a: {len(a)} records")
    print(f"qr86_26b: {len(b)} records")
    for d in diagnostics:
        print(f"diagnostic: {d}")
    print(f"wrote {args.out}")


if __name__ == "__main__":
    main()
