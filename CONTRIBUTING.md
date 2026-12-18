# Contributing

Keep public interfaces, registration methods and native handlers readable with
separate declarations, expanded blocks and consistent indentation.

Target only `net10.0` with the .NET 10 SDK and C# 14. Resolve the dependency
through an `IServiceProvider` extension property on each access to preserve
the registered DI lifetime. Run `dotnet pack -c Release` and check that the
package contains only the .NET 10 assembly under `lib/`.

The project owns plugin metadata. `build/PluginAuthoring.targets` generates the
NuGet plugin manifest during packing; do not maintain a second JSON manifest.
The build helpers are authoring inputs and are not imported into consumers.
Native `buildTransitive` rules are packaged to link and register platform code
in applications, including through transitive package references.

Format C# and project XML with CSharpier, Swift with `swift-format`, Kotlin with
`ktfmt --kotlinlang-style`, and C/C++ with `clang-format`. Follow `.editorconfig`.
