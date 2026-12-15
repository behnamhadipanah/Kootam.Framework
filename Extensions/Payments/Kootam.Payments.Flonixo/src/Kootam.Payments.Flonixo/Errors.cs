using System.Net;

namespace Kootam.Payments.Flonixo;

/// <summary>Every error the SDK throws derives from this.</summary>
public class FlonixoException : Exception
{
    /// <summary>Creates the exception.</summary>
    public FlonixoException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>The API could not be reached, or did not answer in time, after all retries.</summary>
public sealed class FlonixoConnectionException(string message, Exception? innerException)
    : FlonixoException(message, innerException);

/// <summary>A webhook's signature or timestamp did not check out. Respond 400 and drop the body.</summary>
public sealed class FlonixoSignatureException(string message)
    : FlonixoException(message);

/// <summary>
/// The API answered with an error status. <see cref="Code"/> is the machine-readable reason when
/// the API sent one (for example <c>idempotency_key_reused</c>); <see cref="Exception.Message"/>
/// is always set.
/// </summary>
public class FlonixoApiException : FlonixoException
{
    /// <summary>Creates the exception.</summary>
    public FlonixoApiException(HttpStatusCode statusCode, string message, string? code, IReadOnlyDictionary<string, string[]>? errors, string? correlationId)
        : base(message)
    {
        StatusCode = statusCode;
        Code = code;
        Errors = errors ?? new Dictionary<string, string[]>();
        CorrelationId = correlationId;
    }

    /// <summary>The HTTP status.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>The machine-readable reason, if the API gave one.</summary>
    public string? Code { get; }

    /// <summary>Field errors from request validation, keyed by field name. Empty otherwise.</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    /// <summary>The request's correlation id, if the API returned one. Quote it to support.</summary>
    public string? CorrelationId { get; }
}

/// <summary>400: the request was refused as invalid. See <see cref="FlonixoApiException.Errors"/>.</summary>
public sealed class FlonixoValidationException(HttpStatusCode statusCode, string message, string? code, IReadOnlyDictionary<string, string[]>? errors, string? correlationId)
    : FlonixoApiException(statusCode, message, code, errors, correlationId);

/// <summary>401: the API key is missing, wrong, expired or revoked.</summary>
public sealed class FlonixoAuthenticationException(HttpStatusCode statusCode, string message, string? code, string? correlationId)
    : FlonixoApiException(statusCode, message, code, null, correlationId);

/// <summary>403: the key does not have the scope this call needs.</summary>
public sealed class FlonixoPermissionException(HttpStatusCode statusCode, string message, string? code, string? correlationId)
    : FlonixoApiException(statusCode, message, code, null, correlationId);

/// <summary>404: no such resource in this workspace (or the key cannot see it).</summary>
public sealed class FlonixoNotFoundException(HttpStatusCode statusCode, string message, string? code, string? correlationId)
    : FlonixoApiException(statusCode, message, code, null, correlationId);

/// <summary>
/// 409: the request conflicts with the current state. <see cref="IsIdempotencyKeyReused"/> means
/// the idempotency key was already used for a different request.
/// </summary>
public sealed class FlonixoConflictException(HttpStatusCode statusCode, string message, string? code, string? correlationId)
    : FlonixoApiException(statusCode, message, code, null, correlationId)
{
    /// <summary>The idempotency key was already used with a different request body.</summary>
    public bool IsIdempotencyKeyReused => Code == "idempotency_key_reused";
}

/// <summary>410: the path has passed its sunset date. Move to the newer API version.</summary>
public sealed class FlonixoGoneException(HttpStatusCode statusCode, string message, string? code, string? correlationId)
    : FlonixoApiException(statusCode, message, code, null, correlationId);

/// <summary>429: too many requests, still refused after the SDK's retries.</summary>
public sealed class FlonixoRateLimitException(HttpStatusCode statusCode, string message, string? code, string? correlationId)
    : FlonixoApiException(statusCode, message, code, null, correlationId);

/// <summary>5xx: the API failed, still failing after the SDK's retries.</summary>
public sealed class FlonixoServerException(HttpStatusCode statusCode, string message, string? code, string? correlationId)
    : FlonixoApiException(statusCode, message, code, null, correlationId);
