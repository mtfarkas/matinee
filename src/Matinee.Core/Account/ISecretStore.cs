namespace Matinee.Core.Account;

/// <summary>Where the access token is kept (Windows: DPAPI). Platform code implements it; Core never sees how.</summary>
public interface ISecretStore
{
    /// <summary>The stored token, or null when there is none or it can't be read (corrupt, another user).</summary>
    string? ReadToken();

    void WriteToken(string token);

    void DeleteToken();
}
