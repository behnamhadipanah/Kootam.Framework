using System.Security.Cryptography;
using System.Text;
using Kootam.Authentication.Abstractions.Enums;
using Kootam.Authentication.Abstractions.Models;
using Kootam.Authentication.Abstractions.Options;
using Kootam.Authentication.Abstractions.Services;
using Kootam.Caching.Abstractions;
using Kootam.Authentication.SignIn.Models;
using Kootam.Email;
using Kootam.Sms;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kootam.Authentication.SignIn.Services;

public sealed class ContactOtpService(
    ICacheStore cache,
    IAtomicCounter counters,
    IDistributedLock locks,
    IContactOtpCodeGenerator codeGenerator,
    IOptions<SignInOptions> options,
    IOptions<EmailOptions> emailOptions,
    TimeProvider timeProvider,
    ILogger<ContactOtpService> logger,
    IEmailDocumentRenderer? emailRenderer = null,
    IEmailSender? emailSender = null,
    ISmsOtpSender? smsSender = null) : IContactOtpService
{
    public Task<ContactOtpResult> RequestAsync(
        ContactOtpPurpose purpose,
        string destination,
        CancellationToken cancellationToken = default)
        => RequestAsync(purpose, destination, null, cancellationToken);

    public async Task<ContactOtpResult> RequestAsync(
        ContactOtpPurpose purpose,
        string destination,
        ContactOtpRequestContext? context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var settings = options.Value;
        if (!settings.IsEnabled(purpose))
            return ContactOtpResult.Fail(ContactOtpStatus.Disabled);

        if (!ContactAddress.TryNormalize(purpose, destination, out var normalized))
            return ContactOtpResult.Fail(ContactOtpStatus.InvalidDestination);

        ILockHandle? cooldown = null;
        if (settings.ResendCooldownSeconds > 0)
        {
            var ttl = TimeSpan.FromSeconds(settings.ResendCooldownSeconds);
            cooldown = await locks.TryAcquireAsync(CooldownKey(purpose, normalized), ttl, cancellationToken);
            if (cooldown is null)
                return ContactOtpResult.Fail(ContactOtpStatus.CooldownActive, ttl);
        }

        var window = TimeSpan.FromMinutes(Math.Max(1, settings.RequestWindowMinutes));
        var limited = await LimitAsync(WindowKey(purpose, normalized), window, Math.Max(1, settings.MaxRequestsPerWindow), cancellationToken)
            ?? await LimitAsync(DailyKey(purpose, normalized), TimeSpan.FromDays(1), Math.Max(1, settings.MaxRequestsPerDayPerDestination), cancellationToken)
            ?? await LimitAsync(IpKey(context?.Ip), window, Math.Max(1, settings.MaxRequestsPerWindowPerIp), cancellationToken)
            ?? await LimitAsync(DeviceKey(context?.DeviceId), window, Math.Max(1, settings.MaxRequestsPerWindowPerDevice), cancellationToken);
        if (limited is not null)
        {
            if (cooldown is not null)
                await cooldown.DisposeAsync();
            return limited;
        }

        var plainCode = codeGenerator.Generate(Math.Max(4, settings.Method(purpose).CodeLength));
        var lifetime = TimeSpan.FromMinutes(Math.Max(1, settings.Method(purpose).CodeExpirationMinutes));
        var expiresAt = timeProvider.GetUtcNow().Add(lifetime);
        var codeKey = CodeKey(purpose, normalized);
        await cache.SetAsync(
            codeKey,
            new ContactOtpCacheEntry(purpose, normalized, OtpCodeHasher.Hash(plainCode), expiresAt, 0),
            lifetime);
        await counters.ResetAsync(FailKey(purpose, normalized), cancellationToken);

        try
        {
            await SendAsync(purpose, normalized, plainCode, expiresAt, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await cache.RemoveAsync(codeKey);
            if (cooldown is not null)
                await cooldown.DisposeAsync();

            logger.LogWarning(
                "Contact OTP delivery failed for {Purpose}. ExceptionType={ExceptionType} Detail={Detail}",
                purpose,
                exception.GetType().Name,
                SafeDetail(exception.Message, plainCode));
            return ContactOtpResult.Fail(ContactOtpStatus.DeliveryFailed);
        }

        return ContactOtpResult.Success(normalized);
    }

    public Task<ContactOtpResult> VerifyAsync(
        ContactOtpPurpose purpose,
        string destination,
        string code,
        CancellationToken cancellationToken = default)
        => VerifyAsync(purpose, destination, code, null, cancellationToken);

    public async Task<ContactOtpResult> VerifyAsync(
        ContactOtpPurpose purpose,
        string destination,
        string code,
        ContactOtpVerifyContext? context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var settings = options.Value;
        if (!settings.IsEnabled(purpose))
            return ContactOtpResult.Fail(ContactOtpStatus.Disabled);

        if (!ContactAddress.TryNormalize(purpose, destination, out var normalized) || string.IsNullOrWhiteSpace(code))
            return ContactOtpResult.Fail(ContactOtpStatus.InvalidCode);

        if (context is not null)
        {
            var window = TimeSpan.FromMinutes(Math.Max(1, settings.RequestWindowMinutes));
            var limited = await LimitAsync(VerifyIpKey(context.Ip), window, Math.Max(1, settings.MaxVerificationsPerWindowPerIp), cancellationToken)
                ?? await LimitAsync(VerifyDeviceKey(context.DeviceId), window, Math.Max(1, settings.MaxVerificationsPerWindowPerDevice), cancellationToken);
            if (limited is not null)
                return limited;
        }

        var codeKey = CodeKey(purpose, normalized);
        var entry = await cache.GetAsync<ContactOtpCacheEntry>(codeKey);
        if (entry is null
            || entry.Purpose != purpose
            || !string.Equals(entry.Destination, normalized, StringComparison.Ordinal))
            return ContactOtpResult.Fail(ContactOtpStatus.InvalidCode);

        var now = timeProvider.GetUtcNow();
        if (entry.ExpiresAt <= now)
        {
            await cache.RemoveAsync(codeKey);
            return ContactOtpResult.Fail(ContactOtpStatus.InvalidCode);
        }

        var maxAttempts = Math.Max(1, settings.MaxVerificationAttempts);
        var failKey = FailKey(purpose, normalized);
        var remaining = entry.ExpiresAt - now;
        if (remaining < TimeSpan.FromSeconds(1))
            remaining = TimeSpan.FromSeconds(1);

        var failed = await counters.IncrementAsync(failKey, remaining, ct: cancellationToken);
        if (failed.Value > maxAttempts)
        {
            await cache.RemoveAsync(codeKey);
            return ContactOtpResult.Fail(ContactOtpStatus.RateLimited);
        }

        CodeComparisons++;
        if (!OtpCodeHasher.Verify(code.Trim(), entry.CodeHash))
            return ContactOtpResult.Fail(ContactOtpStatus.InvalidCode);

        var consumed = await TakeCodeAsync(codeKey, cancellationToken);
        if (consumed is null || !string.Equals(consumed.CodeHash, entry.CodeHash, StringComparison.Ordinal))
            return ContactOtpResult.Fail(ContactOtpStatus.InvalidCode);

        await counters.ResetAsync(failKey, cancellationToken);
        return ContactOtpResult.Success(normalized);
    }

    /// <summary>Number of code comparisons performed by this instance. Used by tests.</summary>
    internal int CodeComparisons { get; private set; }

    private async Task<ContactOtpCacheEntry?> TakeCodeAsync(string codeKey, CancellationToken cancellationToken)
    {
        if (cache is ICacheGetAndRemove atomic)
            return await atomic.GetAndRemoveAsync<ContactOtpCacheEntry>(codeKey);

        await using var hold = await locks.TryAcquireAsync(codeKey + ":consume", TimeSpan.FromSeconds(5), cancellationToken);
        if (hold is null)
            return null;

        var current = await cache.GetAsync<ContactOtpCacheEntry>(codeKey);
        if (current is not null)
            await cache.RemoveAsync(codeKey);

        return current;
    }

    private async Task SendAsync(
        ContactOtpPurpose purpose,
        string destination,
        string code,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        if (purpose == ContactOtpPurpose.MobileLogin)
        {
            if (smsSender is null)
                throw new InvalidOperationException("Call AddKootamSms before AddKootamSignIn when SignIn:MobileOtp is enabled.");

            await smsSender.SendOtpAsync(destination, code, cancellationToken);
            return;
        }

        if (emailRenderer is null || emailSender is null)
            throw new InvalidOperationException("Call AddKootamEmail before AddKootamSignIn when SignIn:EmailOtp is enabled.");

        var method = options.Value.EmailOtp;
        var minutes = Math.Max(1, (int)Math.Ceiling((expiresAt - timeProvider.GetUtcNow()).TotalMinutes));
        var document = emailRenderer.Render(new EmailCard(
            Subject: method.Subject,
            LogoUrl: emailOptions.Value.LogoUrl,
            Body: method.Body,
            Title: method.Subject,
            Highlight: code,
            Footer: string.IsNullOrWhiteSpace(method.Footer)
                ? $"This code expires in {minutes} minutes."
                : method.Footer));
        await emailSender.SendAsync(destination, document, cancellationToken);
    }

    private static string SafeDetail(string? message, string plainCode)
    {
        if (string.IsNullOrWhiteSpace(message))
            return "unavailable";

        return string.IsNullOrEmpty(plainCode)
            ? message
            : message.Replace(plainCode, "[redacted]", StringComparison.Ordinal);
    }

    private async Task<ContactOtpResult?> LimitAsync(string? key, TimeSpan ttl, int max, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key))
            return null;

        var current = await counters.IncrementAsync(key, ttl, ct: cancellationToken);
        return current.Value > max
            ? ContactOtpResult.Fail(ContactOtpStatus.RateLimited, current.RemainingTtl)
            : null;
    }

    private static string CodeKey(ContactOtpPurpose purpose, string destination)
        => $"auth:contact-otp:{Fingerprint(purpose, destination)}";

    private static string WindowKey(ContactOtpPurpose purpose, string destination)
        => $"auth:contact-otp-window:{Fingerprint(purpose, destination)}";

    private static string DailyKey(ContactOtpPurpose purpose, string destination)
        => $"auth:contact-otp-day:{Fingerprint(purpose, destination)}";

    private static string FailKey(ContactOtpPurpose purpose, string destination)
        => $"auth:contact-otp-fail:{Fingerprint(purpose, destination)}";

    private static string CooldownKey(ContactOtpPurpose purpose, string destination)
        => $"auth:contact-otp-cooldown:{Fingerprint(purpose, destination)}";

    private static string? IpKey(string? ip)
        => string.IsNullOrWhiteSpace(ip) ? null : $"auth:contact-otp-ip:{ip.Trim()}";

    private static string? DeviceKey(string? deviceId)
        => string.IsNullOrWhiteSpace(deviceId) ? null : $"auth:contact-otp-device:{deviceId.Trim()}";

    private static string? VerifyIpKey(string? ip)
        => string.IsNullOrWhiteSpace(ip) ? null : $"auth:contact-otp-verify-ip:{ip.Trim()}";

    private static string? VerifyDeviceKey(string? deviceId)
        => string.IsNullOrWhiteSpace(deviceId) ? null : $"auth:contact-otp-verify-device:{deviceId.Trim()}";

    private static string Fingerprint(ContactOtpPurpose purpose, string destination)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{purpose}\n{destination}"));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
