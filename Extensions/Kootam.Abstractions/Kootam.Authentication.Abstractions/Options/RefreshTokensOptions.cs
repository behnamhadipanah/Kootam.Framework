namespace Kootam.Authentication.Abstractions.Options;

/// <summary>Refresh-token family settings. Section name is <c>RefreshTokens</c>.</summary>
public sealed class RefreshTokensOptions
{
    public const string SectionName = "RefreshTokens";

    /// <summary>
    /// Seconds after a rotation during which presenting that same token again returns the already issued child
    /// and does not revoke the family. Outside this window, reuse revokes the family. Zero disables the window.
    /// </summary>
    public int ReuseLeewaySeconds { get; set; } = 30;
}
