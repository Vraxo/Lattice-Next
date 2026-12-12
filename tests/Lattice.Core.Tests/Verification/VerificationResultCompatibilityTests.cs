using Lattice.Core.Verification;
using Xunit;

namespace Lattice.Core.Tests.Verification;

public sealed class VerificationResultCompatibilityTests
{
    [Theory]
    [InlineData(VerificationResultKind.Syntax, AcceptanceCriterionKind.Syntax, true)]
    [InlineData(VerificationResultKind.Syntax, AcceptanceCriterionKind.Behavior, false)]
    [InlineData(VerificationResultKind.Dependency, AcceptanceCriterionKind.Dependency, true)]
    [InlineData(VerificationResultKind.Dependency, AcceptanceCriterionKind.Process, false)]
    [InlineData(VerificationResultKind.Process, AcceptanceCriterionKind.Process, true)]
    [InlineData(VerificationResultKind.Process, AcceptanceCriterionKind.ApplicationBehavior, false)]
    [InlineData(VerificationResultKind.TestSuite, AcceptanceCriterionKind.TestSuite, true)]
    [InlineData(VerificationResultKind.TestSuite, AcceptanceCriterionKind.Sorting, false)]
    [InlineData(VerificationResultKind.ApplicationBehavior, AcceptanceCriterionKind.Behavior, true)]
    [InlineData(VerificationResultKind.ApplicationBehavior, AcceptanceCriterionKind.Sorting, true)]
    [InlineData(VerificationResultKind.ApplicationBehavior, AcceptanceCriterionKind.Movement, true)]
    [InlineData(VerificationResultKind.ApplicationBehavior, AcceptanceCriterionKind.Collision, true)]
    [InlineData(VerificationResultKind.ApplicationBehavior, AcceptanceCriterionKind.Scoring, true)]
    [InlineData(VerificationResultKind.ApplicationBehavior, AcceptanceCriterionKind.WinningCondition, true)]
    [InlineData(VerificationResultKind.ApplicationBehavior, AcceptanceCriterionKind.TestSuite, false)]
    public void Applies_the_declared_result_to_criterion_compatibility_matrix(
        VerificationResultKind resultKind,
        AcceptanceCriterionKind criterionKind,
        bool expected)
    {
        Assert.Equal(expected, VerificationResultCompatibility.IsCompatible(resultKind, criterionKind));
    }

    [Fact]
    public void Returns_no_criterion_kinds_for_an_unknown_result_kind()
    {
        Assert.Empty(VerificationResultCompatibility.GetCompatibleCriterionKinds((VerificationResultKind)int.MaxValue));
    }
}
