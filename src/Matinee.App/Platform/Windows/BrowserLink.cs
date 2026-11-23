using System.Diagnostics;

namespace Matinee.App.Platform.Windows;

/// <summary>Opens a web link in the user's default browser.</summary>
public static class BrowserLink
{
    /// <summary>Only absolute http and https links are opened (the shell would run anything else, a file path
    /// included). False when the link was refused or Windows couldn't open it.</summary>
    public static bool Open(Uri uri)
    {
        if (!uri.IsAbsoluteUri || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)) return false;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
