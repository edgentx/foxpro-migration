"""Tests for the command line tools, run the way the README says to run them.

    python3 -m unittest discover -s tests/tools
"""

import pathlib
import sqlite3
import struct
import subprocess
import sys
import tempfile
import unittest

ROOT = pathlib.Path(__file__).resolve().parent.parent.parent


def tool(name, *args):
    return subprocess.run(
        [sys.executable, str(ROOT / "tools" / name), *map(str, args)],
        capture_output=True, text=True, check=False,
    )


def write_dbf(path, fields, records):
    """A minimal DBF. fields: (name, type, width, decimals); records: (deleted, values)."""
    width = 1 + sum(f[2] for f in fields)
    header = struct.pack("<BBBBIHH20x", 0x30, 26, 1, 1, len(records), 32 + 32 * len(fields) + 1, width)
    for name, kind, length, decimals in fields:
        header += struct.pack("<11sc4xBB14x", name.encode("ascii"), kind.encode("ascii"), length, decimals)
    body = b"".join(
        (b"*" if deleted else b" ") + b"".join(v.encode("latin-1") for v in values)
        for deleted, values in records
    )
    path.write_bytes(header + b"\r" + body + b"\x1a")


class Loader(unittest.TestCase):
    def test_it_loads_the_named_files_and_skips_deleted_records(self):
        with tempfile.TemporaryDirectory() as folder:
            dbf, db = pathlib.Path(folder, "SAMPLE.DBF"), pathlib.Path(folder, "out.db")
            write_dbf(
                dbf,
                [("GRP", "C", 4, 0), ("AMT", "N", 12, 2), ("LVL", "N", 1, 0), ("ACCEPT", "D", 8, 0)],
                [
                    (False, ["DCAM", "   123456.78", "1", "20250627"]),
                    (True, ["GONE", "        1.00", "1", "20250627"]),
                    (False, ["    ", "            ", " ", "        "]),
                ],
            )

            run = tool("loader.py", "--db", db, dbf)

            self.assertEqual(run.returncode, 0, run.stderr)
            conn = sqlite3.connect(db)
            rows = conn.execute("SELECT * FROM sample ORDER BY rowid").fetchall()
            conn.close()
            self.assertEqual(rows, [("DCAM", 123456.78, 1, "2025-06-27"), ("", None, None, None)])


class Generator(unittest.TestCase):
    def test_list_prints_every_module_still_awaiting_source(self):
        run = tool("generate_module.py", "--list")

        self.assertEqual(run.returncode, 0, run.stderr)
        names = [line.split()[0] for line in run.stdout.splitlines()]
        self.assertEqual(len(names), 198)
        self.assertIn("QRCAP2B", names)
        self.assertNotIn("QR86_26", names)

    def test_a_module_or_list_is_required(self):
        self.assertEqual(tool("generate_module.py").returncode, 2)


class Oracle(unittest.TestCase):
    def test_it_reproduces_the_committed_golden_byte_for_byte(self):
        golden = ROOT / "tests" / "FoxPro.Domain.Tests" / "golden" / "qr86_26.golden.json"
        with tempfile.TemporaryDirectory() as folder:
            out = pathlib.Path(folder, "golden.json")
            run = tool("vfp_oracle.py", "--db", ROOT / "data" / "ma.db", "--out", out)
            self.assertEqual(run.returncode, 0, run.stderr)
            self.assertEqual(out.read_bytes(), golden.read_bytes())


if __name__ == "__main__":
    unittest.main()
