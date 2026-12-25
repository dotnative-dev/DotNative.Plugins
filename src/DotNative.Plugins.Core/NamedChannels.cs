using System.Text;

namespace DotNative.Plugins;

/// <summary>Named service channels shared by native plugins and C# callers.</summary>
public static class NamedChannels
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <exception cref="ArgumentException">The name is blank or contains an unpaired surrogate.</exception>
    public static ChannelId GetId(string name, uint version = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (version == 0)
            throw new ArgumentOutOfRangeException(nameof(version));
        uint id;
        try
        {
            id = ChannelIdentity.Hash(StrictUtf8.GetBytes($"{name}/v{version}"));
        }
        catch (EncoderFallbackException error)
        {
            throw new ArgumentException(
                "Channel name contains an unpaired UTF-16 surrogate.",
                nameof(name),
                error
            );
        }
        return id != 0
            ? new(id)
            : throw new ArgumentException(
                "Channel identity hashes to the reserved ID.",
                nameof(name)
            );
    }

    public static MethodChannel Get(
        this IPlatformChannels channels,
        string name,
        uint version = 1
    ) => channels.Get(GetId(name, version));
}
