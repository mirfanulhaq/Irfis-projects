using ShortGuard.Core.Security;

namespace ShortGuard.Core.Tests;

public class PasswordHasherTests
{
    [Fact]
    public void Correct_password_verifies()
    {
        var stored = PasswordHasher.Hash("Secret#123");
        Assert.True(PasswordHasher.Verify("Secret#123", stored));
    }

    [Theory]
    [InlineData("secret#123")] // different case
    [InlineData("Secret#1234")]
    [InlineData("")]
    public void Wrong_password_fails(string attempt)
    {
        var stored = PasswordHasher.Hash("Secret#123", iterations: 1000);
        Assert.False(PasswordHasher.Verify(attempt, stored));
    }

    [Fact]
    public void Password_is_not_stored_in_readable_form()
    {
        var stored = PasswordHasher.Hash("Secret#123", iterations: 1000);
        Assert.DoesNotContain("Secret", stored);
    }

    [Fact]
    public void Same_password_gives_different_hashes()
    {
        // Random salt: two users with the same password cannot be spotted.
        Assert.NotEqual(PasswordHasher.Hash("abc123", 1000), PasswordHasher.Hash("abc123", 1000));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("pbkdf2-sha256$x$abc$def")]
    [InlineData("pbkdf2-sha256$1000$***$***")]
    public void Damaged_stored_value_never_verifies(string? stored)
    {
        Assert.False(PasswordHasher.Verify("anything", stored));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("12345", false)]
    [InlineData("      ", false)]
    [InlineData("123456", true)]
    public void Minimum_length_is_enforced(string? password, bool ok)
    {
        Assert.Equal(ok, PasswordHasher.Validate(password) is null);
    }
}
