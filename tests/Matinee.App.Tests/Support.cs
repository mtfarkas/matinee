using CommunityToolkit.Mvvm.ComponentModel;
using Matinee.App.Navigation;
using Matinee.Core.Account;

namespace Matinee.App.Tests;

/// <summary>An <see cref="ISecretStore"/> in memory.</summary>
public sealed class InMemorySecretStore(string? token = null) : ISecretStore
{
    public string? Token { get; private set; } = token;
    public string? ReadToken() => Token;
    public void WriteToken(string token) => Token = token;
    public void DeleteToken() => Token = null;
}

/// <summary>An <see cref="ISecretStore"/> whose writes and deletes fail (DPAPI or disk trouble).</summary>
public sealed class FailingSecretStore(string? token = null) : ISecretStore
{
    public string? ReadToken() => token;
    public void WriteToken(string value) => throw new System.Security.Cryptography.CryptographicException("DPAPI failed");
    public void DeleteToken() => throw new IOException("token.bin is locked");
}

/// <summary>An <see cref="ISecretStore"/> with no keyring behind it (Linux without a Secret Service).</summary>
public sealed class UnavailableSecretStore(string notice) : ISecretStore
{
    public string? UnavailableNotice => notice;
    public string? ReadToken() => null;
    public void WriteToken(string token) { }
    public void DeleteToken() { }
}

/// <summary>A temp data directory, deleted on dispose.</summary>
public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "matinee-tests", Guid.NewGuid().ToString("N"));

    public TempDir() => Directory.CreateDirectory(Path);

    public void Dispose()
    {
        if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
    }
}

/// <summary>A <see cref="RootViewModel"/> whose login/shell factories count calls and record the login message.</summary>
public sealed class RootProbe
{
    private sealed class Screen : ObservableObject;

    public int LoginShown;
    public int ShellShown;
    public string? LastLoginMessage;

    public RootViewModel Root { get; }

    public RootProbe() => Root = new RootViewModel(
        message =>
        {
            Interlocked.Increment(ref LoginShown);
            LastLoginMessage = message;
            return new Screen();
        },
        () =>
        {
            Interlocked.Increment(ref ShellShown);
            return new Screen();
        },
        TimeProvider.System);
}
