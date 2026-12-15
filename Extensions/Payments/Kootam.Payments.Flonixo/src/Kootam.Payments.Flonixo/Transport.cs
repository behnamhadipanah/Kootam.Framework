using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Kootam.Payments.Flonixo;

/// <summary>
/// Sends requests, retries the ones that are safe to repeat, and turns error responses into
/// typed exceptions. The API key goes in a header on each request and is never logged or put
/// in an exception.
/// </summary>
internal sealed partial class Transport(HttpClient http, FlonixoClientOptions options, Func<double> random)
{
    internal const string ApiKeyHeader = "X-Flonixo-Api-Key";
    internal const string IdempotencyHeader = "Idempotency-Key";
    internal static readonly string UserAgent = $"flonixo-dotnet/{typeof(Transport).Assembly.GetName().Version?.ToString(3) ?? "0"}";

    public Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
        => SendAsync<T>(HttpMethod.Get, path, null, null, cancellationToken);

    public Task<T> PostAsync<T>(string path, object body, string idempotencyKey, CancellationToken cancellationToken)
        => SendAsync<T>(HttpMethod.Post, path, body, idempotencyKey, cancellationToken);

    /// <summary>A PUT sets a whole value, so it can be repeated like a read.</summary>
    public Task<T> PutAsync<T>(string path, object body, CancellationToken cancellationToken)
        => SendAsync<T>(HttpMethod.Put, path, body, null, cancellationToken);

