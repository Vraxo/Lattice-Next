using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class FileReadPlanner
{
    /// <summary>
    /// Plans a file read: the pack supplies the way a file is opened and bound to a name, and the body is
    /// planned one level deeper with the stream name available.
    /// </summary>
    internal static bool TryPlanFileRead(
        FileReadRequirement fileRead,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (depth > 1)
        {
            error = "A file read is planned at the top level of a program or inside one guarded block.";
            return false;
        }

        if (!NameValidator.TryRequireIdentifier(fileRead.StreamName, pack, "file stream name", out error))
        {
            return false;
        }

        if (fileRead.Body.IsDefaultOrEmpty)
        {
            error = "A file read needs at least one statement in its body.";
            return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("path", fileRead.Path)
            .Add("file", fileRead.StreamName);
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect: depth == 0 ? "read-text-file" : "read-text-file-indented",
                argumentKind: "path",
                argumentValue: fileRead.Path,
                bindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        defined.Add(fileRead.StreamName);
        return RequirementPlanner.TryPlanRequirements(fileRead.Body, depth + 1, defined, pack, pipeline, planned, out error);
    }
}
