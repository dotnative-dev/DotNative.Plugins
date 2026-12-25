#!/usr/bin/env bash
# Check the framework target, package contents and NuGet advisories.
set -euo pipefail
cd "$(dirname "$0")/.."
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
dotnet pack DotNative.SecureStorage.csproj -c Release -o "$out" -p:NuGetAuditMode=all -warnaserror:NU1901,NU1902,NU1903,NU1904 "$@"
python3 - "$out" <<'PY'
import pathlib,sys,zipfile
package, = pathlib.Path(sys.argv[1]).glob("*.nupkg")
with zipfile.ZipFile(package) as z:
    assemblies = [f for f in z.namelist() if f.startswith("lib/") and f.endswith(".dll")]
    if assemblies != ["lib/net10.0/DotNative.SecureStorage.dll"]:
        raise SystemExit(f"Unexpected library assets: {assemblies}")
    if 'dotnative/plugin.json' not in z.namelist():
        raise SystemExit("Missing DotNative plugin manifest")
    from xml.etree import ElementTree
    spec, = [f for f in z.namelist() if f.endswith(".nuspec")]
    dependencies = {item.attrib["id"] for item in ElementTree.fromstring(z.read(spec)).iterfind(".//{*}dependency")}
    if "DotNative" not in dependencies or "DotNative.Plugins.Core" in dependencies:
        raise SystemExit(f"Expected framework dependencies, got {dependencies}")
    from xml.etree import ElementTree
    spec, = [f for f in z.namelist() if f.endswith(".nuspec")]
    dependencies = {item.attrib["id"] for item in ElementTree.fromstring(z.read(spec)).iterfind(".//{*}dependency")}
    if "DotNative" not in dependencies or "DotNative.Plugins.Core" in dependencies:
        raise SystemExit(f"Expected framework dependencies, got {dependencies}")
    # Check the serialized AssemblyMetadata string pair in the packaged assembly.
    payload = z.read(assemblies[0])
    for key, value in [('DotNative.IosFramework', 'Security')]:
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

# Optional standalone SDK feed for the host-separation check.
if [[ -n "${DOTNATIVE_STANDALONE_FEED:-}" ]]; then
    dotnet pack Standalone/DotNative.SecureStorage.csproj -c Release -o "$out/sdk" \
        -p:RestoreAdditionalProjectSources="$DOTNATIVE_STANDALONE_FEED"
    python3 - "$out/sdk" <<'PY'
from pathlib import Path
import json, sys, zipfile
from xml.etree import ElementTree
package, = Path(sys.argv[1]).glob("*.nupkg")
with zipfile.ZipFile(package) as z:
    name = "DotNative.SecureStorage.Standalone"
    spec = ElementTree.fromstring(z.read(name + ".nuspec"))
    assert spec.findtext(".//{*}id") == name
    assert json.loads(z.read("dotnative/plugin.json").decode("utf-8-sig"))["id"] == name
    assert "buildTransitive/" + name + ".targets" in z.namelist()
    assert "DotNative.Plugins.Core" in {d.attrib["id"] for d in spec.iterfind(".//{*}dependency")}
print("PASS distinct host identity", package.name)
PY
fi
