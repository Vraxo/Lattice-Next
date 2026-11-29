using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Holds the active language pack, sequence generation pipeline, and statement accumulator for one
/// program plan, realizing semantic operation goals into planned statements.
/// </summary>
internal sealed class SemanticPlanningContext
{
    internal const int MaximumDepth = 4;
    internal const int MaximumStatements = 256;

    private readonly SequenceGenerationPipeline pipeline;
    private readonly ImmutableArray<PlannedProgramStatement>.Builder planned;

    internal SemanticPlanningContext(
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned)
    {
        Pack = pack;
        this.pipeline = pipeline;
        this.planned = planned;
    }

    internal GenerationLanguagePack Pack { get; }

    internal bool TryEnsureStatementCapacity(out string? error)
    {
        if (planned.Count >= MaximumStatements)
        {
            error = $"A program plan supports at most {MaximumStatements} statements.";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Closes a block the planner has finished, for languages that mark the end of one. A language whose blocks
    /// end by indentation declares no such operation, so the close is simply not planned.
    /// </summary>
    internal bool TryCloseBlock(int bodyDepth, out string? error)
    {
        error = null;
        var depth = bodyDepth - 1;
        string effect;
        switch (depth)
        {
            case 0:
                effect = "close-block";
                break;
            case 1:
                effect = "close-indented-block";
                break;
            case 2:
                effect = "close-double-indented-block";
                break;
            case 3:
                effect = "close-triple-indented-block";
                break;
            default:
                error = $"Program statements support at most {MaximumDepth} levels of nested blocks.";
                return false;
        }

        if (!Pack.Operations.Any(operation =>
                string.Equals(operation.Effect, effect, StringComparison.Ordinal)))
        {
            return true;
        }

        return TryEmit(
            effect,
            argumentKind: "block-close",
            argumentValue: "block-close",
            ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
            depth,
            new HashSet<string>(StringComparer.Ordinal),
            out error);
    }

    internal bool TryEmit(
        string effect,
        string argumentKind,
        string argumentValue,
        ImmutableDictionary<string, string> bindings,
        int depth,
        IReadOnlySet<string> defined,
        out string? error,
        ImmutableArray<string> additionalCapabilities = default)
    {
        var capabilities = defined
            .Select(name => $"variable:{name}")
            .Concat(additionalCapabilities.IsDefaultOrEmpty
                ? Enumerable.Empty<string>()
                : additionalCapabilities)
            .Order(StringComparer.Ordinal)
            .ToImmutableArray();
        var goal = new GenerationGoal(effect, argumentKind, argumentValue, capabilities)
        {
            Bindings = bindings
        };

        if (!pipeline.TryGenerate(Pack, goal, out var result, out error))
        {
            return false;
        }

        if (result!.SearchLimitReached)
        {
            error = $"The planned statement '{effect}' reached the sequence generation search limit.";
            return false;
        }

        planned.Add(new PlannedProgramStatement(
            depth,
            effect,
            result.SelectedOperationId,
            result.Text));
        return true;
    }
}
