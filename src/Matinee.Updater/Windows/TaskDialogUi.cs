using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using static Matinee.Updater.Windows.Native;

namespace Matinee.Updater.Windows;

/// <summary>The updater's dialogs as native task dialogs (comctl32 v6, which the app manifest asks for).</summary>
[SupportedOSPlatform("windows")]
internal sealed class TaskDialogUi : IUpdaterUi
{
    private const int OpenId = 100;
    private const int UninstallId = 100;

    public IProgressWindow Progress(string title, string text) => new ProgressWindow(title, text);

    public void Error(string title, string text)
    {
        var (heading, detail) = MessageText.Split(text);
        new TaskDialog { Title = title, Main = heading, Content = detail, Icon = TD_ERROR_ICON, CommonButtons = TDCBF_OK_BUTTON }
            .Show();
    }

    public bool AskRetry(string title, string text)
    {
        var (heading, detail) = MessageText.Split(text);
        return new TaskDialog
        {
            Title = title, Main = heading, Content = detail, Icon = TD_WARNING_ICON,
            CommonButtons = TDCBF_RETRY_BUTTON | TDCBF_CANCEL_BUTTON, DefaultButton = IDRETRY,
        }.Show().Button == IDRETRY;
    }

    public InstallChoice? AskInstall(InstallPrompt prompt)
    {
        var page = new InstallPage(prompt);
        var shortcut = false;
        while (true)
        {
            var shield = page.InstallNeedsAdmin;
            var (button, isChecked) = new TaskDialog
            {
                Title = UpdateFlow.Title, Main = page.MainText, Content = page.Content, Buttons = page.Buttons,
                CommonButtons = TDCBF_CANCEL_BUTTON, DefaultButton = InstallPage.InstallId,
                Verification = page.CheckboxText, VerificationChecked = shortcut, Flags = TDF_ALLOW_DIALOG_CANCELLATION,
                Created = hwnd =>
                {
                    if (shield) SendMessage(hwnd, TDM_SET_BUTTON_ELEVATION_REQUIRED_STATE, InstallPage.InstallId, 1);
                },
            }.Show();
            shortcut = isChecked;

            if (button == InstallPage.ChangeFolderId)
            {
                // Then the page again, with the new folder (or the old one, if the pick was cancelled or refused).
                if (FolderPicker.Pick(page.Folder) is { } picked && page.PickFolder(picked) is { } refused)
                    Error(UpdateFlow.Title, refused);
                continue;
            }
            if (button != InstallPage.InstallId) return null;
            if (page.CheckInstall() is { } problem)
            {
                Error(UpdateFlow.Title, problem);
                continue;
            }
            return page.Choice(shortcut);
        }
    }

    public bool Done(string title, string text, string openLabel)
    {
        var (heading, detail) = MessageText.Split(text);
        return new TaskDialog
        {
            Title = title, Main = heading, Content = detail, Buttons = [(OpenId, openLabel)],
            CommonButtons = TDCBF_CLOSE_BUTTON, DefaultButton = OpenId, Flags = TDF_ALLOW_DIALOG_CANCELLATION,
        }.Show().Button == OpenId;
    }

    public bool? AskUninstall()
    {
        var (button, removeData) = new TaskDialog
        {
            Title = UpdateFlow.Title, Main = "Uninstall Matinee?", Buttons = [(UninstallId, "Uninstall")],
            CommonButtons = TDCBF_CANCEL_BUTTON, DefaultButton = UninstallId,
            Verification = "Also remove your settings and sign-in?", Flags = TDF_ALLOW_DIALOG_CANCELLATION,
        }.Show();
        return button == UninstallId ? removeData : null;
    }

