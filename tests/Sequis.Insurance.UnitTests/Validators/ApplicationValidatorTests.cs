using FluentValidation.TestHelper;
using Sequis.Insurance.Application.DTOs;
using Sequis.Insurance.Application.Validators;

namespace Sequis.Insurance.UnitTests.Validators;

public class CreateApplicationRequestValidatorTests
{
    private readonly CreateApplicationRequestValidator _validator = new();

    private static CreateApplicationRequest Valid(
        string? number = "APP-0001",
        string? customer = "Budi Santoso",
        string? product = "LIFE-01",
        decimal? premium = 1250.00m) => new(number, customer, product, premium);

    [Fact]
    public void ValidRequest_Passes()
    {
        var result = _validator.TestValidate(Valid());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void MissingApplicationNumber_IsRejected(string? number)
    {
        var result = _validator.TestValidate(Valid(number: number));

        result.ShouldHaveValidationErrorFor(x => x.ApplicationNumber)
            .WithErrorMessage("Application number is required.");
    }

    [Fact]
    public void ApplicationNumberLongerThanFiftyCharacters_IsRejected()
    {
        var result = _validator.TestValidate(Valid(number: new string('A', 51)));

        result.ShouldHaveValidationErrorFor(x => x.ApplicationNumber);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void MissingCustomerName_IsRejected(string? customer)
    {
        var result = _validator.TestValidate(Valid(customer: customer));

        result.ShouldHaveValidationErrorFor(x => x.CustomerName)
            .WithErrorMessage("Customer name is required.");
    }

    [Fact]
    public void CustomerNameLongerThanTwoHundredCharacters_IsRejected()
    {
        var result = _validator.TestValidate(Valid(customer: new string('a', 201)));

        result.ShouldHaveValidationErrorFor(x => x.CustomerName);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void MissingProductCode_IsRejected(string? product)
    {
        var result = _validator.TestValidate(Valid(product: product));

        result.ShouldHaveValidationErrorFor(x => x.ProductCode)
            .WithErrorMessage("Product code is required.");
    }

    [Fact]
    public void MissingPremium_IsRejected()
    {
        var result = _validator.TestValidate(Valid(premium: null));

        result.ShouldHaveValidationErrorFor(x => x.Premium)
            .WithErrorMessage("Premium is required.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-0.01)]
    public void NonPositivePremium_IsRejected(decimal premium)
    {
        var result = _validator.TestValidate(Valid(premium: premium));

        result.ShouldHaveValidationErrorFor(x => x.Premium)
            .WithErrorMessage("Premium must be greater than 0.");
    }

    [Theory]
    [InlineData(1250.5)]
    [InlineData(1250)]
    [InlineData(1250.99)]
    [InlineData(0.01)]
    public void PremiumWithAtMostTwoDecimals_IsAccepted(decimal premium)
    {
        var result = _validator.TestValidate(Valid(premium: premium));

        result.ShouldNotHaveValidationErrorFor(x => x.Premium);
    }

    [Theory]
    [InlineData(1250.555)]
    [InlineData(0.001)]
    [InlineData(99.999)]
    public void PremiumWithMoreThanTwoDecimals_IsRejected(decimal premium)
    {
        var result = _validator.TestValidate(Valid(premium: premium));

        result.ShouldHaveValidationErrorFor(x => x.Premium)
            .WithErrorMessage("Premium must have at most 2 decimal places.");
    }

    [Fact]
    public void MultipleInvalidFields_AreAllReported()
    {
        var result = _validator.TestValidate(new CreateApplicationRequest("", "", "", 0));

        Assert.Equal(4, result.Errors.Count);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateApplicationRequest.ApplicationNumber));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateApplicationRequest.CustomerName));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateApplicationRequest.ProductCode));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateApplicationRequest.Premium));
    }
}

public class UpdateApplicationRequestValidatorTests
{
    private readonly UpdateApplicationRequestValidator _validator = new();

    private static UpdateApplicationRequest Valid(
        string? number = "APP-0001",
        string? customer = "Budi Santoso",
        string? product = "LIFE-01",
        decimal? premium = 1250.00m,
        string? status = null) => new(number, customer, product, premium, status);

    [Fact]
    public void ValidRequestWithoutStatus_Passes()
    {
        var result = _validator.TestValidate(Valid());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("Submitted")]
    [InlineData("Underwriting")]
    [InlineData("Approved")]
    [InlineData("Rejected")]
    [InlineData("submitted")]
    [InlineData("UNDERWRITING")]
    public void KnownStatuses_AreAccepted(string status)
    {
        var result = _validator.TestValidate(Valid(status: status));

        result.ShouldNotHaveValidationErrorFor(x => x.Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void BlankStatus_IsTreatedAsNotProvided(string? status)
    {
        var result = _validator.TestValidate(Valid(status: status));

        result.ShouldNotHaveValidationErrorFor(x => x.Status);
    }

    [Theory]
    [InlineData("Cancelled")]
    [InlineData("Pending")]
    [InlineData("2")]
    [InlineData("Submittedd")]
    public void UnknownStatus_IsRejected(string status)
    {
        var result = _validator.TestValidate(Valid(status: status));

        result.ShouldHaveValidationErrorFor(x => x.Status)
            .WithErrorMessage("Status must be one of: Submitted, Underwriting, Approved, Rejected.");
    }

    [Fact]
    public void MissingRequiredFields_AreRejected()
    {
        var result = _validator.TestValidate(new UpdateApplicationRequest(null, null, null, null, null));

        result.ShouldHaveValidationErrorFor(x => x.ApplicationNumber);
        result.ShouldHaveValidationErrorFor(x => x.CustomerName);
        result.ShouldHaveValidationErrorFor(x => x.ProductCode);
        result.ShouldHaveValidationErrorFor(x => x.Premium);
    }

    [Fact]
    public void PremiumWithMoreThanTwoDecimals_IsRejected()
    {
        var result = _validator.TestValidate(Valid(premium: 10.123m));

        result.ShouldHaveValidationErrorFor(x => x.Premium)
            .WithErrorMessage("Premium must have at most 2 decimal places.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void NonPositivePremium_IsRejected(decimal premium)
    {
        var result = _validator.TestValidate(Valid(premium: premium));

        result.ShouldHaveValidationErrorFor(x => x.Premium)
            .WithErrorMessage("Premium must be greater than 0.");
    }
}
