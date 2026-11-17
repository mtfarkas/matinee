namespace Matinee.Jellyfin;

public sealed record JellyfinSession(Uri ServerUri, string UserId, string AccessToken);

public sealed record QuickConnectCode(string Secret, string Code);
