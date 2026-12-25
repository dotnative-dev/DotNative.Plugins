using DotNative.Plugins;

namespace DotNative.Generated;

// Use a synchronous member only for immediate, bounded lookups.
// I/O and operations that wait for the user should return Task<T>.
[NativeChannel("dotnative.plugins.pluginchannel", Version = 1)]
internal interface IPPluginNativeSymbolInfo
{
    string Read();
}
