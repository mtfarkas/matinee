namespace Matinee.Core.Account;

/// <summary>The signed-in account, minus the token (which lives in an <see cref="ISecretStore"/>).</summary>
public sealed record SavedAccount(Uri ServerUri, string ServerName, string UserId, string UserName);

internal sealed record DeviceIdentity(string DeviceId);
