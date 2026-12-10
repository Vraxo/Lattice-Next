using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects output requirements: captured-output cues and typed or branching outputs.
/// </summary>
internal static class SemanticOutputFactProjector
{
    private const string OutputFactId = "program.requirement.output";
    private const string CapturedOutputFactId = "value.output";
    private const string CapturedOutputValueId = "content";
    private const string ExpressionOutputFactPrefix = "value.output.expression";
    private const string OutputValueId = "value";
    private const string BranchSeparatorValueId = "branch";

    /// <summary>
    /// Projects the output a request names in words — "print Hello World", "outputs Done" — onto one output
    /// requirement. A typed output requirement is projected first, and a family that reports something itself
    /// has already declared an output, so this only fills the gap a captured value would otherwise leave.
    /// </summary>
    internal static bool TryProjectCapturedOutput(
        ImmutableArray<SequenceSemanticFact> facts,
        ImmutableArray<ProgramRequirement>.Builder declarations,
        ImmutableArray<RequirementEvent>.Builder events,
        ref int eventOrder)
    {
        // Anything else the request states keeps its own path: a declared loop, an arithmetic expression, or a
        // typed output is not something a captured value can stand in for.
        if (facts.Any(fact => fact.Id == OutputFactId) ||
            facts.Any(fact => fact.Id.StartsWith(ExpressionOutputFactPrefix, StringComparison.Ordinal)) ||
            facts.Any(fact => fact.Id.StartsWith("program.", StringComparison.Ordinal) &&
                !IsOutputCue(fact.Id)) ||
            declarations.Any(requirement => requirement is OutputRequirement) ||
            events.Any(item => item.Requirement is OutputRequirement))
        {
            return true;
        }

        var captured = facts.FirstOrDefault(fact =>
            fact.Id == CapturedOutputFactId &&
            fact.Values.TryGetValue(CapturedOutputValueId, out var value) &&
            !string.IsNullOrWhiteSpace(value));
        if (captured is null)
        {
            return true;
        }

        // A captured output is reported after everything the request states first.
        events.Add(new RequirementEvent(
            int.MaxValue,
            eventOrder++,
            new OutputRequirement(new SemanticTextExpression(captured.Values[CapturedOutputValueId]))));
        return true;
    }

    /// <summary>Whether a program fact is one of the cues a captured output is read through.</summary>
    private static bool IsOutputCue(string factId) =>
        factId is "program.output" or "program.output.start" ||
        factId.StartsWith("program.assignment", StringComparison.Ordinal);

    internal static bool TryProjectOutputs(
        ImmutableArray<SequenceSemanticFact> facts,
        ImmutableArray<RequirementEvent>.Builder events,
        ref int eventOrder,
        out int? branchSeparatorPosition,
        out string? error)
    {
        error = null;
        branchSeparatorPosition = null;
        var outputFact = facts.FirstOrDefault(fact => fact.Id == OutputFactId);
        if (outputFact is null)
        {
            return true;
        }

        if (!TryGetExpressions(outputFact, OutputValueId, out var outputValues))
        {
            if (outputFact.Values.ContainsKey(OutputValueId) ||
                outputFact.Collections.ContainsKey(OutputValueId))
            {
                error = "A generic output requirement requires typed value expressions.";
                return false;
            }

            outputValues = ImmutableArray<SemanticExpression>.Empty;
        }

        if (!outputValues.IsDefaultOrEmpty)
        {
            var outputPositions = GetCollectionPositions(outputFact, OutputValueId, outputValues.Length);
            for (var index = 0; index < outputValues.Length; index++)
            {
                events.Add(new RequirementEvent(
                    outputPositions[index],
                    eventOrder++,
                    new OutputRequirement(outputValues[index])));
            }
        }

        if (outputFact.Values.ContainsKey(BranchSeparatorValueId) &&
            outputFact.ValuePositions is not null &&
            outputFact.ValuePositions.TryGetValue(BranchSeparatorValueId, out var separatorPosition))
        {
            branchSeparatorPosition = separatorPosition;
        }

        return true;
    }
}
