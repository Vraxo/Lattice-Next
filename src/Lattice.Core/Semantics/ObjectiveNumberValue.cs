namespace Lattice.Core.Semantics;

public sealed record ObjectiveNumberValue(decimal Amount, string Unit) : ObjectiveConditionValue;
