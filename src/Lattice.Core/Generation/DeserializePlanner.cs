using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class DeserializePlanner
{
    /// <summary>
    /// Plans one decode step inside an open stream, binding the value it reads back to a name.
    /// </summary>
    internal static bool TryPlanDeserialize(
        DeserializeRequirement deserialize,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (depth is not (1 or 2))
        {
            error = "A decode step is planned inside the stream it reads from.";
            return false;
        }

        if (!NameValidator.TryRequireIdentifier(deserialize.ResultName, pack, "decoded value name", out error) ||
            !StreamRequirementValidator.TryRequireStream(deserialize.StreamName, defined, out error))
        {
            return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("file", deserialize.StreamName)
            .Add("result", deserialize.ResultName);
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect: depth == 1
                    ? "deserialize-value-from-stream"
                    : "deserialize-value-from-stream-indented",
                argumentKind: "serialization-format",
                argumentValue: deserialize.Format,
                bindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        defined.Add(deserialize.ResultName);
        return true;
    }
}
