using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Matinee.App.Platform.Windows;

/// <summary>
/// Windows' media controls for the main window: the System Media Transport Controls (media flyout, lock screen,
/// headset buttons, media keys while another app has focus) and the taskbar thumbnail buttons. Each part is created
/// the first time something plays; a part that fails is logged and stays off for the rest of the run, so playback never
/// depends on it. UI thread only.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsMediaControls(Window window, Action<string, Exception>? log) : IMediaControls, IDisposable
{
    private const string LogCategory = "media-controls";

    private SystemMediaControls? _smtc;
    private ThumbBar? _thumbBar;
    private bool _smtcOff, _thumbBarOff;
    private NowPlaying? _displayed; // the text and picture last given to SMTC

    public event Action<MediaButton>? ButtonPressed;

    public void Show(NowPlaying nowPlaying)
    {
        if (!_smtcOff)
        {
            Try(ref _smtcOff, () =>
            {
                _smtc ??= SystemMediaControls.Create(Handle(), button => Dispatcher.UIThread.Post(() => OnSmtcButton(button)));
                if (_displayed is null || _displayed.Title != nowPlaying.Title || _displayed.Subtitle != nowPlaying.Subtitle
                    || !ReferenceEquals(_displayed.Artwork, nowPlaying.Artwork))
                {
                    _smtc.SetDisplay(nowPlaying.Title, nowPlaying.Subtitle, nowPlaying.Artwork);
                    _displayed = nowPlaying;
                }
                _smtc.SetButtons(next: nowPlaying.HasNext, previous: true);
                _smtc.SetStatus(nowPlaying.IsPaused ? SmtcStatus.Paused : SmtcStatus.Playing);
            });
        }
        if (!_thumbBarOff)
        {
            Try(ref _thumbBarOff, () =>
            {
                _thumbBar ??= new ThumbBar(window, Raise, e => Fail(ref _thumbBarOff, e));
                _thumbBar.Show(nowPlaying.IsPaused, nowPlaying.HasNext);
            });
        }
    }

    public void Clear()
    {
        _displayed = null;
        if (_smtc is not null && !_smtcOff) Try(ref _smtcOff, _smtc.Clear);
        if (_thumbBar is not null && !_thumbBarOff) Try(ref _thumbBarOff, _thumbBar.Hide);
    }

    private nint Handle() => window.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("No window handle.");

    private void OnSmtcButton(SmtcButton button)
    {
        switch (button)
        {
            case SmtcButton.Play: Raise(MediaButton.Play); break;
            case SmtcButton.Pause: Raise(MediaButton.Pause); break;
            case SmtcButton.Stop: Raise(MediaButton.Stop); break;
            case SmtcButton.Next: Raise(MediaButton.Next); break;
            case SmtcButton.Previous: Raise(MediaButton.Previous); break;
        }
    }

    private void Raise(MediaButton button) => ButtonPressed?.Invoke(button);

    private void Try(ref bool off, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (IsInteropFailure(e))
        {
            Fail(ref off, e);
        }
    }

    private void Fail(ref bool off, Exception e)
    {
        off = true;
        log?.Invoke(LogCategory, e);
    }

    /// <summary>What a failed COM/WinRT call or a missing component throws (Marshal.ThrowExceptionForHR maps HRESULTs
    /// to many types).</summary>
    private static bool IsInteropFailure(Exception e) =>
        e is ExternalException or InvalidOperationException or UnauthorizedAccessException or InvalidCastException
            or ArgumentException or NotSupportedException or NotImplementedException or EntryPointNotFoundException
            or DllNotFoundException or TypeLoadException;

    public void Dispose()
    {
        _smtc?.Dispose();
        _smtc = null;
        _thumbBar?.Dispose();
        _thumbBar = null;
    }
}
