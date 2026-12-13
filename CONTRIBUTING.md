# Contributing

Keep public interfaces and registration methods readable, with separate
declarations and expanded blocks.

Every service exposes its accessor as a C# 14 `IServiceProvider` extension
property. Resolve through `GetRequiredService<T>()` each time; never cache
resolved services globally.

Requires .NET 10 SDK; targets net10.0. The library is `IsAotCompatible`: do not
add reflection-based serializers or mappers.