    public Task<T> DeleteAsync<T>(string path, CancellationToken cancellationToken)
        => SendAsync<T>(HttpMethod.Delete, path, null, null, cancellationToken);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, string? idempotencyKey, CancellationToken cancellationToken)
    {
        var uri = new Uri(options.BaseAddress, path);
        var payload = body is null ? null : JsonSerializer.SerializeToUtf8Bytes(body, body.GetType(), FlonixoJson.Api);

        // A read, a PUT and a DELETE can always be repeated. A create can be repeated only because it
        // carries an idempotency key: the server returns the first result instead of creating a second one.
        var retryable = method != HttpMethod.Post || idempotencyKey is not null;
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, uri);
            request.Headers.TryAddWithoutValidation(ApiKeyHeader, options.ApiKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            if (idempotencyKey is not null)
            {
                request.Headers.TryAddWithoutValidation(IdempotencyHeader, idempotencyKey);
            }

            if (payload is not null)
            {
                request.Content = new ByteArrayContent(payload);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
            }

            HttpResponseMessage response;
            try
            {
                response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                if (retryable && attempt < options.MaxRetries)
                {
                    await Task.Delay(Backoff(attempt, null), cancellationToken).ConfigureAwait(false);
                    continue;
                }

                throw new FlonixoConnectionException($"The Flonixo API could not be reached ({method} {uri.AbsolutePath}).", exception);
            }

            using (response)
            {
                ReportDeprecation(response, uri.AbsolutePath);
                if (response.IsSuccessStatusCode)
                {
                    return await ReadDataAsync<T>(response, cancellationToken).ConfigureAwait(false);
                }

                if (retryable && attempt < options.MaxRetries && IsTransient(response.StatusCode))
                {
                    await Task.Delay(Backoff(attempt, response.Headers.RetryAfter), cancellationToken).ConfigureAwait(false);
                    continue;
                }

                throw await ErrorAsync(response, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    internal static bool IsTransient(HttpStatusCode status)
        => status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
            or HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway
            or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    internal TimeSpan Backoff(int attempt, RetryConditionHeaderValue? retryAfter)
    {
        var wait = retryAfter?.Delta
            ?? (retryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : (TimeSpan?)null)
            ?? TimeSpan.FromMilliseconds(options.InitialRetryDelay.TotalMilliseconds * Math.Pow(2, attempt) * (0.5 + random()));
        if (wait < TimeSpan.Zero)
        {
            wait = TimeSpan.Zero;
        }

        return wait > options.MaxRetryDelay ? options.MaxRetryDelay : wait;
    }

    private static async Task<T> ReadDataAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var document = JsonDocument.Parse(bytes);
            if (document.RootElement.TryGetProperty("data", out var data) && data.ValueKind != JsonValueKind.Null)
            {
                return data.Deserialize<T>(FlonixoJson.Api)
                    ?? throw new FlonixoException("The Flonixo API returned an empty result.");
            }
        }
        catch (JsonException exception)
        {
            throw new FlonixoException("The Flonixo API returned a response the SDK could not read.", exception);
        }

        throw new FlonixoException("The Flonixo API returned a response without data.");
    }

    internal static async Task<FlonixoApiException> ErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = response.StatusCode;
        var correlationId = response.Headers.TryGetValues("X-Correlation-Id", out var values) ? values.FirstOrDefault() : null;
        string? message = null;
        Dictionary<string, string[]>? errors = null;
        var text = response.Content is null ? string.Empty : await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(text))
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    // The API's envelope: { "success": false, "message": "..." }
                    if (root.TryGetProperty("message", out var envelopeMessage) && envelopeMessage.ValueKind == JsonValueKind.String)
                    {
                        message = envelopeMessage.GetString();
                    }

                    // Request validation (RFC 9457 problem details): { "title": "...", "errors": { ... } }
                    if (message is null && root.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
                    {
                        message = title.GetString();
                    }

                    if (root.TryGetProperty("errors", out var fieldErrors) && fieldErrors.ValueKind == JsonValueKind.Object)
                    {
                        errors = fieldErrors.EnumerateObject().ToDictionary(
                            item => item.Name,
                            item => item.Value.ValueKind == JsonValueKind.Array
                                ? item.Value.EnumerateArray().Select(entry => entry.ToString()).ToArray()
                                : [item.Value.ToString()]);
                    }
                }
            }
            catch (JsonException)
            {
                // Not JSON (for example a proxy's error page). The status still tells the caller what happened.
            }
        }

        var code = message is not null && CodePattern().IsMatch(message) ? message : null;
        message ??= string.Create(CultureInfo.InvariantCulture, $"The Flonixo API returned {(int)status} {response.ReasonPhrase}.");
        return status switch
        {
            HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => new FlonixoValidationException(status, message, code, errors, correlationId),
            HttpStatusCode.Unauthorized => new FlonixoAuthenticationException(status, message, code, correlationId),
            HttpStatusCode.Forbidden => new FlonixoPermissionException(status, message, code, correlationId),
            HttpStatusCode.NotFound => new FlonixoNotFoundException(status, message, code, correlationId),
            HttpStatusCode.Conflict => new FlonixoConflictException(status, message, code, correlationId),
            HttpStatusCode.Gone => new FlonixoGoneException(status, message, code, correlationId),
            HttpStatusCode.TooManyRequests => new FlonixoRateLimitException(status, message, code, correlationId),
            >= HttpStatusCode.InternalServerError => new FlonixoServerException(status, message, code, correlationId),
            _ => new FlonixoApiException(status, message, code, errors, correlationId)
        };
    }

    private void ReportDeprecation(HttpResponseMessage response, string path)
    {
        if (options.OnDeprecation is null || !response.Headers.TryGetValues("Deprecation", out var deprecation))
        {
            return;
        }

        DateTimeOffset? deprecatedAt = null;
        var value = deprecation.FirstOrDefault()?.Trim();
        if (value is { Length: > 1 } && value[0] == '@' && long.TryParse(value.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            deprecatedAt = DateTimeOffset.FromUnixTimeSeconds(seconds);
        }

        DateTimeOffset? sunset = response.Headers.TryGetValues("Sunset", out var sunsetValues)
            && DateTimeOffset.TryParse(sunsetValues.FirstOrDefault(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
                ? parsed
                : null;
        string? link = null;
        if (response.Headers.TryGetValues("Link", out var links))
        {
            var match = links.SelectMany(item => item.Split(','))
                .FirstOrDefault(item => item.Contains("rel=\"deprecation\"", StringComparison.OrdinalIgnoreCase));
            link = match?.Split(';')[0].Trim().Trim('<', '>');
        }

        options.OnDeprecation(new FlonixoDeprecationNotice(path, deprecatedAt, sunset, link));
    }

    [GeneratedRegex("^[a-z][a-z0-9_]*$")]
    private static partial Regex CodePattern();

    internal static string NewIdempotencyKey() => "sdk_" + Guid.NewGuid().ToString("N");

    internal static string Escape(string segment) => Uri.EscapeDataString(segment);
}
