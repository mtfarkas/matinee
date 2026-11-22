using System.Runtime.InteropServices;

namespace Matinee.App.Diagnostics;

/// <summary>The private working set: memory resident for this process alone, which is what Task Manager's "Memory"
/// column shows. The whole working set also counts pages shared with other processes, such as the GPU driver's DLLs
/// that every app drawing with the GPU maps.</summary>
public static partial class ProcessMemory
{
    /// <summary>Bytes; 0 when it can't be read (another OS, or an older Windows without the counter). On Linux, the
    /// resident anonymous memory (<c>RssAnon</c>): this process's own pages, without mapped files and shared libraries.</summary>
    public static long PrivateWorkingSet()
    {
        if (OperatingSystem.IsLinux()) return LinuxRssAnon();
        if (!OperatingSystem.IsWindows()) return 0;
        var counters = new ProcessMemoryCountersEx2 { Cb = (uint)Marshal.SizeOf<ProcessMemoryCountersEx2>() };
        return GetProcessMemoryInfo(GetCurrentProcess(), ref counters, counters.Cb) ? (long)counters.PrivateWorkingSetSize : 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCountersEx2
    {
        public uint Cb;
        public uint PageFaultCount;
        public nuint PeakWorkingSetSize;
        public nuint WorkingSetSize;
        public nuint QuotaPeakPagedPoolUsage;
        public nuint QuotaPagedPoolUsage;
        public nuint QuotaPeakNonPagedPoolUsage;
        public nuint QuotaNonPagedPoolUsage;
        public nuint PagefileUsage;
        public nuint PeakPagefileUsage;
        public nuint PrivateUsage;
        public nuint PrivateWorkingSetSize;
        public ulong SharedCommitUsage;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessMemoryInfo(nint process, ref ProcessMemoryCountersEx2 counters, uint size);

    private static long LinuxRssAnon()
    {
        try
        {
            foreach (var line in File.ReadLines("/proc/self/status"))
            {
                if (!line.StartsWith("RssAnon:", StringComparison.Ordinal)) continue;
                var kb = line["RssAnon:".Length..].Trim().Split(' ')[0];
                return long.TryParse(kb, out var value) ? value * 1024 : 0;
            }
        }
        catch (IOException)
        {
        }
        return 0;
    }
}
