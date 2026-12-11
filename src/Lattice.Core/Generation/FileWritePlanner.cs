using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class FileWritePlanner
{
    /// <summary>
    /// Plans a file write: the pack spells the opening line, and the body writes through the stream it names.
    /// </summary>
    internal static bool TryPlanFileWrite(
        FileWriteRequirement fileWrite,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (depth != 0)
        {
            error = "A file write is planned at the top level of a program.";
            return false;
        }

        if (!NameValidator.TryRequireIdentifier(fileWrite.StreamName, pack, "file stream name", out error))
        {
            return false;
        }

        if (fileWrite.Body.IsDefaultOrEmpty)
        {
            error = "A file write needs at least one statement in its body.";
            return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("path", fileWrite.Path)
            .Add("file", fileWrite.StreamName);
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect: "write-text-file",
                argumentKind: "path",
                argumentValue: fileWrite.Path,
                bindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        defined.Add(fileWrite.StreamName);
        return RequirementPlanner.TryPlanRequirements(fileWrite.Body, depth + 1, defined, pack, pipeline, planned, out error);
    }
}
