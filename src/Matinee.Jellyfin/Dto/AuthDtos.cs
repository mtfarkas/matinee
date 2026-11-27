namespace Matinee.Jellyfin.Dto;

internal sealed record AuthenticateByNameRequest(string Username, string Pw)
{
    public override string ToString() => $"{nameof(AuthenticateByNameRequest)} {{ Username = {Username}, Pw = *** }}";
}

internal sealed record QuickConnectAuthenticateRequest(string Secret)
{
    public override string ToString() => $"{nameof(QuickConnectAuthenticateRequest)} {{ Secret = *** }}";
}

internal sealed record AuthenticationResultDto(UserDto? User, string? AccessToken);

internal sealed record UserDto(string? Id, string? Name);

internal sealed record QuickConnectResultDto(string? Secret, string? Code, bool Authenticated);
