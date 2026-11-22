namespace Matinee.App.Features.Player;

/// <summary>Where the player's video goes: what <see cref="PlayerView"/> hands to <see cref="PlayerViewModel.StartWithAsync"/>.</summary>
public abstract record VideoTarget;

/// <summary>Windows: the native child window mpv draws into itself (D3D11).</summary>
public sealed record NativeWindowTarget(nint Handle) : VideoTarget;

/// <summary>Linux: the OpenGL view mpv renders into through its render API.</summary>
public sealed record GlVideoTarget(MpvGlView View) : VideoTarget;
