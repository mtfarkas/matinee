using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Matinee.App.Platform.Windows;

/// <summary>
/// Whether the machine's connection is metered, from the Network List Manager's <c>INetworkCostManager</c> (raw
/// vtable, as <see cref="WinRt"/> does). One COM object per call: it is asked only when an update is offered.
/// </summary>
[SupportedOSPlatform("windows")]
public static unsafe partial class MeteredConnection
{
    private static readonly Guid ClsidNetworkListManager = new("DCB00C01-570F-4A9B-8D69-199FDBA5723B");
    private static readonly Guid IidNetworkCostManager = new("DCB00008-570F-4A9B-8D69-199FDBA5723B");

    private const uint ClsctxAll = 0x17;
    private const int SlotGetCost = 3; // after IUnknown: GetCost, GetDataPlanStatus, SetDestinationAddresses

    // NLM_CONNECTION_COST: FIXED, VARIABLE, OVERDATALIMIT, ROAMING.
    private const uint MeteredCosts = 0x2 | 0x4 | 0x10000 | 0x40000;

    /// <summary>True when the cost has a fixed or variable charge, is over its data limit or is roaming. Never throws:
    /// any failure (no COM on this thread, the service unavailable) counts as not metered.</summary>
    public static bool IsMetered()
    {
        try
        {
            var clsid = ClsidNetworkListManager;
            var iid = IidNetworkCostManager;
            if (CoCreateInstance(&clsid, 0, ClsctxAll, &iid, out var manager) < 0 || manager == 0) return false;
            try
            {
                uint cost;
                // A null destination: the machine-wide cost.
                var hr = ((delegate* unmanaged<nint, uint*, void*, int>)WinRt.Slot(manager, SlotGetCost))(manager, &cost, null);
                return hr >= 0 && (cost & MeteredCosts) != 0;
            }
            finally
            {
                WinRt.Release(manager);
            }
        }
        catch (Exception)
        {
            // An update check must not fail over this (a missing ole32 entry point, say).
            return false;
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, out nint result);
}
