namespace Kootam.Payments.Flonixo;

/// <summary>Settings for <see cref="FlonixoClient"/>.</summary>
public sealed class FlonixoClientOptions
{
    /// <summary>
    /// A workspace API key (<c>flx_...</c>). Keep it on your server: it must never reach a browser
    /// or a mobile app. A sandbox key only works against the sandbox deployment.
    /// </summary>
    public required string ApiKey { get; init; }

    /// <summary>The business workspace the key belongs to.</summary>
    public required Guid WorkspaceId { get; init; }

    /// <summary>
    /// The deployment to call, for example your sandbox or live API address. The SDK adds
    /// <c>/api/v1/...</c> itself.
    /// </summary>
    public required Uri BaseAddress { get; init; }

    /// <summary>
    /// How many times a request that is safe to repeat is retried after a network error, a
    /// timeout, 408, 429 or a 5xx response. Reads are always safe; creates are safe because they
    /// carry an idempotency key. Default 2.
    /// </summary>
    public int MaxRetries { get; init; } = 2;

    /// <summary>The first retry delay; it doubles on each retry, with jitter. Default 500 ms.</summary>
    public TimeSpan InitialRetryDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>The longest delay the SDK waits for, even if <c>Retry-After</c> asks for more. Default 30 s.</summary>
    public TimeSpan MaxRetryDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Called when a response says that the path is deprecated (<c>Deprecation</c> and
    /// <c>Sunset</c> headers). Use it to log a warning before the path returns 410.
    /// </summary>
    public Action<FlonixoDeprecationNotice>? OnDeprecation { get; init; }

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(ApiKey) || !ApiKey.StartsWith("flx_", StringComparison.Ordinal))
        {
            throw new ArgumentException("The API key must be a Flonixo key (flx_...).", nameof(ApiKey));
        }

        if (WorkspaceId == Guid.Empty)
        {
            throw new ArgumentException("The workspace id is required.", nameof(WorkspaceId));
        }

        if (BaseAddress is null || !BaseAddress.IsAbsoluteUri)
        {
            throw new ArgumentException("The base address must be an absolute URI.", nameof(BaseAddress));
        }

        if (BaseAddress.Scheme != Uri.UriSchemeHttps && !BaseAddress.IsLoopback)
        {
            throw new ArgumentException("The base address must use HTTPS (plain HTTP is allowed for localhost only).", nameof(BaseAddress));
        }

        if (MaxRetries is < 0 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxRetries), "Use 0 to 10 retries.");
        }
    }
}

/// <summary>A deprecation announced by the API on a response.</summary>
/// <param name="Path">The request path that is deprecated.</param>
/// <param name="DeprecatedAt">When it was deprecated, from the <c>Deprecation</c> header.</param>
/// <param name="Sunset">When it stops working, from the <c>Sunset</c> header.</param>
/// <param name="Link">The notice, from the <c>Link</c> header with <c>rel="deprecation"</c>.</param>
public sealed record FlonixoDeprecationNotice(string Path, DateTimeOffset? DeprecatedAt, DateTimeOffset? Sunset, string? Link);
