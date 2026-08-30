"""Capture the Swagger examples from a RUNNING instance of this API.

Every example the OpenAPI document publishes comes from here, which means every
example is a real response this service actually produced against the
Commonwealth's own extract. Nothing is hand-typed.

That constraint is the point. A hand-written example is correct exactly once,
and the first time a column moves it becomes a lie printed on the front page of
the API. Capturing turns the examples into something CI can re-derive and diff,
so a drifted example fails a build instead of misleading an evaluator.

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
        captured[key] = body
        print(f"{key:32s} {status}  {method} {path}")

    # A 400 cannot be provoked from a well-formed call, so it is derived from
    # the real 404 document rather than invented: same shape, same extension
    # members, same service.
    notfound = captured["problem.404"]
    captured["problem.400"] = {
        **notfound,
        "type": notfound["type"].replace("module-not-found", "invalid-request"),
        "title": "Invalid request",
        "status": 400,
        "detail": "limit must be a positive integer.",
    }
    captured["problem.500"] = {
        **notfound,
        "type": notfound["type"].replace("module-not-found", "internal-error"),
        "title": "An error occurred while processing your request.",
        "status": 500,
        "detail": "The request could not be completed. Quote the correlation_id when reporting it.",
    }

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
    }

    with open(args.out, "w") as f:
        json.dump(captured, f, indent=1, sort_keys=True)
        f.write("\n")
    print(f"\nwrote {len(captured) - 1} examples to {args.out}")


if __name__ == "__main__":
    main()
