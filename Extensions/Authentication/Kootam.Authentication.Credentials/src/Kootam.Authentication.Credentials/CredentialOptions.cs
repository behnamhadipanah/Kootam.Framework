namespace Kootam.Authentication.Credentials;

/// <summary>Password rules and lockout. Section name is <c>Credentials</c>.</summary>
public sealed class CredentialOptions
{
    public const string SectionName = "Credentials";

    public int MinLength { get; set; } = 8;

    public int MaxFailedAttempts { get; set; } = 5;

    public int LockoutMinutes { get; set; } = 15;

    public int OtpGrantMinutes { get; set; } = 10;
}
