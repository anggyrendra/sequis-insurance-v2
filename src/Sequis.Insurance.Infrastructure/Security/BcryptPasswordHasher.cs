using Sequis.Insurance.Application.Interfaces;

namespace Sequis.Insurance.Infrastructure.Security;

/// <summary>
/// Salted adaptive hashing with BCrypt (work factor 12). The salt is embedded in the hash,
/// so no plain-text password is ever stored or logged.
/// </summary>
public class BcryptPasswordHasher : IPasswordHasher
{
    private const int WorkFactor = 12;

    public string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);

    public bool Verify(string password, string passwordHash)
    {
        if (string.IsNullOrEmpty(passwordHash))
        {
            return false;
        }

        try
        {
            return BCrypt.Net.BCrypt.Verify(password, passwordHash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }
}
