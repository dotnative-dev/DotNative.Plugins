#if SHARED_PLUGIN_SDK
namespace DotNative.Geolocator;

public enum ApplicationActivity { Active, Background, Stopping }

/// <summary>Report the owning window's foreground transitions to cancel location requests.</summary>
public interface IApplicationLifecycle
{
    ApplicationActivity Activity { get; }
    event Action<ApplicationActivity>? Changed;
}

public sealed class LocationLifecycle : IApplicationLifecycle
{
    public ApplicationActivity Activity { get; private set; } = ApplicationActivity.Background;
    public event Action<ApplicationActivity>? Changed;

    public void Move(ApplicationActivity activity)
    {
        if (!Enum.IsDefined(activity))
            throw new ArgumentOutOfRangeException(nameof(activity));
        if (Activity == activity || Activity == ApplicationActivity.Stopping)
            return;
        Activity = activity;
        Changed?.Invoke(activity);
    }
}
#endif
