using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class SerializePlanner
{
    /// <summary>
    /// Plans one serialization step inside an open stream. The format name the request uses selects the
    /// pack operation that spells it, so no call name is decided here.
    /// </summary>
    internal static bool TryPlanSerialize(
        SerializeRequirement serialize,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (depth != 1)
        {
            error = "A serialization step is planned inside the stream it writes through.";
            return false;
        }

        if (!ExpressionAvailabilityValidator.TryRequireAvailable(serialize.Value, defined, out error) ||
            !StreamRequirementValidator.TryRequireStream(serialize.StreamName, defined, out error) ||
            !SemanticExpressionRenderer.TryRender(serialize.Value, pack, out var renderedValue))
        {
            return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("value", renderedValue)
            .Add("file", serialize.StreamName)
            .Add("indent", serialize.Indent);
        return StatementEmitter.TryEmit(
            pack,
            pipeline,
            effect: "serialize-value-to-stream",
            argumentKind: "serialization-format",
            argumentValue: serialize.Format,
            bindings,
            depth,
            defined,
            planned,
            out error);
    }
}
