namespace Matinee.Jellyfin.Dto;

internal sealed record AuthenticateByNameRequest(string Username, string Pw);

internal sealed record QuickConnectAuthenticateRequest(string Secret);

internal sealed record AuthenticationResultDto(UserDto? User, string? AccessToken);

internal sealed record UserDto(string? Id);

internal sealed record QuickConnectResultDto(string? Secret, string? Code, bool Authenticated);
