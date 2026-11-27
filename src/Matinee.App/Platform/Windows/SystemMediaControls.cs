using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Matinee.App.Platform.Windows;

/// <summary>Windows.Media.SystemMediaTransportControlsButton.</summary>
internal enum SmtcButton { Play = 0, Pause = 1, Stop = 2, Record = 3, FastForward = 4, Rewind = 5, Next = 6, Previous = 7 }

/// <summary>Windows.Media.MediaPlaybackStatus.</summary>
internal enum SmtcStatus { Closed = 0, Changing = 1, Stopped = 2, Playing = 3, Paused = 4 }

/// <summary>
/// The System Media Transport Controls of one window (the media flyout, the lock screen, Bluetooth headset buttons,
/// and the media keys while another app has focus), through <c>ISystemMediaTransportControlsInterop.GetForWindow</c>.
/// Every member is called on the UI thread; the <c>onButton</c> callback given to <see cref="Create"/> runs on a Windows
/// worker thread.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class SystemMediaControls : IDisposable
{
    private static readonly Guid IidInterop = new("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a");
    private static readonly Guid IidControls = new("99fa3ff4-1742-42a6-902e-087d41f965ec");
    private static readonly Guid IidStreamReferenceStatics = new("857309dc-3fbf-4e7d-986f-ef3b1a07a964");
    private static readonly Guid IidRandomAccessStream = new("905a0fe1-bc53-11df-8c49-001e4fc686da");

    /// <summary>TypedEventHandler&lt;SystemMediaTransportControls, SystemMediaTransportControlsButtonPressedEventArgs&gt;
    /// (a parameterized interface's IID is derived from its signature; <c>SmtcIidTests</c> recomputes it).</summary>
    internal static readonly Guid IidButtonPressedHandler = new("0557e996-7b23-5bae-aa81-ea0d671143a4");

    // ISystemMediaTransportControlsInterop
    private const int InteropGetForWindow = WinRt.FirstSlot;

    // ISystemMediaTransportControls
    private const int PutPlaybackStatus = WinRt.FirstSlot + 1;
    private const int GetDisplayUpdater = WinRt.FirstSlot + 2;
    private const int PutIsEnabled = WinRt.FirstSlot + 5;
    private const int PutIsPlayEnabled = WinRt.FirstSlot + 7;
    private const int PutIsStopEnabled = WinRt.FirstSlot + 9;
    private const int PutIsPauseEnabled = WinRt.FirstSlot + 11;
    private const int PutIsPreviousEnabled = WinRt.FirstSlot + 19;
    private const int PutIsNextEnabled = WinRt.FirstSlot + 21;
    private const int AddButtonPressed = WinRt.FirstSlot + 26;
    private const int RemoveButtonPressed = WinRt.FirstSlot + 27;

    // ISystemMediaTransportControlsDisplayUpdater
    private const int UpdaterPutType = WinRt.FirstSlot + 1;
    private const int UpdaterPutThumbnail = WinRt.FirstSlot + 5;
    private const int UpdaterGetVideoProperties = WinRt.FirstSlot + 7;
    private const int UpdaterClearAll = WinRt.FirstSlot + 10;
    private const int UpdaterUpdate = WinRt.FirstSlot + 11;
    private const int MediaPlaybackTypeVideo = 2;

    // IVideoDisplayProperties
    private const int VideoPutTitle = WinRt.FirstSlot + 1;
    private const int VideoPutSubtitle = WinRt.FirstSlot + 3;

    // IRandomAccessStreamReferenceStatics
    private const int StaticsCreateFromStream = WinRt.FirstSlot + 2;

    // ISystemMediaTransportControlsButtonPressedEventArgs
    private const int ArgsGetButton = WinRt.FirstSlot;

    private nint _controls;
    private nint _updater;
    private nint _handler;
    private long _token;

    private SystemMediaControls(nint controls, nint updater, nint handler, long token)
    {
        _controls = controls;
        _updater = updater;
        _handler = handler;
        _token = token;
    }

    /// <summary>The controls of <paramref name="hwnd"/>, disabled until something plays.</summary>
    /// <param name="onButton">Called on a Windows worker thread.</param>
    public static SystemMediaControls Create(nint hwnd, Action<SmtcButton> onButton)
    {
        nint interop = 0, controls = 0, updater = 0, handler = 0;
        try
        {
            interop = WinRt.GetActivationFactory("Windows.Media.SystemMediaTransportControls", IidInterop);
            var iid = IidControls;
            WinRt.Check(((delegate* unmanaged<nint, nint, Guid*, nint*, int>)WinRt.Slot(interop, InteropGetForWindow))(
                interop, hwnd, &iid, &controls));
            updater = WinRt.GetPtr(controls, GetDisplayUpdater);
            handler = ButtonHandler.Create(onButton);
            long token;
            WinRt.Check(((delegate* unmanaged<nint, nint, long*, int>)WinRt.Slot(controls, AddButtonPressed))(
                controls, handler, &token));
            var result = new SystemMediaControls(controls, updater, handler, token);
            controls = updater = handler = 0; // owned by the result now
            return result;
        }
        finally
        {
            WinRt.Release(handler);
            WinRt.Release(updater);
            WinRt.Release(controls);
            WinRt.Release(interop);
        }
    }

    public void SetStatus(SmtcStatus status)
    {
        WinRt.CallBool(_controls, PutIsEnabled, status != SmtcStatus.Closed);
        WinRt.CallInt(_controls, PutPlaybackStatus, (int)status);
    }

    public void SetButtons(bool next, bool previous)
    {
        WinRt.CallBool(_controls, PutIsPlayEnabled, true);
        WinRt.CallBool(_controls, PutIsPauseEnabled, true);
        WinRt.CallBool(_controls, PutIsStopEnabled, true);
        WinRt.CallBool(_controls, PutIsNextEnabled, next);
        WinRt.CallBool(_controls, PutIsPreviousEnabled, previous);
    }

    /// <summary>Title, the line under it, and the picture (JPEG/PNG bytes; null for none).</summary>
    public void SetDisplay(string title, string? subtitle, byte[]? artwork)
    {
        WinRt.CallInt(_updater, UpdaterPutType, MediaPlaybackTypeVideo);
        var video = WinRt.GetPtr(_updater, UpdaterGetVideoProperties); // the default interface, IVideoDisplayProperties
        try
        {
            WinRt.CallString(video, VideoPutTitle, title);
            WinRt.CallString(video, VideoPutSubtitle, subtitle);
        }
        finally
        {
            WinRt.Release(video);
        }
        var thumbnail = artwork is { Length: > 0 } ? StreamReference(artwork) : 0;
        try
        {
            WinRt.CallPtr(_updater, UpdaterPutThumbnail, thumbnail);
        }
        finally
        {
            WinRt.Release(thumbnail);
        }
        WinRt.Call(_updater, UpdaterUpdate);
    }

    /// <summary>Empties the flyout and hides it.</summary>
    public void Clear()
    {
        WinRt.Call(_updater, UpdaterClearAll);
        WinRt.Call(_updater, UpdaterUpdate);
        SetStatus(SmtcStatus.Closed);
    }

    /// <summary>A RandomAccessStreamReference over the bytes: a COM memory stream wrapped as a WinRT stream.</summary>
    private static nint StreamReference(byte[] bytes)
    {
        nint memory = 0, stream = 0, statics = 0;
        try
        {
            fixed (byte* p = bytes) memory = SHCreateMemStream(p, (uint)bytes.Length);
            if (memory == 0) throw new InvalidOperationException("SHCreateMemStream failed.");
            var iid = IidRandomAccessStream;
            WinRt.Check(CreateRandomAccessStreamOverStream(memory, 0, &iid, out stream));
            statics = WinRt.GetActivationFactory("Windows.Storage.Streams.RandomAccessStreamReference", IidStreamReferenceStatics);
            nint reference;
            WinRt.Check(((delegate* unmanaged<nint, nint, nint*, int>)WinRt.Slot(statics, StaticsCreateFromStream))(
                statics, stream, &reference));
            return reference;
        }
        finally
        {
            WinRt.Release(statics);
            WinRt.Release(stream);
            WinRt.Release(memory);
        }
    }

    public void Dispose()
    {
        if (_controls == 0) return;
        try
        {
            Clear();
            WinRt.Check(((delegate* unmanaged<nint, long, int>)WinRt.Slot(_controls, RemoveButtonPressed))(_controls, _token));
        }
        catch (Exception e) when (e is ExternalException or InvalidCastException or UnauthorizedAccessException
                                      or ArgumentException)
        {
            // Closing anyway.
        }
        WinRt.Release(_handler);
        WinRt.Release(_updater);
        WinRt.Release(_controls);
        _controls = _updater = _handler = 0;
    }

    [LibraryImport("shlwapi.dll")]
    private static partial nint SHCreateMemStream(byte* data, uint size);

    [LibraryImport("shcore.dll")]
    private static partial int CreateRandomAccessStreamOverStream(nint stream, int options, Guid* riid, out nint result);

    /// <summary>
    /// The ButtonPressed delegate: a free-threaded COM object (IUnknown + IAgileObject + Invoke) in native memory that
    /// holds the managed callback through a GCHandle, freed when the last reference goes.
    /// </summary>
    private static class ButtonHandler
    {
        private static readonly Guid IidUnknown = new("00000000-0000-0000-c000-000000000046");
        private static readonly Guid IidAgile = new("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90");

        [StructLayout(LayoutKind.Sequential)]
        private struct Instance
        {
            public nint Vtable;
            public int References;
            public nint Callback; // GCHandle to Action<SmtcButton>
        }

        private static readonly nint Vtable = CreateVtable();

        private static nint CreateVtable()
        {
            var vtable = (nint*)NativeMemory.Alloc(4, (nuint)sizeof(nint)); // lives as long as the process
            vtable[0] = (nint)(delegate* unmanaged<Instance*, Guid*, nint*, int>)&QueryInterface;
            vtable[1] = (nint)(delegate* unmanaged<Instance*, uint>)&AddRef;
            vtable[2] = (nint)(delegate* unmanaged<Instance*, uint>)&Release;
            vtable[3] = (nint)(delegate* unmanaged<Instance*, nint, nint, int>)&Invoke;
            return (nint)vtable;
        }

        public static nint Create(Action<SmtcButton> callback)
        {
            var instance = (Instance*)NativeMemory.Alloc((nuint)sizeof(Instance));
            instance->Vtable = Vtable;
            instance->References = 1;
            instance->Callback = GCHandle.ToIntPtr(GCHandle.Alloc(callback));
            return (nint)instance;
        }

        [UnmanagedCallersOnly]
        private static int QueryInterface(Instance* self, Guid* iid, nint* result)
        {
            if (*iid == IidUnknown || *iid == IidAgile || *iid == IidButtonPressedHandler)
            {
                Interlocked.Increment(ref self->References);
                *result = (nint)self;
                return 0;
            }
            *result = 0;
            return unchecked((int)0x80004002); // E_NOINTERFACE
        }

        [UnmanagedCallersOnly]
        private static uint AddRef(Instance* self) => (uint)Interlocked.Increment(ref self->References);

        [UnmanagedCallersOnly]
        private static uint Release(Instance* self)
        {
            var left = Interlocked.Decrement(ref self->References);
            if (left == 0)
            {
                GCHandle.FromIntPtr(self->Callback).Free();
                NativeMemory.Free(self);
            }
            return (uint)left;
        }

        [UnmanagedCallersOnly]
        private static int Invoke(Instance* self, nint sender, nint args)
        {
            try
            {
                var button = (SmtcButton)WinRt.GetInt(args, ArgsGetButton);
                ((Action<SmtcButton>)GCHandle.FromIntPtr(self->Callback).Target!)(button);
                return 0;
            }
            catch (Exception e)
            {
                // Never let an exception cross into Windows.
                return e.HResult < 0 ? e.HResult : unchecked((int)0x80004005);
            }
        }
    }
}
