using Kootam.Authentication.Abstractions.Services;
using Kootam.Caching.Abstractions;
using Kootam.Email;
using Kootam.Sms;

namespace Kootam.Authentication.SignIn.UnitTest;

internal sealed class MemorySignInCache : ICacheStore, IAtomicCounter, IDistributedLock, ICacheGetAndRemove
{
    private readonly Dictionary<string, (object Value, DateTimeOffset? Expires)> items = [];
    private readonly Dictionary<string, (long Value, DateTimeOffset Expires)> counters = [];
    private readonly Dictionary<string, (string Token, DateTimeOffset Expires)> locks = [];
    private readonly object gate = new();

    public TimeProvider Clock { get; set; } = TimeProvider.System;

    public Task<bool> ExistsAsync(string key)
    {
        lock (gate)
            return Task.FromResult(Read(key) is not null);
    }

    public Task<T?> GetAsync<T>(string key) where T : class
    {
        lock (gate)
            return Task.FromResult(Read(key) as T);
    }

    public Task SetAsync<T>(string key, T value, TimeSpan? expiry = null) where T : class
    {
        lock (gate)
        {
            DateTimeOffset? expires = expiry is null ? null : Clock.GetUtcNow().Add(expiry.Value);
            items[key] = (value, expires);
            return Task.CompletedTask;
        }
    }

    public Task<bool> RemoveAsync(string key)
    {
        lock (gate)
            return Task.FromResult(items.Remove(key));
    }

    public Task<T?> GetAndRemoveAsync<T>(string key) where T : class
    {
        lock (gate)
        {
            var value = Read(key) as T;
            if (value is not null)
                items.Remove(key);

            return Task.FromResult(value);
        }
    }

    private object? Read(string key)
    {
        if (!items.TryGetValue(key, out var entry) || (entry.Expires is { } expires && expires <= Clock.GetUtcNow()))
        {
            items.Remove(key);
            return null;
        }

        return entry.Value;
    }

    public Task<CounterResult> IncrementAsync(string key, TimeSpan ttlOnCreate, long by = 1, CancellationToken ct = default)
    {
        lock (gate)
        {
            var now = Clock.GetUtcNow();
            if (!counters.TryGetValue(key, out var current) || current.Expires <= now)
            {
                counters[key] = (by, now.Add(ttlOnCreate));
                return Task.FromResult(new CounterResult(by, ttlOnCreate));
            }

            var value = current.Value + by;
            counters[key] = (value, current.Expires);
            return Task.FromResult(new CounterResult(value, current.Expires - now));
        }
    }

    public Task<long> GetAsync(string key, CancellationToken ct = default)
    {
        lock (gate)
        {
            var now = Clock.GetUtcNow();
            if (!counters.TryGetValue(key, out var current) || current.Expires <= now)
            {
                counters.Remove(key);
                return Task.FromResult(0L);
            }

            return Task.FromResult(current.Value);
        }
    }

    public Task ResetAsync(string key, CancellationToken ct = default)
    {
        lock (gate)
        {
            counters.Remove(key);
            return Task.CompletedTask;
        }
    }

    public Task<ILockHandle?> TryAcquireAsync(string key, TimeSpan ttl, CancellationToken ct = default)
    {
        lock (gate)
        {
            var now = Clock.GetUtcNow();
            if (locks.TryGetValue(key, out var current) && current.Expires > now)
                return Task.FromResult<ILockHandle?>(null);

            var token = Guid.NewGuid().ToString("N");
            locks[key] = (token, now.Add(ttl));
            return Task.FromResult<ILockHandle?>(new Handle(this, key, token));
        }
    }

    private void Release(string key, string token)
    {
        lock (gate)
        {
            if (locks.TryGetValue(key, out var current) && current.Token == token)
                locks.Remove(key);
        }
    }

    private sealed class Handle(MemorySignInCache owner, string key, string token) : ILockHandle
    {
        public string Key { get; } = key;

        public ValueTask DisposeAsync()
        {
            owner.Release(Key, token);
            return ValueTask.CompletedTask;
        }
    }
}

internal sealed class FixedCodeGenerator(string code) : IContactOtpCodeGenerator
{
    public string Generate() => code;
}

internal sealed class RecordingEmailRenderer : IEmailDocumentRenderer
{
    public EmailCard? LastCard { get; private set; }

    public EmailDocument Render(EmailCard card)
    {
        LastCard = card;
        return new EmailDocument(card.Subject, card.Highlight ?? "", card.Highlight ?? "");
    }
}

internal sealed class RecordingEmailSender : IEmailSender
{
    public EmailDocument? LastDocument { get; private set; }

    public bool Fail { get; set; }

    public Task SendAsync(string to, EmailDocument document, CancellationToken cancellationToken = default)
    {
        if (Fail)
            throw new InvalidOperationException("delivery failed " + document.PlainText);

        LastDocument = document;
        return Task.CompletedTask;
    }
}

internal sealed class RecordingSmsSender : ISmsSender
{
    public int OtpCalls { get; private set; }

    public int TextCalls { get; private set; }

    public string? LastCode { get; private set; }

    public bool Fail { get; set; }

    public Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default)
    {
        if (Fail)
            throw new InvalidOperationException("delivery failed " + code);

        OtpCalls++;
        LastCode = code;
        return Task.CompletedTask;
    }

    public Task SendAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
    {
        TextCalls++;
        return Task.CompletedTask;
    }
}
