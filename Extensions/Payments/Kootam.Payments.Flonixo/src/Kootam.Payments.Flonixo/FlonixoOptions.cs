namespace Kootam.Payments.Flonixo;

/// <summary>
/// Flonixo settings bound from configuration. Section name is <c>Flonixo</c>.
/// Keep <see cref="ApiKey"/> and <see cref="WebhookSecret"/> in a secret store, never in source control.
/// </summary>
public sealed class FlonixoOptions
{
    /// <summary>The configuration section, <c>Flonixo</c>.</summary>
    public const string SectionName = "Flonixo";

    /// <summary>The workspace API key (<c>flx_...</c>). Server side only.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>The business workspace the key belongs to.</summary>
    public Guid WorkspaceId { get; set; }

    /// <summary>The sandbox or live API address. The client adds <c>/api/v1/...</c> itself.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>The webhook signing secret (<c>whsec_...</c>). Needed only to receive webhooks.</summary>
    public string WebhookSecret { get; set; } = string.Empty;

    /// <summary>Retries for requests that are safe to repeat. Default 2.</summary>
    public int MaxRetries { get; set; } = 2;

    /// <summary>Timeout of one HTTP attempt. Default 30 s.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    internal FlonixoClientOptions ToClientOptions(Action<FlonixoDeprecationNotice>? onDeprecation)
    {
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var baseAddress))
        {
            throw new InvalidOperationException($"{SectionName}:{nameof(BaseUrl)} must be an absolute URL.");
        }

        return new FlonixoClientOptions
        {
            ApiKey = ApiKey,
            WorkspaceId = WorkspaceId,
            BaseAddress = baseAddress,
            MaxRetries = MaxRetries,
            OnDeprecation = onDeprecation
        };
    }
}
