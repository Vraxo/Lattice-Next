using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class CollectionExpressionPlanner
{
    internal static bool TryPlanCollectionExpression(
        string resultName,
        string itemName,
        SemanticExpression source,
        SemanticExpression itemExpression,
        string itemBindingName,
        string argumentKind,
        string operationWord,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!ExpressionAvailabilityValidator.TryRequireAvailable(source, defined, out error) ||
            !ExpressionAvailabilityValidator.TryRequireAvailable(itemExpression, defined, out error, itemName))
        {
            return false;
        }

        if (!NameValidator.TryRequireIdentifier(resultName, pack, $"{operationWord} result", out error) ||
            !NameValidator.TryRequireIdentifier(itemName, pack, $"{operationWord} item", out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(source, pack, out var renderedSource))
        {
            error = $"The '{pack.Language}' language pack cannot render the {operationWord} source.";
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(itemExpression, pack, out var renderedItemExpression))
        {
            error = $"The '{pack.Language}' language pack cannot render the {operationWord} expression.";
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = $"emit-{argumentKind}";
                break;
            case 1:
                effect = $"emit-indented-{argumentKind}";
                break;
            case 2:
                effect = $"emit-double-indented-{argumentKind}";
                break;
            default:
                error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("target", resultName)
            .Add("variable", itemName)
            .Add("iterable", renderedSource)
            .Add(itemBindingName, renderedItemExpression);
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect,
                argumentKind,
                resultName,
                bindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        defined.Add(resultName);
        return true;
    }
}