    /// <summary>
    /// The progress dialog. The flow's work goes on on the calling thread; this window has a thread of its own, which
    /// waits 500 ms and only then shows the dialog, so quick work shows nothing. <see cref="Dispose"/> closes the
    /// dialog and waits for its thread, so nothing of it is left when the flow shows its next dialog or a UAC prompt.
    /// </summary>
    private sealed class ProgressWindow : IProgressWindow
    {
        private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(500);
        private readonly object _gate = new();
        private readonly Thread _thread;
        private readonly string _title;
        private readonly string _text;
        private bool _closing;
        private nint _hwnd;
        /// <summary>The last reported percentage, or -1 before the first report (the bar then moves as a marquee).</summary>
        private int _percent = -1;
        private const int Marquee = -2;
        /// <summary>What the bar shows (dialog thread only): a percentage, <see cref="Marquee"/>, or -1 for nothing yet.</summary>
        private int _shownPercent = -1;

        public ProgressWindow(string title, string text)
        {
            _title = title;
            _text = text;
            _thread = new Thread(Run) { IsBackground = true, Name = "Matinee progress dialog" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        public void Report(double fraction) =>
            Volatile.Write(ref _percent, (int)Math.Round(Math.Clamp(fraction, 0, 1) * 100));

        public void Dispose()
        {
            lock (_gate)
            {
                if (!_closing)
                {
                    _closing = true;
                    Monitor.PulseAll(_gate);
                    // Posted, not sent: the dialog's thread closes it; the timer below is the fallback.
                    if (_hwnd != 0)
                    {
                        PostMessage(_hwnd, TDM_ENABLE_BUTTON, IDCANCEL, 1);
                        PostMessage(_hwnd, TDM_CLICK_BUTTON, IDCANCEL, 0);
                    }
                }
            }
            _thread.Join();
        }

        private void Run()
        {
            lock (_gate)
            {
                if (!_closing) Monitor.Wait(_gate, Delay);
                if (_closing) return;
            }
            try
            {
                new TaskDialog
                {
                    Title = _title, Main = _text, CommonButtons = TDCBF_CANCEL_BUTTON,
                    Flags = TDF_SHOW_PROGRESS_BAR | TDF_CALLBACK_TIMER,
                    Created = hwnd =>
                    {
                        // The work can't be stopped half-way, so the Cancel the dialog needs is never clickable.
                        SendMessage(hwnd, TDM_ENABLE_BUTTON, IDCANCEL, 0);
                        bool closing;
                        lock (_gate)
                        {
                            _hwnd = hwnd;
                            closing = _closing;
                        }
                        Update(hwnd, closing);
                    },
                    Timer = hwnd =>
                    {
                        bool closing;
                        lock (_gate) closing = _closing;
                        Update(hwnd, closing);
                    },
                    Destroyed = () =>
                    {
                        lock (_gate) _hwnd = 0;
                    },
                    ButtonClicked = _ =>
                    {
                        lock (_gate) return _closing;
                    },
                }.Show();
            }
            catch (Exception)
            {
                // The dialog is only a courtesy: if it can't be shown, the work goes on without it.
            }
        }

        private void Update(nint hwnd, bool closing)
        {
            if (closing)
            {
                SendMessage(hwnd, TDM_ENABLE_BUTTON, IDCANCEL, 1);
                SendMessage(hwnd, TDM_CLICK_BUTTON, IDCANCEL, 0);
                return;
            }
            var percent = Volatile.Read(ref _percent);
            if (percent < 0)
            {
                if (_shownPercent == Marquee) return;
                SendMessage(hwnd, TDM_SET_MARQUEE_PROGRESS_BAR, 1, 0);
                SendMessage(hwnd, TDM_SET_PROGRESS_BAR_MARQUEE, 1, 30);
                _shownPercent = Marquee;
                return;
            }
            if (percent == _shownPercent) return;
            if (_shownPercent == Marquee) SendMessage(hwnd, TDM_SET_MARQUEE_PROGRESS_BAR, 0, 0);
            SendMessage(hwnd, TDM_SET_PROGRESS_BAR_POS, percent, 0);
            _shownPercent = percent;
        }
    }
}

/// <summary>One task dialog: what it shows, and callbacks for its notifications. <see cref="Show"/> is modal on the calling thread.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class TaskDialog
{
    public string Title { get; init; } = "";
    public string Main { get; init; } = "";
    public string? Content { get; init; }
    /// <summary>A <c>TD_*_ICON</c> value, or 0 for none.</summary>
    public nint Icon { get; init; }
    public uint CommonButtons { get; init; }
    public IReadOnlyList<(int Id, string Label)> Buttons { get; init; } = [];
    public int DefaultButton { get; init; }
    /// <summary>The verification checkbox's text, or null for no checkbox.</summary>
    public string? Verification { get; init; }
    public bool VerificationChecked { get; init; }
    public uint Flags { get; init; }
    public Action<nint>? Created { get; init; }
    /// <summary>About every 200 ms, with <see cref="TDF_CALLBACK_TIMER"/>.</summary>
    public Action<nint>? Timer { get; init; }
    public Action? Destroyed { get; init; }
    /// <summary>Whether a click (or Esc, or the close box, as <see cref="IDCANCEL"/>) may close the dialog.</summary>
    public Func<int, bool>? ButtonClicked { get; init; }

    /// <summary>Shows the dialog until it closes: the button that closed it, and whether the checkbox was checked.</summary>
    public (int Button, bool Checked) Show()
    {
        var strings = new List<nint>();
        nint Str(string? s)
        {
            if (s is null) return 0;
            var p = Marshal.StringToHGlobalUni(s);
            strings.Add(p);
            return p;
        }

        var buttons = (TASKDIALOG_BUTTON*)NativeMemory.Alloc((nuint)Math.Max(Buttons.Count, 1), (nuint)sizeof(TASKDIALOG_BUTTON));
        var self = GCHandle.Alloc(this);
        try
        {
            for (var i = 0; i < Buttons.Count; i++)
                buttons[i] = new TASKDIALOG_BUTTON { nButtonID = Buttons[i].Id, pszButtonText = Str(Buttons[i].Label) };

            var config = new TASKDIALOGCONFIG
            {
                cbSize = (uint)sizeof(TASKDIALOGCONFIG),
                dwFlags = Flags | (VerificationChecked ? TDF_VERIFICATION_FLAG_CHECKED : 0),
                dwCommonButtons = CommonButtons,
                pszWindowTitle = Str(Title),
                pszMainIcon = Icon,
                pszMainInstruction = Str(Main),
                pszContent = Str(Content),
                cButtons = (uint)Buttons.Count,
                pButtons = Buttons.Count > 0 ? buttons : null,
                nDefaultButton = DefaultButton,
                pszVerificationText = Str(Verification),
                pfCallback = &Callback,
                lpCallbackData = GCHandle.ToIntPtr(self),
            };
            int button, verified;
            Marshal.ThrowExceptionForHR(TaskDialogIndirect(&config, &button, null, &verified));
            return (button, verified != 0);
        }
        finally
        {
            self.Free();
            NativeMemory.Free(buttons);
            foreach (var p in strings) Marshal.FreeHGlobal(p);
        }
    }

    [UnmanagedCallersOnly]
    private static int Callback(nint hwnd, uint notification, nint wParam, nint lParam, nint data)
    {
        try
        {
            var dialog = (TaskDialog)GCHandle.FromIntPtr(data).Target!;
            switch (notification)
            {
                case TDN_CREATED:
                    dialog.Created?.Invoke(hwnd);
                    break;
                case TDN_TIMER:
                    dialog.Timer?.Invoke(hwnd);
                    break;
                case TDN_DESTROYED:
                    dialog.Destroyed?.Invoke();
                    break;
                case TDN_BUTTON_CLICKED when dialog.ButtonClicked is { } allow:
                    return allow((int)wParam) ? S_OK : S_FALSE;
            }
        }
        catch (Exception)
        {
            // Nothing may unwind into comctl32; a failed update of the dialog just leaves it as it was.
        }
        return S_OK;
    }
}
