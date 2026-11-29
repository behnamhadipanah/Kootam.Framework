using System.Security.Cryptography;
using Kootam.Authentication.Abstractions.Services;

namespace Kootam.Authentication.SignIn.Services;

internal sealed class NumericContactOtpCodeGenerator : IContactOtpCodeGenerator
{
    public string Generate() => Generate(6);

    public string Generate(int length)
    {
        var digits = Math.Clamp(length, 4, 10);
        var upper = (int)Math.Pow(10, digits);
        return RandomNumberGenerator.GetInt32(0, upper).ToString($"D{digits}");
    }
}
