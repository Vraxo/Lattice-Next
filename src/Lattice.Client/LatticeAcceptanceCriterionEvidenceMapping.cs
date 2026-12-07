namespace Lattice.Client;

/// <summary>
/// Explicitly maps one tool observation attribute to one acceptance criterion.
/// Values are compared exactly; no free-form output is interpreted.
/// </summary>
public sealed record LatticeAcceptanceCriterionEvidenceMapping(
    string CriterionId,
    string ToolId,
    string AttributeName,
    LatticeAcceptanceCriterionValue SatisfiedValue,
    LatticeAcceptanceCriterionValue FailedValue,
    LatticeAcceptanceCriterionValue? PartialValue = null);
