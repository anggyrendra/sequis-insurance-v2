using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Enums;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.UnitTests.Domain;

public class InsuranceApplicationTests
{
    private static readonly DateTime Now = new(2026, 3, 1, 9, 30, 0, DateTimeKind.Utc);

    private static InsuranceApplication NewApplication(decimal premium = 1250.00m) =>
        InsuranceApplication.Create("APP-0001", "Budi Santoso", "LIFE-01", premium, Now);

    [Fact]
    public void Create_AlwaysStartsInSubmittedStatus()
    {
        var application = NewApplication();

        Assert.Equal(ApplicationStatus.Submitted, application.Status);
    }

    [Fact]
    public void Create_AssignsIdentityAndCreatedAt()
    {
        var application = NewApplication();

        Assert.NotEqual(Guid.Empty, application.Id);
        Assert.Equal(Now, application.CreatedAt);
        Assert.Null(application.UpdatedAt);
    }

    [Theory]
    [InlineData("  APP-0001  ", "Budi Santoso", "LIFE-01")]
    [InlineData("APP-0001", "  Budi Santoso  ", "LIFE-01")]
    [InlineData("APP-0001", "Budi Santoso", "  LIFE-01  ")]
    public void Create_TrimsTextFields(string number, string customer, string product)
    {
        var application = InsuranceApplication.Create(number, customer, product, 100m, Now);

        Assert.Equal(number.Trim(), application.ApplicationNumber);
        Assert.Equal(customer.Trim(), application.CustomerName);
        Assert.Equal(product.Trim(), application.ProductCode);
    }

    [Theory]
    [InlineData(1234.5, 1234.50)]
    [InlineData(1234.567, 1234.57)]
    [InlineData(1234.564, 1234.56)]
    [InlineData(1234.565, 1234.57)]
    [InlineData(0.005, 0.01)]
    public void Create_RoundsPremiumToTwoDecimalsAwayFromZero(decimal input, decimal expected)
    {
        var application = NewApplication(input);

        Assert.Equal(expected, application.Premium);
        Assert.Equal(decimal.Round(expected, 2), application.Premium);
    }

    [Fact]
    public void ChangeStatus_SubmittedToUnderwriting_Succeeds()
    {
        var application = NewApplication();
        var later = Now.AddHours(1);

        application.ChangeStatus(ApplicationStatus.Underwriting, later);

        Assert.Equal(ApplicationStatus.Underwriting, application.Status);
        Assert.Equal(later, application.UpdatedAt);
    }

    [Fact]
    public void ChangeStatus_SubmittedToRejected_Succeeds()
    {
        var application = NewApplication();

        application.ChangeStatus(ApplicationStatus.Rejected, Now.AddMinutes(5));

        Assert.Equal(ApplicationStatus.Rejected, application.Status);
    }

    [Fact]
    public void ChangeStatus_UnderwritingToApproved_Succeeds()
    {
        var application = NewApplication();
        application.ChangeStatus(ApplicationStatus.Underwriting, Now.AddHours(1));

        application.ChangeStatus(ApplicationStatus.Approved, Now.AddHours(2));

        Assert.Equal(ApplicationStatus.Approved, application.Status);
    }

    [Fact]
    public void ChangeStatus_SameStatus_IsANoOpAndDoesNotTouchUpdatedAt()
    {
        var application = NewApplication();

        application.ChangeStatus(ApplicationStatus.Submitted, Now.AddHours(1));

        Assert.Equal(ApplicationStatus.Submitted, application.Status);
        Assert.Null(application.UpdatedAt);
    }

    [Fact]
    public void ChangeStatus_SubmittedToApproved_ThrowsBusinessRuleException()
    {
        var application = NewApplication();

        var exception = Assert.Throws<BusinessRuleException>(
            () => application.ChangeStatus(ApplicationStatus.Approved, Now.AddHours(1)));

        Assert.Contains("Submitted", exception.Message);
        Assert.Contains("Approved", exception.Message);
        Assert.Contains("Underwriting", exception.Message);
        Assert.Equal(ApplicationStatus.Submitted, application.Status);
    }

    [Fact]
    public void ChangeStatus_FromTerminalStatus_Throws()
    {
        var application = NewApplication();
        application.ChangeStatus(ApplicationStatus.Rejected, Now.AddHours(1));

        Assert.Throws<BusinessRuleException>(
            () => application.ChangeStatus(ApplicationStatus.Underwriting, Now.AddHours(2)));
        Assert.Equal(ApplicationStatus.Rejected, application.Status);
    }

    [Fact]
    public void Update_WithoutStatus_KeepsCurrentStatusAndSetsUpdatedAt()
    {
        var application = NewApplication();
        var later = Now.AddDays(1);

        application.Update("APP-0001", "Budi Santoso Jr", "LIFE-02", 2000.00m, null, later);

        Assert.Equal(ApplicationStatus.Submitted, application.Status);
        Assert.Equal("Budi Santoso Jr", application.CustomerName);
        Assert.Equal("LIFE-02", application.ProductCode);
        Assert.Equal(2000.00m, application.Premium);
        Assert.Equal(later, application.UpdatedAt);
    }

    [Fact]
    public void Update_WithSameStatus_DoesNotThrow()
    {
        var application = NewApplication();

        application.Update("APP-0001", "Budi Santoso", "LIFE-01", 1250.00m, ApplicationStatus.Submitted, Now.AddDays(1));

        Assert.Equal(ApplicationStatus.Submitted, application.Status);
    }

    [Fact]
    public void Update_WithValidTransition_AppliesTheNewStatus()
    {
        var application = NewApplication();

        application.Update("APP-0001", "Budi Santoso", "LIFE-01", 1250.00m, ApplicationStatus.Underwriting, Now.AddDays(1));

        Assert.Equal(ApplicationStatus.Underwriting, application.Status);
    }

    [Fact]
    public void Update_WithInvalidTransition_ThrowsAndKeepsThePreviousStatus()
    {
        var application = NewApplication();

        Assert.Throws<BusinessRuleException>(() =>
            application.Update("APP-0001", "Budi Santoso", "LIFE-01", 1250.00m, ApplicationStatus.Approved, Now.AddDays(1)));

        Assert.Equal(ApplicationStatus.Submitted, application.Status);
    }

    [Fact]
    public void Update_RoundsPremiumToTwoDecimals()
    {
        var application = NewApplication();

        application.Update("APP-0001", "Budi Santoso", "LIFE-01", 99.999m, null, Now.AddDays(1));

        Assert.Equal(100.00m, application.Premium);
    }

    [Fact]
    public void Update_TrimsTextFields()
    {
        var application = NewApplication();

        application.Update("  APP-0002  ", "  Siti  ", "  HEALTH-01  ", 10m, null, Now.AddDays(1));

        Assert.Equal("APP-0002", application.ApplicationNumber);
        Assert.Equal("Siti", application.CustomerName);
        Assert.Equal("HEALTH-01", application.ProductCode);
    }

    [Fact]
    public void Images_CollectionIsEmptyForANewApplication()
    {
        var application = NewApplication();

        Assert.NotNull(application.Images);
        Assert.Empty(application.Images);
    }
}
