namespace Kootam.Outbox;

/// <summary>Recognizes a unique or primary-key violation from the database provider.</summary>
public interface IUniqueViolationDetector
{
    /// <summary>True when <paramref name="exception"/> is a unique or primary-key violation.</summary>
    bool IsUniqueViolation(Exception exception);
}
