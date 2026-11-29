namespace Kootam.Authentication.Abstractions.Models;

/// <summary>Outcome of setting or changing a password.</summary>
public sealed record CredentialResult(bool Succeeded, string? Error)
{
    public static CredentialResult Success() => new(true, null);

    public static CredentialResult Fail(string error) => new(false, error);
}
