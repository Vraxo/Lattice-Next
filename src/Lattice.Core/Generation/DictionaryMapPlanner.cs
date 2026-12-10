using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class DictionaryMapPlanner
{
    /// <summary>
    /// Plans a dictionary comprehension: the key and value expressions are rendered over the bound item and the
    /// pack supplies the braces, the separators, and the comprehension clause.
    /// </summary>
    internal static bool TryPlanDictionaryMap(
        DictionaryMapRequirement dictionaryMap,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!ExpressionAvailabilityValidator.TryRequireAvailable(dictionaryMap.Source, defined, out error) ||
            !ExpressionAvailabilityValidator.TryRequireAvailable(dictionaryMap.Value, defined, out error, dictionaryMap.ItemName))
        {
            return false;
        }

        if (!NameValidator.TryRequireIdentifier(dictionaryMap.ResultName, pack, "dictionary result", out error) ||
            !NameValidator.TryRequireIdentifier(dictionaryMap.ItemName, pack, "dictionary item", out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(dictionaryMap.Source, pack, out var renderedSource) ||
            !SemanticExpressionRenderer.TryRender(dictionaryMap.Value, pack, out var renderedValue))
        {
            error = $"The '{pack.Language}' language pack cannot render a requested dictionary mapping.";
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-dictionary-map-binding";
                break;
            case 1:
                effect = "emit-indented-dictionary-map-binding";
                break;
            case 2:
                effect = "emit-double-indented-dictionary-map-binding";
                break;
            default:
                error = "Program statements support at most 3 levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("target", dictionaryMap.ResultName)
            .Add("key", dictionaryMap.ItemName)
            .Add("variable", dictionaryMap.ItemName)
            .Add("expression", renderedValue)
            .Add("iterable", renderedSource);
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect,
                argumentKind: "dictionary-map-binding",
                argumentValue: dictionaryMap.ResultName,
                bindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        defined.Add(dictionaryMap.ResultName);
        return true;
    }
}
