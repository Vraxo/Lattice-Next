using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Realizes one operation through the shared sequence pipeline and appends the resulting statement.
/// </summary>
internal static class StatementEmitter
{
    internal static bool TryEmitAssignment(
        string variableName,
        string renderedValue,
        int depth,
        IReadOnlySet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error,
        bool targetIsIdentifier = true)
    {
        error = null;
        if (targetIsIdentifier &&
            !NameValidator.TryRequireIdentifier(variableName, pack, "assignment target", out error))
        {
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-assignment";
                break;
            case 1:
                effect = "emit-indented-assignment";
                break;
            case 2:
                effect = "emit-double-indented-assignment";
                break;
            case 3:
                effect = "emit-triple-indented-assignment";
                break;
            default:
                error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("target", variableName)
            .Add("expression", renderedValue);
        return StatementEmitter.TryEmit(
            pack,
            pipeline,
            effect,
            argumentKind: "assignment",
            argumentValue: variableName,
            bindings,
            depth,
            defined,
            planned,
            out error);
    }

    internal static bool TryEmitLoopHeader(
        string itemName,
        string renderedSource,
        int depth,
        IReadOnlySet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!NameValidator.TryRequireIdentifier(itemName, pack, "loop item", out error))
        {
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-loop-header";
                break;
            case 1:
                effect = "emit-indented-loop-header";
                break;
            case 2:
                effect = "emit-double-indented-loop-header";
                break;
            default:
                error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("variable", itemName)
            .Add("iterable", renderedSource);
        return StatementEmitter.TryEmit(
            pack,
            pipeline,
            effect,
            argumentKind: "loop-header",
            argumentValue: renderedSource,
            bindings,
            depth,
            defined,
            planned,
            out error);
    }

    /// <summary>
    /// Closes a block the planner has finished, for languages that mark the end of one. A language whose blocks
    /// end by indentation declares no such operation, so the close is simply not planned.
    /// </summary>
    internal static bool TryCloseBlock(
        int bodyDepth,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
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
                error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
                return false;
        }

        if (!pack.Operations.Any(operation =>
                string.Equals(operation.Effect, effect, StringComparison.Ordinal)))
        {
            return true;
        }

        return StatementEmitter.TryEmit(
            pack,
            pipeline,
            effect,
            argumentKind: "block-close",
            argumentValue: "block-close",
            ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
            depth,
            new HashSet<string>(StringComparer.Ordinal),
            planned,
            out error);
    }

    internal static bool TryEmit(
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        string effect,
        string argumentKind,
        string argumentValue,
        ImmutableDictionary<string, string> bindings,
        int depth,
        IReadOnlySet<string> defined,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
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

        if (!pipeline.TryGenerate(pack, goal, out var result, out error))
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
