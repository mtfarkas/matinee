using Tmds.DBus.Protocol;

namespace Matinee.App.Platform.Linux;

/// <summary>Something that can keep the screen from blanking until the returned hold is disposed.</summary>
public interface IInhibitor
{
    Task<IAsyncDisposable> InhibitAsync(string reason);
}

/// <summary>
/// Keeps the screen awake while a video plays. <see cref="Set"/> is called on the UI thread; the D-Bus work runs in
/// order on one chain, so a quick on/off ends released. A failure (no portal, no session bus) is logged and playback
/// goes on.
/// </summary>
public sealed class LinuxKeepAwake(IInhibitor inhibitor, Action<Exception> log) : IKeepAwake
{
    private const string Reason = "Playing a video";
    private bool _awake;
    private IAsyncDisposable? _hold;
    private Task _chain = Task.CompletedTask;

    /// <summary>Completes when the work queued so far is done (tests await it).</summary>
    internal Task Idle => _chain;

    public void Set(bool awake)
    {
        if (awake == _awake) return;
        _awake = awake;
        _chain = _chain.ContinueWith(_ => awake ? AcquireAsync() : ReleaseAsync(), TaskScheduler.Default).Unwrap();
    }

    private async Task AcquireAsync()
    {
        try
        {
            _hold = await inhibitor.InhibitAsync(Reason);
        }
        catch (Exception e)
        {
            log(e);
        }
    }

    private async Task ReleaseAsync()
    {
        if (_hold is not { } hold) return;
        _hold = null;
        try
        {
            await hold.DisposeAsync();
        }
        catch (Exception e)
        {
            log(e);
        }
    }

    /// <summary>The real one: the Inhibit portal, falling back to the ScreenSaver interface, on one shared session bus
    /// connection (a ScreenSaver inhibit lasts as long as its connection).</summary>
    public static LinuxKeepAwake ForSession(Action<Exception> log)
    {
        var connection = new Lazy<Task<DBusConnection>>(() => DBusCall.ConnectAsync(null));
        return new LinuxKeepAwake(new FallbackInhibitor(new PortalInhibitor(connection), new ScreenSaverInhibitor(connection)), log);
    }
}

/// <summary>Tries <paramref name="primary"/>, then <paramref name="secondary"/>.</summary>
public sealed class FallbackInhibitor(IInhibitor primary, IInhibitor secondary) : IInhibitor
{
    public async Task<IAsyncDisposable> InhibitAsync(string reason)
    {
        try
        {
            return await primary.InhibitAsync(reason);
        }
        catch (Exception)
        {
            return await secondary.InhibitAsync(reason);
        }
    }
}

/// <summary>org.freedesktop.portal.Inhibit (works inside and outside a Flatpak): idle inhibit until the request is closed.</summary>
internal sealed class PortalInhibitor(Lazy<Task<DBusConnection>> connection) : IInhibitor
{
    private const string Portal = "org.freedesktop.portal.Desktop";
    private const uint Idle = 8;

    public async Task<IAsyncDisposable> InhibitAsync(string reason)
    {
        var bus = await connection.Value;
        var request = await DBusCall.CallAsync(bus, Portal, "/org/freedesktop/portal/desktop", "org.freedesktop.portal.Inhibit",
            "Inhibit", "sua{sv}",
            (ref MessageWriter w) =>
            {
                w.WriteString(""); // no parent window
                w.WriteUInt32(Idle);
                var options = w.WriteDictionaryStart();
                w.WriteDictionaryEntryStart();
                w.WriteString("reason");
                w.WriteVariantString(reason);
                w.WriteDictionaryEnd(options);
            },
            (m, _) => m.GetBodyReader().ReadObjectPath().ToString());
        return new Release(() => DBusCall.CallAsync(bus, Portal, request, "org.freedesktop.portal.Request", "Close", null, null,
            (_, _) => true));
    }

    internal sealed class Release(Func<Task> release) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await release();
    }
}

/// <summary>org.freedesktop.ScreenSaver.Inhibit, for desktops without the portal.</summary>
internal sealed class ScreenSaverInhibitor(Lazy<Task<DBusConnection>> connection) : IInhibitor
{
    private const string ScreenSaver = "org.freedesktop.ScreenSaver";

    public async Task<IAsyncDisposable> InhibitAsync(string reason)
    {
        var bus = await connection.Value;
        var cookie = await DBusCall.CallAsync(bus, ScreenSaver, "/org/freedesktop/ScreenSaver", ScreenSaver, "Inhibit", "ss",
            (ref MessageWriter w) =>
            {
                w.WriteString("Matinee");
                w.WriteString(reason);
            },
            (m, _) => m.GetBodyReader().ReadUInt32());
        return new PortalInhibitor.Release(() => DBusCall.CallAsync(bus, ScreenSaver, "/org/freedesktop/ScreenSaver", ScreenSaver,
            "UnInhibit", "u", (ref MessageWriter w) => w.WriteUInt32(cookie), (_, _) => true));
    }
}
