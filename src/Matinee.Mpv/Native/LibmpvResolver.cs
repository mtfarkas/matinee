using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Matinee.Mpv;

/// <summary>
/// Where libmpv comes from on each OS. The imports name the Windows DLL (<c>libmpv-2.dll</c>, bundled and pinned). On
/// Linux the system's <c>libmpv.so.2</c> (or the dev symlink <c>libmpv.so</c>) is loaded instead: Matinee ships for
/// Windows only, but the Mpv and App tests run on the Ubuntu CI runner, so Windows minutes go only to what needs Windows.
/// </summary>
internal static class LibmpvResolver
{
    private const string ImportName = "libmpv-2.dll";

    public static IReadOnlyList<string> Candidates(OSPlatform os) =>
        os == OSPlatform.Windows ? [ImportName] : ["libmpv.so.2", "libmpv.so"];

#pragma warning disable CA2255 // A module initializer is the one place that runs before any import in this assembly.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register() =>
        NativeLibrary.SetDllImportResolver(typeof(LibmpvResolver).Assembly, Resolve);

    private static nint Resolve(string name, System.Reflection.Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (name != ImportName || OperatingSystem.IsWindows()) return 0;
        foreach (var candidate in Candidates(OSPlatform.Linux))
            if (NativeLibrary.TryLoad(candidate, assembly, searchPath, out var handle)) return handle;
        return 0;
    }
}
