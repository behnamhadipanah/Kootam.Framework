namespace Kootam.Authentication.Abstractions.Services;

public interface IContactOtpCodeGenerator
{
    string Generate();

    /// <summary>Generates a code of <paramref name="length"/> digits. The default calls <see cref="Generate"/>.</summary>
    string Generate(int length) => Generate();
}
