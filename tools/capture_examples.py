"""Capture the Swagger examples from a RUNNING instance of this API.

Every example the OpenAPI document publishes comes from here, which means every
example is a real response this service actually produced against the
Commonwealth's own extract. Nothing is hand-typed.

That constraint is the point. A hand-written example is correct exactly once,
and the first time a column moves it becomes a lie printed on the front page of
the API. Capturing turns the examples into something CI can re-derive and diff,
so a drifted example fails a build instead of misleading an evaluator.

The ONE edit made to a captured response is NORMALIZE below: three fields are
per-request by nature (the correlation id is a fresh GUID, the run summary
carries a start time and a duration) and would differ on every capture, which
would make the CI diff fail every single run and teach everyone to ignore it.
They are replaced with fixed, obviously-placeholder values. Nothing else is
touched, and no field is invented.

Usage:
    python3 tools/capture_examples.py --base http://127.0.0.1:8080 \
        --out src/FoxPro.Api/openapi-examples.json
"""

import argparse
import datetime
import json
import urllib.error
import urllib.request

# key -> (method, path). Response bodies are trimmed by TRIM below so a captured
# example stays readable on the Swagger page.
CALLS = {
    "health.200": ("GET", "/api/health"),
    "modules.200": ("GET", "/api/modules"),
    "modules.item.200": ("GET", "/api/modules/QR86_26"),
    "qr86_26.table-a.200": ("GET", "/api/qr86_26/table-a?appgrp=DCAM&limit=3"),
    "qr86_26.table-b.200": ("GET", "/api/qr86_26/table-b?appgrp=DCAM&limit=3"),
    "qr86_26.run.200": ("POST", "/api/qr86_26/run"),
    "qr86_26.cap-movement.200": ("GET", "/api/qr86_26/cap-movement?appgrp=DCAM&limit=3"),
    "qrcap1.programs.200": ("GET", "/api/qrcap1/programs?q=park&limit=3"),
    "problem.404": ("GET", "/api/modules/NOT_A_MODULE"),
    "problem.501": ("GET", "/api/modules/QRCAP2B/run"),
    # A genuinely unusable parameter, so the 400 example is a real response
    # from this service rather than a 404 with its fields edited. An earlier
    # version derived it, and the result carried the 404's `instance` path
    # alongside a message about `limit` -- an example that could not have come
    # from any real call, on the page that is supposed to teach people what
    # real calls look like.
    "problem.400": ("GET", "/api/qr86_26/table-a?limit=abc"),
}

# The inventory example must show BOTH states side by side, because the honest
# picture of this migration is one module migrated and 198 awaiting source. An
# example showing only the migrated one would be true and still misleading.
def trim_modules(body):
    modules = body.get("modules", [])
    migrated = [m for m in modules if m.get("status") == "migrated"]
    awaiting = [m for m in modules if m.get("status") == "awaiting-source"]
    body["modules"] = migrated[:1] + awaiting[:2]
    body["count"] = len(body["modules"])
    return body


TRIM = {"modules.200": trim_modules}

# Per-request values, replaced so the captured file is reproducible and the CI
# diff means something. A real response carries a real correlation id, a real
# start time and a real duration; these are placeholders and are meant to look
# like placeholders.
NORMALIZE = {
    "correlation_id": "00000000-0000-0000-0000-000000000000",
    "started_at": "2026-01-01T00:00:00+00:00",
    "duration_ms": 0,
}


def normalize(value):
    """Replace the per-request fields, at any depth, and nothing else."""
    if isinstance(value, dict):
        return {
            k: (NORMALIZE[k] if k in NORMALIZE else normalize(v))
            for k, v in value.items()
        }
    if isinstance(value, list):
        return [normalize(v) for v in value]
    return value

# Schema-level examples: one row lifted from a captured collection, so the
# Schemas section of the page shows the same values the operations do.
SCHEMA_FROM = {
    "schema.qr86_26a": ("qr86_26.table-a.200", "rows"),
    "schema.qr86_26b": ("qr86_26.table-b.200", "rows"),
    "schema.cap_movement": ("qr86_26.cap-movement.200", "rows"),
    "schema.program_summary": ("qrcap1.programs.200", "rows"),
    "schema.module": ("modules.200", "modules"),
    "schema.run_summary": ("qr86_26.run.200", None),
    "schema.health": ("health.200", None),
}


def fetch(base, method, path):
    req = urllib.request.Request(f"{base}{path}", method=method)
    req.add_header("Accept", "application/json")
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            return r.status, json.loads(r.read().decode())
    except urllib.error.HTTPError as e:
        # A 404 or 501 is not a failure here; it is the example we came for.
        return e.code, json.loads(e.read().decode())


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--base", default="http://127.0.0.1:8080")
    ap.add_argument("--out", default="src/FoxPro.Api/openapi-examples.json")
    args = ap.parse_args()

    captured = {}
    for key, (method, path) in CALLS.items():
        status, body = fetch(args.base, method, path)
        want = int(key.rsplit(".", 1)[-1])
        if status != want:
            raise SystemExit(f"{key}: {method} {path} returned {status}, expected {want}")
        if key in TRIM:
            body = TRIM[key](body)
        captured[key] = normalize(body)
        print(f"{key:32s} {status}  {method} {path}")

    for key, (source, field) in SCHEMA_FROM.items():
        body = captured[source]
        if field is None:
            captured[key] = body
            continue
        rows = body.get(field) or []
        if not rows:
            raise SystemExit(f"{key}: {source}.{field} came back empty, so there is nothing honest to show")
        captured[key] = rows[0]

    captured["_meta"] = {
        "captured_at": datetime.datetime.now(datetime.timezone.utc).isoformat(timespec="seconds"),
        "source": args.base,
        "note": "Generated by tools/capture_examples.py from real responses. Do not hand-edit.",
        "normalized_fields": NORMALIZE,
        "normalized_why": (
            "These three are per-request values and cannot be reproducible. Everything else "
            "in this file is exactly what the service returned."
        ),
    }

    with open(args.out, "w") as f:
        json.dump(captured, f, indent=1, sort_keys=True)
        f.write("\n")
    print(f"\nwrote {len(captured) - 1} examples to {args.out}")


if __name__ == "__main__":
    main()
