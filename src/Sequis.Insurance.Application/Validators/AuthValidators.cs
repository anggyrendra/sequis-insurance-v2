using FluentValidation;
using Microsoft.Extensions.Options;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Application.DTOs;

namespace Sequis.Insurance.Application.Validators;

public class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator() : this(Options.Create(new PasswordPolicyOptions()))
    {
    }

    public RegisterRequestValidator(IOptions<PasswordPolicyOptions> passwordPolicy)
    {
        var policy = passwordPolicy.Value;

        RuleFor(x => x.Username)
            .NotEmpty().WithMessage("Username is required.")
            .Length(3, 50).WithMessage("Username must be between 3 and 50 characters.")
            .Matches(@"^[A-Za-z0-9._-]+$")
            .WithMessage("Username may only contain letters, digits, dot, underscore or hyphen.");

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required.")
            .Length(policy.MinLength, policy.MaxLength)
            .WithMessage($"Password must be between {policy.MinLength} and {policy.MaxLength} characters.")
            .Must(p => p!.Any(char.IsLetter)).WithMessage("Password must contain at least one letter.")
            .Must(p => p!.Any(char.IsDigit)).WithMessage("Password must contain at least one digit.");
    }
}

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Username)
            .NotEmpty().WithMessage("Username is required.")
            .MaximumLength(50).WithMessage("Username must be at most 50 characters.");

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required.")
            .MaximumLength(128).WithMessage("Password must be at most 128 characters.");
    }
}

public class RefreshRequestValidator : AbstractValidator<RefreshRequest>
{
    public RefreshRequestValidator()
    {
        RuleFor(x => x.RefreshToken)
            .NotEmpty().WithMessage("Refresh token is required.")
            .MaximumLength(512).WithMessage("Refresh token is invalid.");
    }
}
