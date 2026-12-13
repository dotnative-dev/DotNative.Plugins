# Contributing

Keep public interfaces, registration methods and rasterizer stages readable with
separate declarations, expanded blocks and consistent indentation.

Every DI plugin exposes its service accessor as a C# 14 `IServiceProvider`
extension property. Resolve through `GetRequiredService<T>()` each time.

Requires .NET 10 SDK; targets net10.0.

The project owns plugin metadata. `build/PluginAuthoring.targets` generates the
NuGet plugin manifest during packing. This plugin is managed: it has no native
registration entry.
