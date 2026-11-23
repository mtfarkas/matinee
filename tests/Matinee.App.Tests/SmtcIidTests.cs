using System.Security.Cryptography;
using System.Text;
using Matinee.App.Platform.Windows;

namespace Matinee.App.Tests;

/// <summary>The ButtonPressed handler's IID is hard-coded in <see cref="SystemMediaControls"/>; this derives it the way
/// WinRT does for a parameterized interface (SHA-1 over the WinRT namespace GUID and the type signature, as a version 5
/// UUID), so a typo there can't hide.</summary>
public class SmtcIidTests
{
    private const string Expected = "0557e996-7b23-5bae-aa81-ea0d671143a4";

    [Fact]
    public void TheButtonPressedHandlerIidMatchesItsSignature()
    {
        const string signature =
            "pinterface({9de1c534-6ae1-11e0-84e1-18a905bcc53f};" +
            "rc(Windows.Media.SystemMediaTransportControls;{99fa3ff4-1742-42a6-902e-087d41f965ec});" +
            "rc(Windows.Media.SystemMediaTransportControlsButtonPressedEventArgs;{b7f47116-a56f-4dc8-9e11-92031f4a87c2}))";

        Assert.Equal(new Guid(Expected), ParameterizedIid(signature));
        if (OperatingSystem.IsWindows()) Assert.Equal(new Guid(Expected), SystemMediaControls.IidButtonPressedHandler);
    }

    private static Guid ParameterizedIid(string signature)
    {
        byte[] wrtNamespace = [0x11, 0xf4, 0x7a, 0xd5, 0x7b, 0x73, 0x42, 0xc0, 0xab, 0xae, 0x87, 0x8b, 0x1e, 0x16, 0xad, 0xee];
#pragma warning disable CA5350 // SHA-1 is what the WinRT type system specifies here, not a security use
        var hash = SHA1.HashData([.. wrtNamespace, .. Encoding.UTF8.GetBytes(signature)]);
#pragma warning restore CA5350
        hash[6] = (byte)((hash[6] & 0x0f) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }
}
