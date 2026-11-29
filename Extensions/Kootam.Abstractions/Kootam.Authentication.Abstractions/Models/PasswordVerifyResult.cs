namespace Kootam.Authentication.Abstractions.Models;

public enum PasswordVerifyStatus
{
    Success = 1,
    Failed = 2,
    Locked = 3
}

/// <summary>Outcome of checking a password, including lockout.</summary>
public sealed record PasswordVerifyResult(PasswordVerifyStatus Status)
{
    public bool Succeeded => Status == PasswordVerifyStatus.Success;
}
