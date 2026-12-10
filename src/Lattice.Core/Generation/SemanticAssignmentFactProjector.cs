using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects assignment and call statements onto requirement events.
/// </summary>
internal static class SemanticAssignmentFactProjector
{
    private const string AssignmentTargetFactId = "program.assignment.target";
    private const string AssignmentValueFactId = "program.assignment.value";
    private const string OutputValueId = "value";

    internal static bool TryProjectAssignments(
        ImmutableArray<SequenceSemanticFact> facts,
        ImmutableArray<RequirementEvent>.Builder events,
        ref int eventOrder,
        out string? error)
    {
        error = null;
        var assignmentTarget = facts.FirstOrDefault(fact => fact.Id == AssignmentTargetFactId);
        var assignmentValue = facts.FirstOrDefault(fact => fact.Id == AssignmentValueFactId);
        if (assignmentTarget is null && assignmentValue is null)
        {
            return true;
        }

        if (assignmentTarget is null || assignmentValue is null ||
            !TryGetNames(assignmentTarget, out var variableNames) ||
            !TryGetExpressions(assignmentValue, OutputValueId, out var values) ||
            variableNames.IsDefaultOrEmpty ||
            variableNames.Length != values.Length ||
            variableNames.Any(string.IsNullOrWhiteSpace))
        {
            error = "A generic assignment requires aligned variable names and typed value expressions.";
            return false;
        }

        var targetPositions = GetCollectionPositions(assignmentTarget, "name", variableNames.Length);
        var valuePositions = GetCollectionPositions(assignmentValue, OutputValueId, values.Length);
        for (var index = 0; index < variableNames.Length; index++)
        {
            events.Add(new RequirementEvent(
                Math.Min(targetPositions[index], valuePositions[index]),
                eventOrder++,
                new AssignmentRequirement(variableNames[index], values[index])));
        }

        return true;
    }
}
