using Microsoft.Extensions.Options;

namespace Kootam.Payments.Flonixo;

/// <summary>
/// Verifies and parses incoming Flonixo webhooks with the secret from <see cref="FlonixoOptions.WebhookSecret"/>.
/// Pass the raw request body, before anything parses it.
/// </summary>
public sealed class FlonixoWebhookReceiver
{
    private readonly IOptions<FlonixoOptions> options;

    /// <summary>Creates a receiver that reads the secret from <paramref name="options"/>.</summary>
    public FlonixoWebhookReceiver(IOptions<FlonixoOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        this.options = options;
    }

    /// <summary>
    /// Checks the <c>Flonixo-Signature</c> header and returns the event.
    /// Throws <see cref="FlonixoSignatureException"/> when the signature is missing, wrong or too old.
    /// </summary>
    public WebhookEvent Receive(ReadOnlySpan<byte> rawBody, string? signatureHeader) =>
        FlonixoWebhooks.ConstructEvent(rawBody, signatureHeader, Secret());

    /// <summary>Reads <paramref name="body"/> to the end, then behaves like <see cref="Receive(ReadOnlySpan{byte}, string?)"/>.</summary>
    public async Task<WebhookEvent> ReceiveAsync(Stream body, string? signatureHeader, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        using var buffer = new MemoryStream();
        await body.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        return Receive(buffer.ToArray(), signatureHeader);
    }

    private string Secret()
    {
        var secret = options.Value.WebhookSecret;
        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new InvalidOperationException($"{FlonixoOptions.SectionName}:{nameof(FlonixoOptions.WebhookSecret)} is not set.");
        }

        return secret;
    }
}
