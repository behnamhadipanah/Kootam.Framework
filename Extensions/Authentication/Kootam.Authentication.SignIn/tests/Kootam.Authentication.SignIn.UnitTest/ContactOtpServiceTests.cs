using Kootam.Authentication.Abstractions.Enums;
using Kootam.Authentication.Abstractions.Models;
using Kootam.Authentication.Abstractions.Options;
using Kootam.Authentication.SignIn.Services;
using Kootam.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Kootam.Authentication.SignIn.UnitTest;

public class ContactOtpServiceTests
{
    [Fact]
    public async Task Email_and_mobile_codes_are_hashed_and_verified()
    {
        var cache = new MemorySignInCache();
        var email = new RecordingEmailSender();
        var sms = new RecordingSmsSender();
        var service = CreateService(cache, email, sms, "123456");

        var emailResult = await service.RequestAsync(ContactOtpPurpose.EmailLogin, "Ada@Example.com");
        var mobileResult = await service.RequestAsync(ContactOtpPurpose.MobileLogin, "09120000000");

        Assert.Equal(ContactOtpStatus.Success, emailResult.Status);
        Assert.Equal("ada@example.com", emailResult.Destination);
        Assert.Equal("+989120000000", mobileResult.Destination);
        Assert.Equal("123456", email.LastDocument?.PlainText);
        Assert.Equal("123456", sms.LastCode);
        Assert.Equal(1, sms.OtpCalls);
        Assert.Equal(0, sms.TextCalls);

        var verifiedEmail = await service.VerifyAsync(ContactOtpPurpose.EmailLogin, "ada@example.com", "123456");
        var verifiedMobile = await service.VerifyAsync(ContactOtpPurpose.MobileLogin, "+989120000000", "123456");
        Assert.True(verifiedEmail.Succeeded);
        Assert.True(verifiedMobile.Succeeded);

        var reused = await service.VerifyAsync(ContactOtpPurpose.EmailLogin, "ada@example.com", "123456");
        Assert.Equal(ContactOtpStatus.InvalidCode, reused.Status);
    }

