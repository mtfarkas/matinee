namespace Matinee.Core.Account;

/// <summary>Where the access token is kept (Windows: DPAPI; Linux: the desktop keyring). Platform code implements it;
/// Core never sees how.</summary>
public interface ISecretStore
{
    /// <summary>Why the token can't be kept between runs (no keyring), shown on the login screen; null when it can.</summary>
    string? UnavailableNotice => null;

    /// <summary>The stored token, or null when there is none or it can't be read (corrupt, another user).</summary>
    string? ReadToken();

    void WriteToken(string token);

    void DeleteToken();
}
