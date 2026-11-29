using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans output requirements, including sign-classification expansion.
/// </summary>
internal static class OutputPlanner
{
    internal static bool TryPlanOutput(
        OutputRequirement output,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!ExpressionAvailabilityValidator.TryRequireAvailable(output.Value, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(output.Value, pack, out var rendered))
        {
            error = $"The '{pack.Language}' language pack cannot render a requested output value.";
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "write-standard-output";
                break;
            case 1:
                effect = "write-standard-output-indented-expression";
                break;
            case 2:
                effect = "write-standard-output-double-indented-expression";
                break;
            case 3:
                effect = "write-standard-output-triple-indented-expression";
                break;
            default:
                error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
                return false;
        }

        return StatementEmitter.TryEmit(
            pack,
            pipeline,
            effect,
            argumentKind: "expression",
            argumentValue: rendered,
            ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
            depth,
            defined,
            planned,
            out error);
    }

    /// <summary>
    /// Expands a sign classification into the statements that carry it: one assignment of the value, then one
    /// independent branch per label, comparing the value against the definitional boundary of zero. A label is
    /// reported as a capitalised word, which is how these single-word labels read as output.
    /// </summary>
    internal static ImmutableArray<ProgramRequirement> ExpandSignClassification(
        SignClassificationRequirement classification)
    {
        var value = new SemanticNameExpression(classification.VariableName);
        var zero = new SemanticNumberExpression("0");

        return ImmutableArray.Create<ProgramRequirement>(
            new AssignmentRequirement(classification.VariableName, classification.Value),
            Branch(SemanticExpressionOperator.GreaterThan, classification.PositiveLabel),
            Branch(SemanticExpressionOperator.LessThan, classification.NegativeLabel),
            Branch(SemanticExpressionOperator.Equal, classification.ZeroLabel));

        ConditionalRequirement Branch(SemanticExpressionOperator comparison, string label) =>
            new(
                new SemanticBinaryExpression(comparison, value, zero),
                ImmutableArray.Create<ProgramRequirement>(
                    new OutputRequirement(new SemanticTextExpression(OutputPlanner.AsReportedLabel(label)))),
                ImmutableArray<ProgramRequirement>.Empty);
    }

    internal static string AsReportedLabel(string label)
    {
        var trimmed = label.Trim();
        return trimmed.Length == 0
            ? trimmed
            : char.ToUpperInvariant(trimmed[0]) + trimmed[1..];
    }
}
