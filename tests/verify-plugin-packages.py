"""Build independent consumers outside this checkout using an empty package cache."""
from concurrent.futures import ThreadPoolExecutor
import hashlib
import os
from pathlib import Path
import runpy
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
import zipfile

root = Path(__file__).resolve().parents[1]
entries = runpy.run_path(str(root / "scripts/pack-plugin.py"))["projects"]()
feed, sdk = [Path(p).resolve() for p in sys.argv[1:]]
packages = {}
for artifact in feed.glob("*.nupkg"):
    with zipfile.ZipFile(artifact) as archive:
        spec, = [p for p in archive.namelist() if p.endswith(".nuspec")]
        meta = ET.fromstring(archive.read(spec)).find("{*}metadata")
        key = meta.findtext("{*}id").lower()
        if key in packages:
            raise ValueError(f"Multiple versions in feed for {key}")
        packages[key] = (meta.findtext("{*}version"), artifact)
if packages.keys() != entries.keys():
    raise ValueError(f"Unexpected or missing packages: {packages.keys() ^ entries.keys()}")


def build(key):
    version, artifact = packages[key]
    directory = temp / key
    directory.mkdir()
    (directory / "Consumer.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><PackageReference Include="{key}" Version="[{version}]" /></ItemGroup>
</Project>""")
    (directory / "Consumer.cs").write_text("public class Consumer {}")
    subprocess.run(["dotnet", "build", "-c", "Release", "--source", str(feed),
                    "--source", str(sdk), "--source", "https://api.nuget.org/v3/index.json",
                    "-v:q"], cwd=directory, env=env, check=True)
    cached = temp / "cache" / key / version.lower() / artifact.name.lower()
    if hashlib.sha256(cached.read_bytes()).digest() != hashlib.sha256(artifact.read_bytes()).digest():
        raise ValueError(f"Wrong package restored for {key}")
    print("PASS", key, flush=True)


with tempfile.TemporaryDirectory() as work:
    temp = Path(work)
    env = dict(os.environ, NUGET_PACKAGES=str(temp / "cache"), DOTNET_CLI_HOME=str(temp),
               NUGET_HTTP_CACHE_PATH=str(temp / "http"), DOTNET_NOLOGO="1")
    with ThreadPoolExecutor(max_workers=4) as pool:
        list(pool.map(build, packages))
