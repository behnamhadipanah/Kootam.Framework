using Kootam.Authentication.Abstractions.Models;

namespace Kootam.Authentication.Abstractions.Services;

public enum LoginRequirement
{
    Otp = 1,
    PasswordAllowed = 2
}

/// <summary>Decides whether this login may use a password.</summary>
public interface ILoginPolicy
{
    LoginRequirement Evaluate(LoginContext context);
}
