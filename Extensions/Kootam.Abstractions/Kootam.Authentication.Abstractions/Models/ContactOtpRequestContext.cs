namespace Kootam.Authentication.Abstractions.Models;

/// <summary>Optional caller information used for per-IP and per-device OTP limits.</summary>
public sealed record ContactOtpRequestContext(string? Ip, string? DeviceId);
