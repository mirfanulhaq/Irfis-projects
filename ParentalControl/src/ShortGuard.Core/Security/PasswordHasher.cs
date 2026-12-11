using System.Security.Cryptography;

namespace ShortGuard.Core.Security;

/// <summary>
/// Stores the admin password as a salted PBKDF2-SHA256 hash. The password itself is never saved,
/// so it cannot be read back from the database.
/// Format: "pbkdf2-sha256$iterations$base64salt$base64hash".
/// </summary>
public static class PasswordHasher
{
    private const string Scheme = "pbkdf2-sha256";
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    public const int DefaultIterations = 600_000; // OWASP recommendation for PBKDF2-SHA256
    public const int MinimumLength = 6;

    public static string Hash(string password, int iterations = DefaultIterations)
    {
        ArgumentNullException.ThrowIfNull(password);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, HashBytes);
        return $"{Scheme}${iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string? stored)
    {
        if (password is null || string.IsNullOrEmpty(stored))
            return false;

        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != Scheme || !int.TryParse(parts[1], out var iterations) || iterations < 1)
            return false;

        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            // Constant-time comparison so timing does not reveal how close a guess was.
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Returns an error message if the password is too weak, otherwise null.</summary>
    public static string? Validate(string? password) =>
        string.IsNullOrWhiteSpace(password) || password.Length < MinimumLength
            ? $"The password must be at least {MinimumLength} characters."
            : null;
}
