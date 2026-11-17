namespace Matinee.Jellyfin;

/// <summary>Identifies this app instance to the server (shown under the user's devices).</summary>
public sealed record JellyfinClientInfo(string DeviceName, string DeviceId, string Version);
