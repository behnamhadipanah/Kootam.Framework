namespace Kootam.Authentication.Abstractions.Models;

/// <summary>Caller information used for per-IP and per-device OTP verification limits.</summary>
public sealed record ContactOtpVerifyContext(string? Ip, string? DeviceId);
