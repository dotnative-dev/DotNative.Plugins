#!/usr/bin/env bash
# Check the framework target, package contents and NuGet advisories.
set -euo pipefail
cd "$(dirname "$0")/.."
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
dotnet pack DotNative.AppTrackingTransparency.csproj -c Release -o "$out" -p:NuGetAuditMode=all -warnaserror:NU1901,NU1902,NU1903,NU1904 "$@"
python3 - "$out" <<'PY'
import pathlib,sys,zipfile
package, = pathlib.Path(sys.argv[1]).glob("*.nupkg")
with zipfile.ZipFile(package) as z:
    assemblies = [f for f in z.namelist() if f.startswith("lib/") and f.endswith(".dll")]
    if assemblies != ["lib/net10.0/DotNative.AppTrackingTransparency.dll"]:
        raise SystemExit(f"Unexpected library assets: {assemblies}")
    if 'dotnative/plugin.json' not in z.namelist():
        raise SystemExit("Missing DotNative plugin manifest")
    import hashlib
    lock = z.read("dotnative/contracts.lock")
    if lock != pathlib.Path("dotnative/contracts.lock").read_bytes():
        raise SystemExit("Stale contract lock")
    files = [line.split() for line in lock.decode().splitlines() if line.startswith("file ")]
    if not files:
        raise SystemExit("Missing generated bindings")
    for _, name, digest in files:
        if "sha256:" + hashlib.sha256(z.read(name)).hexdigest() != digest:
            raise SystemExit(f"Stale binding: {name}")
print("PASS", package.name, assemblies)
PY
