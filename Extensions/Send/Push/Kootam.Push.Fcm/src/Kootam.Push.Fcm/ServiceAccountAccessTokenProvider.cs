using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Kootam.Push.Fcm;

/// <summary>Exchanges a service-account JWT for a Google OAuth access token.</summary>
public sealed class ServiceAccountAccessTokenProvider : IFcmAccessTokenProvider
{
    private const string Scope = "https://www.googleapis.com/auth/firebase.messaging";
    private readonly IHttpClientFactory httpClientFactory;
    private readonly FcmOptions options;
    private readonly SemaphoreSlim gate = new(1, 1);
    private string? cached;
    private DateTimeOffset expiresAt;

    public ServiceAccountAccessTokenProvider(IHttpClientFactory httpClientFactory, IOptions<FcmOptions> options)
    {
        this.httpClientFactory = httpClientFactory;
        this.options = options.Value;
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        if (cached is not null && DateTimeOffset.UtcNow < expiresAt)
            return cached;

        await gate.WaitAsync(cancellationToken);
        try
        {
            if (cached is not null && DateTimeOffset.UtcNow < expiresAt)
                return cached;

            using var account = JsonDocument.Parse(options.ServiceAccountJson);
            var email = account.RootElement.GetProperty("client_email").GetString()
                ?? throw new InvalidOperationException("Service account client_email is missing.");
            var privateKey = account.RootElement.GetProperty("private_key").GetString()
                ?? throw new InvalidOperationException("Service account private_key is missing.");
            var tokenUri = account.RootElement.TryGetProperty("token_uri", out var uri)
                ? uri.GetString() ?? "https://oauth2.googleapis.com/token"
                : "https://oauth2.googleapis.com/token";

            var now = DateTimeOffset.UtcNow;
            var assertion = Sign(email, tokenUri, privateKey, now);
            var client = httpClientFactory.CreateClient("fcm");
            using var response = await client.PostAsync(
                tokenUri,
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                    ["assertion"] = assertion
                }),
                cancellationToken);
            response.EnsureSuccessStatusCode();
            var token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken)
                ?? throw new InvalidOperationException("Google token response was empty.");
            cached = token.access_token;
            expiresAt = now.AddSeconds(Math.Max(60, token.expires_in - 60));
            return cached;
        }
        finally
        {
            gate.Release();
        }
    }

    private static string Sign(string email, string audience, string privateKey, DateTimeOffset now)
    {
        var header = Base64Url("{\"alg\":\"RS256\",\"typ\":\"JWT\"}");
        var payload = Base64Url(JsonSerializer.Serialize(new
        {
            iss = email,
            scope = Scope,
            aud = audience,
            iat = now.ToUnixTimeSeconds(),
            exp = now.AddMinutes(55).ToUnixTimeSeconds()
        }));
        var input = Encoding.ASCII.GetBytes(header + "." + payload);
        using var rsa = RSA.Create();
        rsa.ImportFromPem(privateKey);
        var signature = rsa.SignData(input, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return header + "." + payload + "." + Base64Url(signature);
    }

    private static string Base64Url(string value) => Base64Url(Encoding.UTF8.GetBytes(value));

    private static string Base64Url(byte[] value)
        => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class TokenResponse
    {
        public string access_token { get; set; } = string.Empty;
        public int expires_in { get; set; }
    }
}
