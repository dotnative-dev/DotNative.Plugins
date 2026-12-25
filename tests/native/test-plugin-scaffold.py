"""Run a newly scaffolded native plugin through ProjectReference and a packed NuGet.

Uses the local SDK feed; on macOS runs the real Swift implementation. No UI renderer.
"""
import argparse
import json
import os
from pathlib import Path
import subprocess
import tempfile
import zipfile
import xml.etree.ElementTree as ET

parser = argparse.ArgumentParser()
parser.add_argument("--template", action="store_true", help="Use dotnet new and the pinned local contract generator")
parser.add_argument("--packages", type=Path, help="Use a downloaded release feed")
args = parser.parse_args()
args.template = True  # Public repository always uses dotnet new.

root = Path(__file__).resolve().parents[2]
feed = args.packages.resolve() if args.packages else root / "artifacts/standalone-plugins/packages"
env = dict(os.environ, DOTNET_ROLL_FORWARD="Major")


def run(*args, cwd=root, reject=None):
    result = subprocess.run(list(map(str, args)), cwd=cwd, env=env, text=True,
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=300)
    print(result.stdout, end="")
    if reject is not None:
        assert result.returncode != 0 and reject in result.stdout, result.stdout
    else:
        result.check_returncode()
    return result.stdout


with tempfile.TemporaryDirectory(prefix="dotnative-scaffold-") as directory:
    work = Path(directory).resolve()  # Avoid mixed /tmp and /private/tmp restore graph identities.
    config = ET.Element("configuration")
    settings = ET.SubElement(config, "config")
    ET.SubElement(settings, "add", key="globalPackagesFolder", value=str(work / "package-cache"))
    sources = ET.SubElement(config, "packageSources")
    ET.SubElement(sources, "clear")
    ET.SubElement(sources, "add", key="sdk", value=str(feed))
    ET.SubElement(sources, "add", key="test", value=str(work / "packages"))
    ET.SubElement(sources, "add", key="nuget", value="https://api.nuget.org/v3/index.json")
    (work / "packages").mkdir()
    ET.ElementTree(config).write(work / "NuGet.Config")
    plugin = work / "Acme.Sample"
    if args.template:
        hive = work / "template-hive"
        run("dotnet", "new", "install", feed / "DotNative.Plugins.Templates.0.1.0-preview.19.nupkg",
            "--debug:custom-hive", hive)
        run("dotnet", "new", "dotnative-plugin", "-n", "Acme.Sample", "-o", plugin,
            "--debug:custom-hive", hive)
        assert not (plugin / "dotnative.local.props").exists()
    project = plugin / "Acme.Sample.csproj"
    lock = plugin / "dotnative/contracts.lock"
    assert not lock.exists()
    run("dotnet", "build", project, reject="Generate bindings")
    run("dotnet", "tool", "restore", cwd=plugin)

    def generate(*options, reject=None):
        run("dotnet", "tool", "run", "dotnative", "--", "plugin", "generate",
            "--project", ".", *options, cwd=plugin, reject=reject)

    generate()
    generate("--check")
    bindings = {f"Platform/{platform}/Acme.Sample.Contracts.g.{extension}"
                for platform, extension in [("Mac", "swift"), ("iOS", "swift"), ("Android", "kt"),
                                            ("Windows", "hpp"), ("Linux", "hpp")]}
    assert "contract dotnative.plugins.acme.sample v1 " in lock.read_text()
    assert {line.split()[1] for line in lock.read_text().splitlines() if line.startswith("file ")} == bindings
    stale = plugin / sorted(bindings)[0]
    stale.write_text(stale.read_text() + "// manual edit")
    generate("--check", reject="stale")
    generate()
    generate("--check")

    contract = plugin / "NativeContract.cs"
    original = contract.read_text()
    contract.write_text(original.replace("Version = 1", "Version = 2"))
    run("dotnet", "build", project, reject="DNCH100")
    contract.write_text(original)

    def runtime_dependencies(framework):
        result = run("dotnet", "msbuild", project, "-getItem:PackageReference",
                     f"-p:UseFrameworkChannels={framework}")
        return {item["Identity"] for item in json.loads(result)["Items"]["PackageReference"]}
    shared = runtime_dependencies("false")
    assert "DotNative" not in shared
    assert {"DotNative.Plugins.Core", "DotNative.Plugins.Build"} <= shared
    assert runtime_dependencies("true") == {"DotNative"}
    run("dotnet", "build", project, "-p:UseFrameworkChannels=true")
    app = plugin / "example-standalone/Standalone.csproj"
    entry = app.parent / "Program.cs"
    source = entry.read_text()
    source = source.replace("// A console host", '''using (var implementation = PluginImplementations.Register<INativeService>(() => new FixtureService()))
{
    if (await NativeApi.ReadAsync() != "application partial backend")
        throw new Exception("Generated static API did not use the application implementation");
}
Console.WriteLine("PASS generated API: application partial backend without DI or native host");

// A console host''')
    entry.write_text(source + "\nsealed partial class FixtureService : INativeService { }\n")
    (app.parent / "FixtureService.Platform.cs").write_text('''sealed partial class FixtureService
{
    public Task<string> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult("application partial backend");
    }
}
''')
    result = run("dotnet", "run", "--project", app)
    assert "PASS generated API: application partial backend" in result
    assert "macOS: Version" in result if os.uname().sysname == "Darwin" else ": " in result
    for rid, platform, expected in [("", "android", ".kt"), ("maccatalyst-arm64", "maccatalyst", ".swift")]:
        result = run("dotnet", "msbuild", app, "-t:CollectDotNativeProjectPlugins",
                     f"-p:RuntimeIdentifier={rid}", f"-p:TargetPlatformIdentifier={platform}",
                     "-getItem:DotNativeNativeSource,DotNativePluginEntry")
        items = json.loads(result)["Items"]
        assert len(items["DotNativePluginEntry"]) == 1
        assert items["DotNativeNativeSource"][0]["Identity"].endswith(expected)
    run("dotnet", "pack", project, "-c", "Release", "-o", work / "packages", "-p:PackageVersion=1.0.0-scaffoldtest")
    with zipfile.ZipFile(work / "packages/Acme.Sample.1.0.0-scaffoldtest.nupkg") as package:
        assert bindings <= set(package.namelist())
        assert package.read("dotnative/contracts.lock") == lock.read_bytes()
        assert not any(name.endswith(("dotnet-tools.json", "Generator.dll")) for name in package.namelist())
        spec = ET.fromstring(package.read("Acme.Sample.nuspec"))
        dependencies = {node.attrib["id"] for node in spec.iterfind(".//{*}dependency")}
        assert {"DotNative.Plugins.Core", "DotNative.Plugins.Build"} <= dependencies
        assert not {"DotNative", "DotNative.Cli"} & dependencies
    tree = ET.parse(app)
    for group in tree.getroot().findall("ItemGroup"):
        for item in list(group):
            if item.tag == "ProjectReference":
                group.remove(item)
                ET.SubElement(group, "PackageReference", Include="Acme.Sample", Version="1.0.0-scaffoldtest")
    tree.write(app)
    run("dotnet", "clean", app, "-v:q")
    result = run("dotnet", "run", "--project", app)
    assert "macOS: Version" in result if os.uname().sysname == "Darwin" else ": " in result
    print("PASS generated plugin: ProjectReference and NuGet both execute native implementation")
