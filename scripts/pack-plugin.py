#!/usr/bin/env python3
"""Pack one first-party plugin or list the independent package entry points."""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
REPOSITORY = "https://github.com/dotnative-dev/DotNative.Plugins"


def projects():
    result = {}
    for directory in sorted((ROOT / "plugins").glob("DotNative.*")):
        for pattern in ("*.csproj", f"src/{directory.name}/*.csproj"):
            for project in directory.glob(pattern):
                xml = ET.parse(project)
                package = xml.findtext(".//PackageId") or project.stem
                if package.lower() in result:
                    raise ValueError(f"Duplicate NuGet package ID: {package}")
                standalone = xml.find(".//Import[@Project='../SharedPlugin.props']") is not None
                if not standalone and package not in {"DotNative.Hive", "DotNative.Localization"}:
                    raise ValueError(f"{project} must import ../SharedPlugin.props")
                if xml.find(".//PackageReference[@Include='DotNative']") is not None:
                    raise ValueError(f"Framework references belong only in SharedPlugin.props: {project}")
                result[package.lower()] = (package, project, standalone)
    return result


def pack(project, output, *options):
    subprocess.run([os.getenv("DOTNET") or "dotnet", "pack", str(project), "-c", "Release",
                    "-o", str(output), *options], cwd=ROOT, check=True)


def verify(path, package, project, standalone):
    with zipfile.ZipFile(path) as z:
        nuspec, = [n for n in z.namelist() if n.endswith(".nuspec")]
        metadata = ET.fromstring(z.read(nuspec)).find("{*}metadata")
        if metadata.findtext("{*}id") != package or z.testzip():
            raise ValueError(f"Invalid package: {path}")
        if metadata.find("{*}repository").get("url") != REPOSITORY:
            raise ValueError(f"Incorrect source repository in {package}")
        required = {"README.md", f"lib/net10.0/{project.stem}.dll"}
        if (project.parent / "buildTransitive").is_dir() or package == "DotNative.Localization":
            required.add(f"buildTransitive/{package}.targets")
        if (project.parent / "dotnative/contracts.lock").exists():
            required.add("dotnative/contracts.lock")
        if package not in {"DotNative.Localization", "DotNative.Firebase.RemoteConfig"}:
            if json.loads(z.read("dotnative/plugin.json").decode("utf-8-sig"))["id"] != package:
                raise ValueError(f"Wrong plugin manifest identity for {package}")
        missing = required.difference(z.namelist())
        if missing:
            raise ValueError(f"{package} missing {sorted(missing)}")
        dependencies = {d.get("id") for d in metadata.findall(".//{*}dependency")}
        if (project.parent / "Platform").is_dir() and "DotNative.Plugins.Build" not in dependencies:
            raise ValueError(f"Missing native build integration in {package}")
        if "DotNative" in dependencies or standalone != ("DotNative.Plugins.Core" in dependencies):
            raise ValueError(f"Unexpected channel dependencies in {package}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", nargs="?")
    parser.add_argument("--list", action="store_true")
    parser.add_argument("--version", help="Override this package's version only")
    parser.add_argument("--output", type=Path, default=ROOT / "artifacts/plugins")
    parser.add_argument("--sdk-feed", type=Path, help="Existing standalone SDK feed")
    args = parser.parse_args()
    entries = projects()
    if args.list:
        for package, project, standalone in entries.values():
            print(package, project.relative_to(ROOT), "shared" if standalone else "portable")
        return
    if not args.package or args.package.lower() not in entries:
        parser.error("Choose one package ID from --list")
    if args.version and not re.fullmatch(r"\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?", args.version):
        parser.error("Use a three-part version with an optional prerelease suffix")
    package, project, standalone = entries[args.package.lower()]
    with tempfile.TemporaryDirectory() as temp:
        options = ["-p:DotNativeSourceRoot=", "-p:UseFrameworkChannels=false"]
        if standalone:
            feed = args.sdk_feed.resolve() if args.sdk_feed else Path(temp, "sdk")
            if not args.sdk_feed:
                for dependency in ("src/DotNative.Plugins.Core", "packaging/DotNative.Plugins.Build"):
                    pack(ROOT / dependency, feed)
            options.append(f"-p:RestoreAdditionalProjectSources={feed}")
        if args.version:
            options.extend([f"-p:CatalogPackProject={project.stem}", f"-p:CatalogPackVersion={args.version}"])
        pack(project, Path(temp), *options)
        artifact, = Path(temp).glob("*.nupkg")
        verify(artifact, package, project, standalone)
        args.output.mkdir(parents=True, exist_ok=True)
        print(shutil.copy2(artifact, args.output))


if __name__ == "__main__":
    main()
