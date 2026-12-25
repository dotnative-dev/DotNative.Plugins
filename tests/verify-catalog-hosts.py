"""Compile the entire shared catalog with each adapter, and verify the rc.7 source path."""
import json
import os
from pathlib import Path
import runpy
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
import zipfile

root = Path(__file__).resolve().parents[1]
projects = runpy.run_path(str(root / "scripts/pack-plugin.py"))["projects"]()
feed = Path(sys.argv[1]).resolve()
sdk = Path(sys.argv[2]).resolve()


def version(package):
    matches = []
    for archive in feed.glob(package + ".*.nupkg"):
        with zipfile.ZipFile(archive) as z:
            if package + ".nuspec" in z.namelist():
                xml = ET.fromstring(z.read(package + ".nuspec"))
                matches.append(xml.findtext(".//{*}metadata/{*}version"))
    if len(matches) != 1:
        raise ValueError(f"Expected one package for {package}, found {matches}")
    return matches[0]


with tempfile.TemporaryDirectory() as work:
    env = dict(os.environ, NUGET_PACKAGES=str(Path(work, "cache")),
               NUGET_HTTP_CACHE_PATH=str(Path(work, "http")), DOTNET_CLI_HOME=work)
    for host in ["Maui", "Avalonia", "Uno", "DotNative"]:
        app = Path(work, host)
        app.mkdir()
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
        props = ET.SubElement(project, "PropertyGroup")
        ET.SubElement(props, "TargetFramework").text = "net10.0"
        items = ET.SubElement(project, "ItemGroup")
        framework = host == "DotNative"
        if framework:
            ET.SubElement(props, "OutputType").text = "Exe"
            (app / "Program.cs").write_text((root / "tests/Catalog/Framework.cs").read_text())
            ET.SubElement(items, "PackageReference", Include="DotNative", Version="[0.1.0-rc.7]")
        else:
            ET.SubElement(items, "PackageReference", Include="DotNative.Plugins." + host,
                          Version="[0.1.0-preview.19]")
        for package, path, _ in projects.values():
            if framework:
                ET.SubElement(items, "ProjectReference", Include=str(path))
            else:
                ET.SubElement(items, "PackageReference", Include=package, Version=f"[{version(package)}]")
        ET.ElementTree(project).write(app / "Consumer.csproj")
        (app / "Consumer.cs").write_text("""using DotNative.Plugins;
using DotNative.Camera;
using DotNative.FilePicker;
using Microsoft.Extensions.DependencyInjection;
namespace CatalogVerification;
public static class PluginConsumer
{
    public static IServiceCollection Register(IServiceCollection services) =>
        services.AddCamera().AddFilePicker();
    public static IPlatformChannels Channels => PluginRuntime.Current.Channels;
}
""")
        subprocess.run(["dotnet", "build", "-c", "Release", "-m:4", "-v:q",
                        "--source", str(feed), "--source", str(sdk),
                        "--source", "https://api.nuget.org/v3/index.json",
                        f"-p:UseFrameworkChannels={str(framework).lower()}"],
                       env=env, cwd=app, check=True)
        libraries = {key.split("/")[0].lower() for key in
                     json.loads((app / "obj/project.assets.json").read_text())["libraries"]}
        if ("dotnative" in libraries) != framework or ("dotnative.plugins.core" in libraries) == framework:
            raise ValueError(f"Mixed or missing runtime in {host}")
        if missing := projects.keys() - libraries:
            raise ValueError(f"Missing plugins in {host}: {missing}")
        if framework:
            subprocess.run(["dotnet", "bin/Release/net10.0/Consumer.dll"], cwd=app,
                           env=env, check=True, timeout=30)
        print("PASS", host, len(projects), flush=True)
