using FluentValidation;
using Sequis.Insurance.Application.DTOs;
using Sequis.Insurance.Domain.Enums;

namespace Sequis.Insurance.Application.Validators;

public class CreateApplicationRequestValidator : AbstractValidator<CreateApplicationRequest>
{
    public CreateApplicationRequestValidator()
    {
        RuleFor(x => x.ApplicationNumber)
            .NotEmpty().WithMessage("Application number is required.")
            .MaximumLength(50).WithMessage("Application number must be at most 50 characters.");

        RuleFor(x => x.CustomerName)
            .NotEmpty().WithMessage("Customer name is required.")
            .MaximumLength(200).WithMessage("Customer name must be at most 200 characters.");

        RuleFor(x => x.ProductCode)
            .NotEmpty().WithMessage("Product code is required.")
            .MaximumLength(50).WithMessage("Product code must be at most 50 characters.");

        RuleFor(x => x.Premium)
            .NotNull().WithMessage("Premium is required.")
            .GreaterThan(0).WithMessage("Premium must be greater than 0.")
            .Must(HaveAtMostTwoDecimalPlaces).WithMessage("Premium must have at most 2 decimal places.");
    }

    internal static bool HaveAtMostTwoDecimalPlaces(decimal? value) =>
        !value.HasValue || decimal.Round(value.Value, 2, MidpointRounding.AwayFromZero) == value.Value;
}

public class UpdateApplicationRequestValidator : AbstractValidator<UpdateApplicationRequest>
{
    public UpdateApplicationRequestValidator()
    {
        RuleFor(x => x.ApplicationNumber)
            .NotEmpty().WithMessage("Application number is required.")
            .MaximumLength(50).WithMessage("Application number must be at most 50 characters.");

        RuleFor(x => x.CustomerName)
            .NotEmpty().WithMessage("Customer name is required.")
            .MaximumLength(200).WithMessage("Customer name must be at most 200 characters.");

        RuleFor(x => x.ProductCode)
            .NotEmpty().WithMessage("Product code is required.")
            .MaximumLength(50).WithMessage("Product code must be at most 50 characters.");

        RuleFor(x => x.Premium)
            .NotNull().WithMessage("Premium is required.")
            .GreaterThan(0).WithMessage("Premium must be greater than 0.")
            .Must(CreateApplicationRequestValidator.HaveAtMostTwoDecimalPlaces)
            .WithMessage("Premium must have at most 2 decimal places.");

        RuleFor(x => x.Status)
            .Must(BeAKnownStatus)
            .When(x => !string.IsNullOrWhiteSpace(x.Status))
            .WithMessage($"Status must be one of: {string.Join(", ", ApplicationStatusRules.All)}.");
    }

    private static bool BeAKnownStatus(string? status) =>
        string.IsNullOrWhiteSpace(status) || ApplicationStatusRules.TryParseName(status, out _);
}
