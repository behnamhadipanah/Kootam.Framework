namespace Kootam.Caching.Abstractions;

/// <summary>
/// Value of an atomic counter and the time left before the key expires.
/// </summary>
/// <param name="Value">Current counter value.</param>
/// <param name="RemainingTtl">Remaining time to live, or null when the key has no expiry.</param>
public readonly record struct CounterResult(long Value, TimeSpan? RemainingTtl);
