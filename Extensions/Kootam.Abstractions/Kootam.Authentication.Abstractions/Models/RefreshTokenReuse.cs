namespace Kootam.Authentication.Abstractions.Models;

/// <summary>Decides whether a second presentation of a just-rotated refresh token is still inside the grace window.</summary>
public static class RefreshTokenReuse
{
    /// <summary>
    /// True when <paramref name="leewaySeconds"/> is positive and <paramref name="utcNow"/> is within that many seconds of <paramref name="revokedAtUtc"/>.
    /// </summary>
    public static bool IsWithinLeeway(DateTime revokedAtUtc, DateTime utcNow, int leewaySeconds)
    {
        if (leewaySeconds <= 0)
            return false;

        var elapsed = ToUtc(utcNow) - ToUtc(revokedAtUtc);
        return elapsed <= TimeSpan.FromSeconds(leewaySeconds);
    }

    private static DateTime ToUtc(DateTime value)
        => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
}