    [Fact]
    public async Task Expired_code_is_rejected()
    {
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero));
        var cache = new MemorySignInCache { Clock = clock };
        var service = CreateService(cache, new RecordingEmailSender(), new RecordingSmsSender(), "123456", clock);
        await service.RequestAsync(ContactOtpPurpose.EmailLogin, "ada@example.com");

        clock.Move(TimeSpan.FromMinutes(11));
        cache.Clock = clock;

        var result = await service.VerifyAsync(ContactOtpPurpose.EmailLogin, "ada@example.com", "123456");
        Assert.Equal(ContactOtpStatus.InvalidCode, result.Status);
    }

    [Fact]
    public async Task Failed_delivery_removes_the_code()
    {
        var sms = new RecordingSmsSender { Fail = true };
        var service = CreateService(new MemorySignInCache(), new RecordingEmailSender(), sms, "123456");

        var requested = await service.RequestAsync(ContactOtpPurpose.MobileLogin, "09120000000");
        sms.Fail = false;
        var verified = await service.VerifyAsync(ContactOtpPurpose.MobileLogin, "09120000000", "123456");

        Assert.Equal(ContactOtpStatus.DeliveryFailed, requested.Status);
        Assert.Equal(ContactOtpStatus.InvalidCode, verified.Status);
    }

    [Fact]
    public async Task Email_uses_the_sign_in_copy_and_logo()
    {
        var renderer = new RecordingEmailRenderer();
        var service = CreateService(
            new MemorySignInCache(),
            new RecordingEmailSender(),
            new RecordingSmsSender(),
            "123456",
            renderer: renderer,
            emailOptions: new EmailOptions { LogoUrl = "https://cdn.example/logo.png" });

        await service.RequestAsync(ContactOtpPurpose.EmailLogin, "ada@example.com");

        Assert.NotNull(renderer.LastCard);
        Assert.Equal("Sign-in code", renderer.LastCard.Subject);
        Assert.Equal("https://cdn.example/logo.png", renderer.LastCard.LogoUrl);
        Assert.Equal("123456", renderer.LastCard.Highlight);
    }

    [Fact]
    public async Task Cooldown_daily_ip_and_device_caps_reject_extra_requests()
    {
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero));
        var cache = new MemorySignInCache { Clock = clock };
        var settings = new SignInOptions
        {
            ResendCooldownSeconds = 60,
            MaxRequestsPerDayPerDestination = 2,
            MaxRequestsPerWindow = 100,
            MaxRequestsPerWindowPerIp = 1,
            MaxRequestsPerWindowPerDevice = 1
        };
        var service = CreateService(cache, new RecordingEmailSender(), new RecordingSmsSender(), "123456", clock, signIn: settings);

        var first = await service.RequestAsync(ContactOtpPurpose.EmailLogin, "ada@example.com");
        var cooled = await service.RequestAsync(ContactOtpPurpose.EmailLogin, "ada@example.com");
        Assert.Equal(ContactOtpStatus.Success, first.Status);
        Assert.Equal(ContactOtpStatus.CooldownActive, cooled.Status);
        Assert.NotNull(cooled.RetryAfter);

        clock.Move(TimeSpan.FromSeconds(61));
        var second = await service.RequestAsync(ContactOtpPurpose.EmailLogin, "ada@example.com");
        clock.Move(TimeSpan.FromSeconds(61));
        var daily = await service.RequestAsync(ContactOtpPurpose.EmailLogin, "ada@example.com");
        Assert.Equal(ContactOtpStatus.Success, second.Status);
        Assert.Equal(ContactOtpStatus.RateLimited, daily.Status);

        var ip = await service.RequestAsync(
            ContactOtpPurpose.EmailLogin,
            "other@example.com",
            new ContactOtpRequestContext("203.0.113.8", null));
        var ipAgain = await service.RequestAsync(
            ContactOtpPurpose.EmailLogin,
            "third@example.com",
            new ContactOtpRequestContext("203.0.113.8", null));
        var device = await service.RequestAsync(
            ContactOtpPurpose.EmailLogin,
            "device@example.com",
            new ContactOtpRequestContext("198.51.100.10", "device-9"));
        var deviceAgain = await service.RequestAsync(
            ContactOtpPurpose.EmailLogin,
            "device-two@example.com",
            new ContactOtpRequestContext("198.51.100.11", "device-9"));
        Assert.Equal(ContactOtpStatus.Success, ip.Status);
        Assert.Equal(ContactOtpStatus.RateLimited, ipAgain.Status);
        Assert.Equal(ContactOtpStatus.Success, device.Status);
        Assert.Equal(ContactOtpStatus.RateLimited, deviceAgain.Status);
    }

    [Fact]
    public async Task Parallel_requests_stop_at_the_window_cap()
    {
        var cache = new MemorySignInCache();
        var service = CreateService(
            cache,
            new RecordingEmailSender(),
            new RecordingSmsSender(),
            "123456",
            signIn: new SignInOptions { ResendCooldownSeconds = 0, MaxRequestsPerWindow = 10, MaxRequestsPerDayPerDestination = 100 });

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
            service.RequestAsync(ContactOtpPurpose.EmailLogin, "ada@example.com")));

        Assert.Equal(10, results.Count(result => result.Status == ContactOtpStatus.Success));
        Assert.Equal(10, results.Count(result => result.Status == ContactOtpStatus.RateLimited));
    }

    [Fact]
    public async Task Delivery_failure_log_does_not_contain_the_code()
    {
        var logger = new ListLogger();
        var sms = new RecordingSmsSender { Fail = true };
        var service = CreateService(new MemorySignInCache(), new RecordingEmailSender(), sms, "123456", logger: logger);

        var result = await service.RequestAsync(ContactOtpPurpose.MobileLogin, "09120000000");

        Assert.Equal(ContactOtpStatus.DeliveryFailed, result.Status);
        Assert.DoesNotContain(logger.Messages, message => message.Contains("123456", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Parallel_correct_verifies_succeed_once()
    {
        var cache = new MemorySignInCache();
        var service = CreateService(
            cache,
            new RecordingEmailSender(),
            new RecordingSmsSender(),
            "123456",
            signIn: new SignInOptions { MaxVerificationAttempts = 100, ResendCooldownSeconds = 0 });
        await service.RequestAsync(ContactOtpPurpose.EmailLogin, "ada@example.com");

        var results = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ =>
            service.VerifyAsync(ContactOtpPurpose.EmailLogin, "ada@example.com", "123456")));

        Assert.Equal(1, results.Count(result => result.Succeeded));
    }

    [Fact]
    public async Task Parallel_wrong_guesses_never_exceed_the_attempt_cap()
    {
        var cache = new MemorySignInCache();
        var service = CreateService(
            cache,
            new RecordingEmailSender(),
            new RecordingSmsSender(),
            "123456",
            signIn: new SignInOptions { MaxVerificationAttempts = 5, ResendCooldownSeconds = 0 });
        await service.RequestAsync(ContactOtpPurpose.EmailLogin, "ada@example.com");

        var results = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ =>
            service.VerifyAsync(ContactOtpPurpose.EmailLogin, "ada@example.com", "000000")));

        Assert.InRange(service.CodeComparisons, 1, 5);
        Assert.Equal(50, results.Length);
        Assert.DoesNotContain(results, result => result.Succeeded);
    }

    [Fact]
    public async Task Verify_limits_apply_per_ip_and_device()
    {
        var service = CreateService(
            new MemorySignInCache(),
            new RecordingEmailSender(),
            new RecordingSmsSender(),
            "123456",
            signIn: new SignInOptions
            {
                MaxVerificationsPerWindowPerIp = 1,
                MaxVerificationsPerWindowPerDevice = 1,
                ResendCooldownSeconds = 0
            });

        var ip = await service.VerifyAsync(
            ContactOtpPurpose.EmailLogin,
            "one@example.com",
            "000000",
            new ContactOtpVerifyContext("203.0.113.9", null));
        var ipAgain = await service.VerifyAsync(
            ContactOtpPurpose.EmailLogin,
            "two@example.com",
            "000000",
            new ContactOtpVerifyContext("203.0.113.9", null));
        var device = await service.VerifyAsync(
            ContactOtpPurpose.EmailLogin,
            "three@example.com",
            "000000",
            new ContactOtpVerifyContext("198.51.100.20", "device-9"));
        var deviceAgain = await service.VerifyAsync(
            ContactOtpPurpose.EmailLogin,
            "four@example.com",
            "000000",
            new ContactOtpVerifyContext("198.51.100.21", "device-9"));

        Assert.Equal(ContactOtpStatus.InvalidCode, ip.Status);
        Assert.Equal(ContactOtpStatus.RateLimited, ipAgain.Status);
        Assert.Equal(ContactOtpStatus.InvalidCode, device.Status);
        Assert.Equal(ContactOtpStatus.RateLimited, deviceAgain.Status);
    }

    private static ContactOtpService CreateService(
        MemorySignInCache cache,
        RecordingEmailSender email,
        RecordingSmsSender sms,
        string code,
        TimeProvider? time = null,
        RecordingEmailRenderer? renderer = null,
        EmailOptions? emailOptions = null,
        SignInOptions? signIn = null,
        ILogger<ContactOtpService>? logger = null)
        => new(
            cache,
            cache,
            cache,
            new FixedCodeGenerator(code),
            Options.Create(signIn ?? new SignInOptions()),
            Options.Create(emailOptions ?? new EmailOptions()),
            time ?? TimeProvider.System,
            logger ?? NullLogger<ContactOtpService>.Instance,
            renderer ?? new RecordingEmailRenderer(),
            email,
            sms);

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset utcNow = utcNow;

        public void Move(TimeSpan by) => utcNow = utcNow.Add(by);

        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class ListLogger : ILogger<ContactOtpService>
    {
        public List<string> Messages { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();
            public void Dispose() { }
        }
    }
}
