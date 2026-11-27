using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Matinee.App.Platform.Windows;

/// <summary>
/// The little of WinRT that the media controls need, called through raw COM vtables. Matinee targets plain
/// <c>net10.0</c> (its tests also run on Linux), so the C#/WinRT projections aren't available, and a few interfaces
/// don't justify them: each call names its vtable slot, counted from the interface's IDL (IUnknown 0–2, IInspectable
/// 3–5, the interface's own members from 6 in declaration order).
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class WinRt
{
    public const int FirstSlot = 6; // after IUnknown (3) and IInspectable (3)

    public static nint Slot(nint obj, int index) => (*(nint**)obj)[index];

    public static void Check(int hr)
    {
        if (hr < 0) Marshal.ThrowExceptionForHR(hr);
    }

    public static void Release(nint obj)
    {
        if (obj != 0) ((delegate* unmanaged<nint, uint>)Slot(obj, 2))(obj);
    }

    /// <summary>The activation factory (or statics) of a runtime class, as <paramref name="iid"/>. Released by the caller.</summary>
    public static nint GetActivationFactory(string className, Guid iid)
    {
        using var name = new HString(className);
        Check(RoGetActivationFactory(name.Handle, &iid, out var factory));
        return factory;
    }

    // ---- Calls by shape: (this, args…) → HRESULT ----

    public static void Call(nint obj, int slot) =>
        Check(((delegate* unmanaged<nint, int>)Slot(obj, slot))(obj));

    public static void CallInt(nint obj, int slot, int value) =>
        Check(((delegate* unmanaged<nint, int, int>)Slot(obj, slot))(obj, value));

    /// <summary>A WinRT boolean is one byte.</summary>
    public static void CallBool(nint obj, int slot, bool value) =>
        Check(((delegate* unmanaged<nint, byte, int>)Slot(obj, slot))(obj, value ? (byte)1 : (byte)0));

    public static void CallPtr(nint obj, int slot, nint value) =>
        Check(((delegate* unmanaged<nint, nint, int>)Slot(obj, slot))(obj, value));

    public static void CallString(nint obj, int slot, string? value)
    {
        using var s = new HString(value ?? "");
        CallPtr(obj, slot, s.Handle);
    }

    /// <summary>A getter returning an interface pointer (released by the caller).</summary>
    public static nint GetPtr(nint obj, int slot)
    {
        nint result;
        Check(((delegate* unmanaged<nint, nint*, int>)Slot(obj, slot))(obj, &result));
        return result;
    }

    public static int GetInt(nint obj, int slot)
    {
        int result;
        Check(((delegate* unmanaged<nint, int*, int>)Slot(obj, slot))(obj, &result));
        return result;
    }

    /// <summary>An HSTRING for the length of a call.</summary>
    public readonly ref struct HString
    {
        public nint Handle { get; }

        public HString(string value)
        {
            nint handle;
            fixed (char* p = value) Check(WindowsCreateString(p, (uint)value.Length, out handle));
            Handle = handle;
        }

        public void Dispose()
        {
            if (Handle != 0) _ = WindowsDeleteString(Handle); // fails only for a bad handle; nothing to do then
        }
    }

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(nint activatableClassId, Guid* iid, out nint factory);

    [LibraryImport("combase.dll")]
    private static partial int WindowsCreateString(char* source, uint length, out nint hstring);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(nint hstring);
}
