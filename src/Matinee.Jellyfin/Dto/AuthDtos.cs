using System.Text;

namespace Matinee.Jellyfin.Dto;

internal sealed record AuthenticateByNameRequest(string Username, string Pw)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Username = {Username}, Pw = ***");
        return true;
    }
}

internal sealed record QuickConnectAuthenticateRequest(string Secret)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Secret = ***");
        return true;
    }
}

internal sealed record AuthenticationResultDto(UserDto? User, string? AccessToken);

internal sealed record UserDto(string? Id, string? Name);

internal sealed record QuickConnectResultDto(string? Secret, string? Code, bool Authenticated);
