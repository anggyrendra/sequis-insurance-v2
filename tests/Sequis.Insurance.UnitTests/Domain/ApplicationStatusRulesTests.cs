using Sequis.Insurance.Domain.Enums;

namespace Sequis.Insurance.UnitTests.Domain;

/// <summary>
/// The status machine is the heart of the business rules, so it is verified exhaustively:
/// every one of the 16 (current, target) combinations is asserted against the documented
/// matrix (Submitted -> Underwriting|Rejected, Underwriting -> Approved|Rejected,
/// Approved/Rejected terminal).
/// </summary>
public class ApplicationStatusRulesTests
{
    [Theory]
    [InlineData(ApplicationStatus.Submitted, ApplicationStatus.Submitted, true)]
    [InlineData(ApplicationStatus.Submitted, ApplicationStatus.Underwriting, true)]
    [InlineData(ApplicationStatus.Submitted, ApplicationStatus.Approved, false)]
    [InlineData(ApplicationStatus.Submitted, ApplicationStatus.Rejected, true)]
    [InlineData(ApplicationStatus.Underwriting, ApplicationStatus.Submitted, false)]
    [InlineData(ApplicationStatus.Underwriting, ApplicationStatus.Underwriting, true)]
    [InlineData(ApplicationStatus.Underwriting, ApplicationStatus.Approved, true)]
    [InlineData(ApplicationStatus.Underwriting, ApplicationStatus.Rejected, true)]
    [InlineData(ApplicationStatus.Approved, ApplicationStatus.Submitted, false)]
    [InlineData(ApplicationStatus.Approved, ApplicationStatus.Underwriting, false)]
    [InlineData(ApplicationStatus.Approved, ApplicationStatus.Approved, true)]
    [InlineData(ApplicationStatus.Approved, ApplicationStatus.Rejected, false)]
    [InlineData(ApplicationStatus.Rejected, ApplicationStatus.Submitted, false)]
    [InlineData(ApplicationStatus.Rejected, ApplicationStatus.Underwriting, false)]
    [InlineData(ApplicationStatus.Rejected, ApplicationStatus.Approved, false)]
    [InlineData(ApplicationStatus.Rejected, ApplicationStatus.Rejected, true)]
    public void CanTransition_MatchesTheDocumentedMatrix(
        ApplicationStatus current,
        ApplicationStatus target,
        bool expected)
    {
        Assert.Equal(expected, ApplicationStatusRules.CanTransition(current, target));
    }

    [Fact]
    public void AllowedFrom_Submitted_ReturnsUnderwritingAndRejected()
    {
        Assert.Equal(
            new[] { ApplicationStatus.Underwriting, ApplicationStatus.Rejected },
            ApplicationStatusRules.AllowedFrom(ApplicationStatus.Submitted));
    }

    [Fact]
    public void AllowedFrom_Underwriting_ReturnsApprovedAndRejected()
    {
        Assert.Equal(
            new[] { ApplicationStatus.Approved, ApplicationStatus.Rejected },
            ApplicationStatusRules.AllowedFrom(ApplicationStatus.Underwriting));
    }

    [Theory]
    [InlineData(ApplicationStatus.Approved)]
    [InlineData(ApplicationStatus.Rejected)]
    public void TerminalStatuses_HaveNoAllowedTransitions(ApplicationStatus status)
    {
        Assert.Empty(ApplicationStatusRules.AllowedFrom(status));
        Assert.True(ApplicationStatusRules.IsTerminal(status));
    }

    [Theory]
    [InlineData(ApplicationStatus.Submitted)]
    [InlineData(ApplicationStatus.Underwriting)]
    public void NonTerminalStatuses_AreNotTerminal(ApplicationStatus status)
    {
        Assert.False(ApplicationStatusRules.IsTerminal(status));
    }

    [Fact]
    public void All_ContainsExactlyTheFourDocumentedStatuses()
    {
        Assert.Equal(4, ApplicationStatusRules.All.Count);
        Assert.Contains(ApplicationStatus.Submitted, ApplicationStatusRules.All);
        Assert.Contains(ApplicationStatus.Underwriting, ApplicationStatusRules.All);
        Assert.Contains(ApplicationStatus.Approved, ApplicationStatusRules.All);
        Assert.Contains(ApplicationStatus.Rejected, ApplicationStatusRules.All);
    }

    [Theory]
    [InlineData("Submitted", ApplicationStatus.Submitted)]
    [InlineData("underwriting", ApplicationStatus.Underwriting)]
    [InlineData("APPROVED", ApplicationStatus.Approved)]
    [InlineData("  Rejected  ", ApplicationStatus.Rejected)]
    public void TryParseName_AcceptsTheDocumentedNamesCaseInsensitively(string value, ApplicationStatus expected)
    {
        Assert.True(ApplicationStatusRules.TryParseName(value, out var parsed));
        Assert.Equal(expected, parsed);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("0")]
    [InlineData("Cancelled")]
    [InlineData("Submited")]
    [InlineData("")]
    [InlineData(null)]
    public void TryParseName_RejectsNumbersAndUnknownNames(string? value)
    {
        // Numeric enum values must not be accepted: the public contract is the set of names.
        Assert.False(ApplicationStatusRules.TryParseName(value, out _));
    }
}
