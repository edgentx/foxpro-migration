"""Fail when any NuGet package in the solution has a published advisory.

`dotnet list package --vulnerable` exits 0 whether or not it finds anything, so
on its own it cannot gate a build. This reads its JSON report and exits 1 when
there is a finding, direct or transitive.

    dotnet restore FoxPro.sln
    python3 tools/check_vulnerable_packages.py
"""

import json
import pathlib
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent


def findings(report):
    """Every (project, package, version, severity, advisory) in the report."""
    for project in report.get("projects", []):
        for framework in project.get("frameworks", []):
            for package in framework.get("topLevelPackages", []) + framework.get("transitivePackages", []):
                for v in package.get("vulnerabilities", []):
                    yield (
                        pathlib.PurePath(project["path"]).name, package["id"],
                        package["resolvedVersion"], v["severity"], v["advisoryurl"],
                    )


def main():
    run = subprocess.run(
        ["dotnet", "list", str(ROOT / "FoxPro.sln"), "package",
         "--vulnerable", "--include-transitive", "--format", "json"],
        capture_output=True, text=True, check=False,
    )
    if run.returncode != 0:
        raise SystemExit(f"dotnet list package failed:\n{run.stdout}{run.stderr}")

    report = json.loads(run.stdout)

    # A source that could not be reached reports no advisories either. That is
    # not a clean result, so any problem the tool reports fails the check.
    if report.get("problems"):
        raise SystemExit(f"the report is incomplete: {json.dumps(report['problems'], indent=1)}")
    if not report.get("projects"):
        raise SystemExit("the report names no projects, so nothing was checked")

    found = sorted(set(findings(report)))
    for row in found:
        print("  ".join(row))
    print(f"{len(report['projects'])} projects checked, {len(found)} vulnerable packages")
    sys.exit(1 if found else 0)


if __name__ == "__main__":
    main()
