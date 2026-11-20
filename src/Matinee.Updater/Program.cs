using System.Runtime.Versioning;
using Matinee.Update;

namespace Matinee.Updater;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("Matinee.Updater runs on Windows only.");
            return UpdateFlow.Failed;
        }

        UpdaterHost host;
        try
        {
            host = WindowsHost.Create();
        }
        catch (Exception e)
        {
            // No dialogs without a host; stderr is all there is.
            Console.Error.WriteLine(e.Message);
            return UpdateFlow.Failed;
        }
        return Run(args, host);
    }

    /// <summary>Parses the arguments and runs the mode. Nothing escapes: an unexpected exception becomes an error dialog and exit code 1.</summary>
    internal static int Run(IReadOnlyList<string> args, UpdaterHost host)
    {
        try
        {
            var parsed = UpdaterArgs.Parse(args);
            return parsed.Mode switch
            {
                UpdaterMode.Update => UpdateFlow.RunUpdate(parsed, host),
                UpdaterMode.Swap => UpdateFlow.RunSwap(parsed, host),
                UpdaterMode.Rollback => UpdateFlow.RunRollback(parsed, host),
                _ => NotAvailable(host),
            };
        }
        catch (Exception e)
        {
            try
            {
                host.Ui.Error(UpdateFlow.Title, "The updater stopped unexpectedly.\n\n" + e.Message);
            }
            catch (Exception shown)
            {
                Console.Error.WriteLine(e.Message);
                Console.Error.WriteLine(shown.Message);
            }
            return UpdateFlow.Failed;
        }
    }

    // Setup and uninstall arrive with SetupFlow.
    private static int NotAvailable(UpdaterHost host)
    {
        host.Ui.Error(UpdateFlow.Title, "This updater can't do that yet.");
        return UpdateFlow.Failed;
    }
}

/// <summary>The Windows host: task dialogs, processes, UAC and the installed-apps entry.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsHost
{
    public static UpdaterHost Create() => throw new PlatformNotSupportedException("The Windows updater host isn't built yet.");
}
