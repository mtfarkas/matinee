using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Matinee.Core.Threading;
using Matinee.Update;

namespace Matinee.App.Updates;

public enum BannerState { Hidden, Available, Downloading, Blocked, Failed }

/// <summary>
/// The "Matinee x is available" strip. It listens to the update service, shows the offer, downloads on "Update now"
/// (waiting for a video to be closed before it hands over), and tells the app to exit once the updater has started.
/// "Later" hides it for the rest of this run, whatever the service offers afterwards, until the user asks with
/// "Check for updates" (a <see cref="UpdateOffer.Manual"/> offer).
/// </summary>
public sealed partial class UpdateBannerViewModel : ObservableObject
{
    private readonly UpdateService _service;
    private readonly Func<bool> _isPlaying;
    private readonly Func<Task> _flushAndExit;
    private readonly int _pid;
    private readonly Action<Exception>? _log;
    // Offers arrive on a thread-pool thread; the state is only ever touched on the context this was created on.
    private readonly UiContext _ui = UiContext.Capture();
    private UpdateOffer? _offer;
    private AppVersion? _shown;
    private bool _dismissed;
    private CancellationTokenSource? _download;
    private TaskCompletionSource? _playerClosed;

    public UpdateBannerViewModel(UpdateService service, Func<bool> isPlaying, Func<Task> flushAndExit, int pid,
        Action<Exception>? log = null)
    {
        _service = service;
        _isPlaying = isPlaying;
        _flushAndExit = flushAndExit;
        _pid = pid;
        _log = log;
        service.Offered += OnOffered;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible), nameof(CanUpdate), nameof(CanRetry), nameof(IsDownloading), nameof(CanDismiss))]
    [NotifyCanExecuteChangedFor(nameof(UpdateNowCommand), nameof(LaterCommand), nameof(CancelCommand), nameof(RetryCommand))]
    public partial BannerState State { get; private set; }

    [ObservableProperty]
    public partial string Text { get; private set; } = "";

    /// <summary>"Update now", or "Update now (needs admin)".</summary>
    [ObservableProperty]
    public partial string UpdateLabel { get; private set; } = "Update now";

    /// <summary>The UAC shield beside the label when the update will ask for admin rights.</summary>
    [ObservableProperty]
    public partial bool ShowsShield { get; private set; }

    /// <summary>0 to 1, while downloading.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    public bool IsVisible => State != BannerState.Hidden;
    public bool CanUpdate => State == BannerState.Available;
    public bool CanRetry => State == BannerState.Failed;
    public bool IsDownloading => State == BannerState.Downloading;

    /// <summary>"Later" is there in every state but while downloading (that one has Cancel).</summary>
    public bool CanDismiss => State is BannerState.Available or BannerState.Blocked or BannerState.Failed;

    private void OnOffered(UpdateOffer offer) => _ui.Run(() => Show(offer));

    /// <summary>
    /// Shows an offer, unless one for this version is already shown or the user said "Later". Not while downloading.
    /// A manual offer brings a hidden banner back; one that is showing stays as it is.
    /// </summary>
    internal void Show(UpdateOffer offer)
    {
        if (offer.Manual && State == BannerState.Hidden)
        {
            _dismissed = false;
            _shown = null;
        }
        if (_dismissed || State == BannerState.Downloading || _shown == offer.Version) return;
        _shown = offer.Version;
        _offer = offer;
        Progress = 0;
        if (offer.Blocker is UpdateBlocker.RunningFromZip or UpdateBlocker.SharedFolder)
        {
            Text = offer.Blocker == UpdateBlocker.RunningFromZip
                ? $"Matinee {offer.Version} is available. Extract Matinee from the zip to update it."
                : $"Matinee {offer.Version} is available. Move Matinee into a folder of its own to update it.";
            State = BannerState.Blocked;
            return;
        }

        ShowsShield = offer.Blocker == UpdateBlocker.NeedsAdmin;
        UpdateLabel = ShowsShield ? "Update now (needs admin)" : "Update now";
        ShowAvailable();
    }

    private void ShowAvailable()
    {
        Text = $"Matinee {_offer!.Version} is available.";
        State = BannerState.Available;
    }

    private void Fail(string text)
    {
        Text = text;
        State = BannerState.Failed;
    }

    /// <summary>Another window's updater is already at work on this install: nothing to retry, only Later.</summary>
    private void ShowBusy()
    {
        Text = "Matinee is already being updated.";
        State = BannerState.Blocked;
    }

    [RelayCommand(CanExecute = nameof(CanUpdate))]
    private Task UpdateNowAsync() => DownloadAndHandOffAsync();

    [RelayCommand(CanExecute = nameof(CanRetry))]
    private Task RetryAsync() => DownloadAndHandOffAsync();

    private async Task DownloadAndHandOffAsync()
    {
        if (_offer is not { } offer) return;
        using var cts = _download = new CancellationTokenSource();
        try
        {
            State = BannerState.Downloading;
            ReportProgress(0);
            StagedUpdate staged;
            try
            {
                staged = await _service.DownloadAsync(offer, new Progress<double>(ReportProgress), cts.Token);

                // Ready: a video that's playing is never cut off; the hand-off waits for it to be closed.
                if (_isPlaying())
                {
                    _playerClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await _playerClosed.Task.WaitAsync(cts.Token);
                }
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                ShowAvailable();
                return;
            }
            catch (UpdateCheckException busy) when (busy.Message == UpdateService.Busy)
            {
                ShowBusy();
                return;
            }
            catch (Exception e)
            {
                _log?.Invoke(e);
                Fail(e is UpdateCheckException { Message: "package" }
                    ? "The update didn't pass its check."
                    : "Couldn't download the update.");
                return;
            }

            if (!_service.HandOff(staged, _pid))
            {
                if (_service.IsUpdating) ShowBusy();
                else Fail("Couldn't start the update.");
                return;
            }
        }
        finally
        {
            _download = null;
            _playerClosed = null;
        }

        await _flushAndExit();
    }

    private void ReportProgress(double fraction)
    {
        if (State != BannerState.Downloading) return;
        Progress = Math.Clamp(fraction, 0, 1);
        Text = $"Downloading Matinee {_offer!.Version}… {(int)Math.Round(Progress * 100)}%";
    }

    [RelayCommand(CanExecute = nameof(IsDownloading))]
    private void Cancel() => _download?.Cancel();

    [RelayCommand(CanExecute = nameof(CanDismiss))]
    private void Later()
    {
        _dismissed = true;
        State = BannerState.Hidden;
    }

    /// <summary>The player layer has gone: a hand-off that was waiting for it goes ahead.</summary>
    public void PlayerClosed() => _playerClosed?.TrySetResult();

    /// <summary>Drives the banner into a state without a service round-trip (for rendering it in tests and screenshots).</summary>
    internal void Preview(BannerState state, string version = "0.7.0", int percent = 0, bool needsAdmin = false)
    {
        Progress = percent / 100.0;
        ShowsShield = needsAdmin && state == BannerState.Available;
        UpdateLabel = needsAdmin ? "Update now (needs admin)" : "Update now";
        Text = state switch
        {
            BannerState.Downloading => $"Downloading Matinee {version}… {percent}%",
            BannerState.Failed => "Couldn't download the update.",
            BannerState.Blocked => $"Matinee {version} is available. Extract Matinee from the zip to update it.",
            _ => $"Matinee {version} is available.",
        };
        State = state;
    }
}
