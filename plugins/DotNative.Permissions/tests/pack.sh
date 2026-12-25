#!/usr/bin/env bash
# Check the shared SDK target, package contents and NuGet advisories.
set -euo pipefail
cd "$(dirname "$0")/.."
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
dotnet pack DotNative.Permissions.csproj -c Release -o "$out" -p:NuGetAuditMode=all -warnaserror:NU1901,NU1902,NU1903,NU1904 "$@"
python3 - "$out" <<'PY'
import pathlib,sys,zipfile
package, = pathlib.Path(sys.argv[1]).glob("*.nupkg")
with zipfile.ZipFile(package) as z:
    assemblies = [f for f in z.namelist() if f.startswith("lib/") and f.endswith(".dll")]
    if assemblies != ["lib/net10.0/DotNative.Permissions.dll"]:
        raise SystemExit(f"Unexpected library assets: {assemblies}")
    if 'dotnative/plugin.json' not in z.namelist():
        raise SystemExit("Missing DotNative plugin manifest")
    from xml.etree import ElementTree
    spec, = [f for f in z.namelist() if f.endswith(".nuspec")]
    dependencies = {item.attrib["id"] for item in ElementTree.fromstring(z.read(spec)).iterfind(".//{*}dependency")}
    if "DotNative" in dependencies or not {"DotNative.Plugins.Core", "DotNative.Plugins.Build"} <= dependencies:
        raise SystemExit(f"Expected shared SDK dependencies, got {dependencies}")
    # Check the serialized AssemblyMetadata string pair in the packaged assembly.
    payload = z.read(assemblies[0])
    for key, value in [('DotNative.IosFramework', 'AVFoundation'), ('DotNative.IosFramework', 'UserNotifications'), ('DotNative.IosFramework', 'CoreLocation')]:
        pair = b"".join(bytes([len(part)]) + part.encode("ascii") for part in (key, value))
        if b"\x01\x00" + pair + b"\x00\x00" not in payload:
            raise SystemExit(f"Missing declaration {key} = {value}")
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
