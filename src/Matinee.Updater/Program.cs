using System.Runtime.Versioning;
using Matinee.Update;
using Matinee.Updater.Windows;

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

    /// <summary>
    /// Parses the arguments and runs the mode. Nothing escapes: an unexpected exception becomes an error dialog and exit
    /// code 1, and in update mode (never in the elevated helper steps) Matinee is started again, as a failed update is.
    /// </summary>
    internal static int Run(IReadOnlyList<string> args, UpdaterHost host)
    {
        UpdaterArgs? parsed = null;
        try
        {
            parsed = UpdaterArgs.Parse(args);
            return parsed.Mode switch
            {
                UpdaterMode.Update => UpdateFlow.RunUpdate(parsed, host),
                UpdaterMode.Swap => UpdateFlow.RunSwap(parsed, host),
                UpdaterMode.Rollback => UpdateFlow.RunRollback(parsed, host),
                UpdaterMode.RemoveFiles => UninstallFlow.RunRemoveFiles(parsed, host),
                UpdaterMode.Uninstall => UninstallFlow.Run(parsed, host, host.DataDirectory),
                UpdaterMode.Setup => SetupFlow.Run(host, DefaultInstallFolder),
                _ => throw new ArgumentException($"Unknown mode {parsed.Mode}."),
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
            if (parsed is { Mode: UpdaterMode.Update, Install: { } install }) RelaunchQuietly(install, host);
            return UpdateFlow.Failed;
        }
    }

    private static void RelaunchQuietly(string install, UpdaterHost host)
    {
        try
        {
            UpdateFlow.RelaunchIfThere(Path.Combine(UpdateFlow.FullPath(install), UpdateFlow.ExeName), host);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
        }
    }

    /// <summary>Where setup offers to install: <c>%LOCALAPPDATA%\Programs\Matinee</c>.</summary>
    private static string DefaultInstallFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Matinee");
}

/// <summary>The Windows host: task dialogs, processes, UAC and the installed-apps entry.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsHost
{
    public static UpdaterHost Create()
    {
        var self = Environment.ProcessPath ?? throw new InvalidOperationException("The updater can't find its own exe.");
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Matinee");
        return new UpdaterHost(new TaskDialogUi(), new WindowsProcesses(), new WindowsElevation(self), new WindowsShell(),
            Path.GetTempPath(), self, data, TrustedKey.Pem);
    }
}
