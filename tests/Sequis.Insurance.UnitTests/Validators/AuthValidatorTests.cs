using FluentValidation.TestHelper;
using Sequis.Insurance.Application.DTOs;
using Sequis.Insurance.Application.Validators;

namespace Sequis.Insurance.UnitTests.Validators;

public class RegisterRequestValidatorTests
{
    private readonly RegisterRequestValidator _validator = new();

    [Theory]
    [InlineData("abc", "Secret123")]
    [InlineData("new.user", "Secret123")]
    [InlineData("new_user", "Secret123")]
    [InlineData("new-user", "Secret123")]
    [InlineData("User123", "Passw0rd")]
    public void ValidRequests_Pass(string username, string password)
    {
        var result = _validator.TestValidate(new RegisterRequest(username, password));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyUsername_IsRejected(string username)
    {
        var result = _validator.TestValidate(new RegisterRequest(username, "Secret123"));

        result.ShouldHaveValidationErrorFor(x => x.Username)
            .WithErrorMessage("Username is required.");
    }

    [Fact]
    public void UsernameShorterThanThreeCharacters_IsRejected()
    {
        var result = _validator.TestValidate(new RegisterRequest("ab", "Secret123"));

        result.ShouldHaveValidationErrorFor(x => x.Username)
            .WithErrorMessage("Username must be between 3 and 50 characters.");
    }

    [Fact]
    public void UsernameLongerThanFiftyCharacters_IsRejected()
    {
        var result = _validator.TestValidate(new RegisterRequest(new string('a', 51), "Secret123"));

        result.ShouldHaveValidationErrorFor(x => x.Username)
            .WithErrorMessage("Username must be between 3 and 50 characters.");
    }

    [Fact]
    public void UsernameWithFiftyCharacters_IsAccepted()
    {
        var result = _validator.TestValidate(new RegisterRequest(new string('a', 50), "Secret123"));

        result.ShouldNotHaveValidationErrorFor(x => x.Username);
    }

    [Theory]
    [InlineData("bad user")]
    [InlineData("bad@user")]
    [InlineData("bad/user")]
    [InlineData("bad+user")]
    [InlineData("bäd")]
    public void UsernameWithUnsupportedCharacters_IsRejected(string username)
    {
        var result = _validator.TestValidate(new RegisterRequest(username, "Secret123"));

        result.ShouldHaveValidationErrorFor(x => x.Username)
            .WithErrorMessage("Username may only contain letters, digits, dot, underscore or hyphen.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyPassword_IsRejected(string password)
    {
        var result = _validator.TestValidate(new RegisterRequest("new.user", password));

        result.ShouldHaveValidationErrorFor(x => x.Password)
            .WithErrorMessage("Password is required.");
    }

    [Theory]
    [InlineData("Ab1")]
    [InlineData("Abc123")]
    public void PasswordShorterThanEightCharacters_IsRejected(string password)
    {
        var result = _validator.TestValidate(new RegisterRequest("new.user", password));

        result.ShouldHaveValidationErrorFor(x => x.Password)
            .WithErrorMessage("Password must be between 8 and 128 characters.");
    }

    [Fact]
    public void PasswordWithoutADigit_IsRejected()
    {
        var result = _validator.TestValidate(new RegisterRequest("new.user", "PasswordOnly"));

        result.ShouldHaveValidationErrorFor(x => x.Password)
            .WithErrorMessage("Password must contain at least one digit.");
    }

    [Fact]
    public void PasswordWithoutALetter_IsRejected()
    {
        var result = _validator.TestValidate(new RegisterRequest("new.user", "12345678"));

        result.ShouldHaveValidationErrorFor(x => x.Password)
            .WithErrorMessage("Password must contain at least one letter.");
    }

    [Fact]
    public void PasswordLongerThanThePolicyMaximum_IsRejected()
    {
        var result = _validator.TestValidate(new RegisterRequest("new.user", "a1" + new string('x', 127)));

        result.ShouldHaveValidationErrorFor(x => x.Password);
    }

    [Fact]
    public void EightCharacterPasswordWithLetterAndDigit_IsAccepted()
    {
        var result = _validator.TestValidate(new RegisterRequest("new.user", "abcd1234"));

        result.ShouldNotHaveValidationErrorFor(x => x.Password);
    }
}

public class LoginRequestValidatorTests
{
    private readonly LoginRequestValidator _validator = new();

    [Fact]
    public void ValidCredentials_Pass()
    {
        var result = _validator.TestValidate(new LoginRequest("admin", "Admin123!"));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void MissingUsername_IsRejected()
    {
        var result = _validator.TestValidate(new LoginRequest("", "Admin123!"));

        result.ShouldHaveValidationErrorFor(x => x.Username)
            .WithErrorMessage("Username is required.");
    }

    [Fact]
    public void MissingPassword_IsRejected()
    {
        var result = _validator.TestValidate(new LoginRequest("admin", ""));

        result.ShouldHaveValidationErrorFor(x => x.Password)
            .WithErrorMessage("Password is required.");
    }

    [Fact]
    public void UsernameLongerThanFiftyCharacters_IsRejected()
    {
        var result = _validator.TestValidate(new LoginRequest(new string('a', 51), "Admin123!"));

        result.ShouldHaveValidationErrorFor(x => x.Username);
    }

    [Fact]
    public void PasswordLongerThanOneHundredTwentyEightCharacters_IsRejected()
    {
        var result = _validator.TestValidate(new LoginRequest("admin", new string('a', 129)));

        result.ShouldHaveValidationErrorFor(x => x.Password);
    }
}

public class RefreshRequestValidatorTests
{
    private readonly RefreshRequestValidator _validator = new();

    [Fact]
    public void NonEmptyToken_Passes()
    {
        var result = _validator.TestValidate(new RefreshRequest("refresh-token"));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void EmptyToken_IsRejected()
    {
        var result = _validator.TestValidate(new RefreshRequest(""));

        result.ShouldHaveValidationErrorFor(x => x.RefreshToken)
            .WithErrorMessage("Refresh token is required.");
    }

    [Fact]
    public void OverlongToken_IsRejected()
    {
        var result = _validator.TestValidate(new RefreshRequest(new string('a', 513)));

        result.ShouldHaveValidationErrorFor(x => x.RefreshToken)
            .WithErrorMessage("Refresh token is invalid.");
    }
}
