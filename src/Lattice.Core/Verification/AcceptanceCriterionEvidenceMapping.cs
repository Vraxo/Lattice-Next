namespace Lattice.Core.Verification;

/// <summary>
/// Explicitly associates one typed tool observation with one acceptance criterion.
/// Values are compared exactly; this rule does not interpret descriptions or free-form output.
/// </summary>
public sealed record AcceptanceCriterionEvidenceMapping(
    string CriterionId,
    string ToolId,
    string AttributeName,
    object SatisfiedValue,
    object FailedValue,
    object? PartialValue = null);
