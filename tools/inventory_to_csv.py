"""Convert the RFQ's inventory spreadsheet into the CSV the API embeds.

inventory.xlsx is what A&F attached: 199 rows of NAME (the functional grouping)
and PRGNAME (the FoxPro program), and nothing else. No source, no descriptions,
no schemas. That absence is the single most important fact about this migration,
and it is why the generated CSV drives the API's honest status rather than a
hand-maintained list somebody could quietly pad.

Reads the sheet with the standard library only, so no environment setup stands
between a new inventory from A&F and a rebuilt API.

    python3 tools/inventory_to_csv.py --xlsx inventory.xlsx --out data/module-inventory.csv
"""

import argparse
import csv
import xml.etree.ElementTree as ET
import zipfile

NS = "{http://schemas.openxmlformats.org/spreadsheetml/2006/main}"


def read_sheet(xlsx):
    z = zipfile.ZipFile(xlsx)
    shared = [
        "".join(t.text or "" for t in si.iter(NS + "t"))
        for si in ET.fromstring(z.read("xl/sharedStrings.xml")).findall(NS + "si")
    ]
    sheet = ET.fromstring(z.read("xl/worksheets/sheet1.xml"))
    rows = []
    for row in sheet.find(NS + "sheetData"):
        values = []
        for cell in row:
            v = cell.find(NS + "v")
            if v is None:
                values.append("")
            elif cell.get("t") == "s":
                values.append(shared[int(v.text)])
            else:
                values.append(v.text)
        rows.append(values)
    return rows


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--xlsx", required=True)
    ap.add_argument("--out", default="data/module-inventory.csv")
    args = ap.parse_args()

    rows = read_sheet(args.xlsx)
    header, body = rows[0], [r for r in rows[1:] if len(r) >= 2 and r[1].strip()]
    if [h.strip().upper() for h in header[:2]] != ["NAME", "PRGNAME"]:
        raise SystemExit(f"unexpected header {header[:2]}; expected NAME, PRGNAME")

    with open(args.out, "w", newline="") as f:
        w = csv.writer(f)
        w.writerow(["name", "prgname"])
        for name, prg in ((r[0].strip(), r[1].strip()) for r in body):
            w.writerow([name, prg])

    print(f"{len(body)} modules -> {args.out}")


if __name__ == "__main__":
    main()
