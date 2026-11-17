using Matinee.Core.Settings;
using Matinee.Core.Storage;

namespace Matinee.Core.Account;

/// <summary><c>account.json</c> (the signed-in account) and <c>device.json</c> (this install's device id, which
/// outlives sign-outs so the server keeps seeing the same device).</summary>
public sealed class AccountStore(string dataDirectory)
{
    private readonly Lock _gate = new();
    private string? _deviceId;

    private string AccountPath => Path.Combine(dataDirectory, "account.json");
    private string DevicePath => Path.Combine(dataDirectory, "device.json");

    public string DeviceId
    {
        get
        {
            lock (_gate)
            {
                if (_deviceId is not null) return _deviceId;
                var stored = AtomicJsonFile.Read(DevicePath, SettingsJsonContext.Default.DeviceIdentity)?.DeviceId;
                if (string.IsNullOrWhiteSpace(stored))
                {
                    stored = Guid.NewGuid().ToString("N");
                    AtomicJsonFile.Write(DevicePath, new DeviceIdentity(stored), SettingsJsonContext.Default.DeviceIdentity);
                }
                return _deviceId = stored;
            }
        }
    }

    /// <summary>The saved account, or null when none is saved or the file is unusable.</summary>
    public SavedAccount? Load() => AtomicJsonFile.Read(AccountPath, SettingsJsonContext.Default.SavedAccount);

    public Task SaveAsync(SavedAccount account, CancellationToken ct) =>
        AtomicJsonFile.WriteAsync(AccountPath, account, SettingsJsonContext.Default.SavedAccount, ct);

    public void Delete()
    {
        try
        {
            File.Delete(AccountPath);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }
}
