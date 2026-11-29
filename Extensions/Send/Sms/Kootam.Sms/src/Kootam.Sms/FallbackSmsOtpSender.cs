using Microsoft.Extensions.Options;

namespace Kootam.Sms;

/// <summary>
/// Tries <see cref="ISmsOtpSender"/> instances in order. A provider that fails
/// <see cref="SmsFallbackOptions.FailuresBeforeOpen"/> times in a row is skipped until the circuit closes.
/// </summary>
public sealed class FallbackSmsOtpSender : ISmsOtpSender
{
    private readonly IReadOnlyList<ISmsOtpSender> senders;
    private readonly SmsFallbackOptions settings;
    private readonly TimeProvider clock;
    private readonly object gate = new();
    private readonly Dictionary<int, Circuit> circuits = [];

    public FallbackSmsOtpSender(IEnumerable<ISmsOtpSender> senders, IOptions<SmsFallbackOptions> options, TimeProvider? timeProvider = null)
    {
        this.senders = senders.ToList();
        settings = options.Value;
        clock = timeProvider ?? TimeProvider.System;
        if (this.senders.Count == 0)
            throw new ArgumentException("At least one SMS sender is required.", nameof(senders));
    }

    public async Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default)
    {
        Exception? last = null;
        for (var index = 0; index < senders.Count; index++)
        {
            if (IsOpen(index))
                continue;

            try
            {
                await senders[index].SendOtpAsync(phoneNumber, code, cancellationToken);
                Reset(index);
                return;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                last = exception;
                RecordFailure(index);
            }
        }

        throw last ?? new SmsDeliveryException(SmsDeliveryFailureKind.ProviderRejected, "Every SMS provider circuit is open.");
    }

    private bool IsOpen(int index)
    {
        lock (gate)
        {
            return circuits.TryGetValue(index, out var circuit)
                && circuit.OpenUntil is { } until
                && until > clock.GetUtcNow();
        }
    }

    private void RecordFailure(int index)
    {
        lock (gate)
        {
            var failures = circuits.TryGetValue(index, out var circuit) ? circuit.Failures + 1 : 1;
            DateTimeOffset? openUntil = failures >= Math.Max(1, settings.FailuresBeforeOpen)
                ? clock.GetUtcNow().AddSeconds(Math.Max(1, settings.OpenSeconds))
                : null;
            circuits[index] = new Circuit(openUntil is null ? failures : 0, openUntil);
        }
    }

    private void Reset(int index)
    {
        lock (gate)
        {
            circuits.Remove(index);
        }
    }

    private readonly record struct Circuit(int Failures, DateTimeOffset? OpenUntil);
}
