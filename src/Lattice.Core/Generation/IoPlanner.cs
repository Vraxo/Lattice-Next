using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans import, file, stream, serialization, and directory-listing requirements.
/// </summary>
internal static class IoPlanner
{
    /// <summary>
    /// Plans a directory listing: the pack supplies the scan, the ordering, and the entry binding, while
    /// the sort key and the body come from the requirement.
    /// </summary>
    internal static bool TryPlanDirectoryListing(
        DirectoryListingRequirement listing,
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
            error = "A directory listing is planned one level deep at most.";
            return false;
        }

        if (!ExpressionAvailabilityValidator.TryRequireAvailable(listing.Directory, defined, out error) ||
            !ExpressionAvailabilityValidator.TryRequireAvailable(
                listing.SortKey,
                defined,
                out error,
                listing.ItemName) ||
            !SemanticExpressionRenderer.TryRender(listing.Directory, pack, out var renderedDirectory) ||
            !SemanticExpressionRenderer.TryRender(listing.SortKey, pack, out var renderedKey))
        {
            return false;
        }

        var effect = depth == 0 ? "emit-directory-loop-header" : "emit-indented-directory-loop-header";
        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("directory", renderedDirectory)
            .Add("item", listing.ItemName)
            .Add("key", renderedKey);
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect,
                argumentKind: "directory-loop-header",
                argumentValue: renderedDirectory,
                bindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        defined.Add(listing.ItemName);
        return RequirementPlanner.TryPlanRequirements(listing.Body, depth + 1, defined, pack, pipeline, planned, out error);
    }

    /// <summary>
    /// Plans one import: the pack spells how a module is made available, so no language syntax is
    /// decided here.
    /// </summary>
    internal static bool TryPlanImport(
        ImportRequirement import,
        int depth,
        IReadOnlySet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (depth != 0)
        {
            error = "An import is planned at the top level of a program.";
            return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("module", import.Module);
        return StatementEmitter.TryEmit(
            pack,
            pipeline,
            effect: "emit-import",
            argumentKind: "module-name",
            argumentValue: import.Module,
            bindings,
            depth,
            defined,
            planned,
            out error);
    }

    /// <summary>
    /// Plans a file read: the pack supplies the way a file is opened and bound to a name, and the body is
    /// planned one level deeper with the stream name available.
    /// </summary>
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
            !IoPlanner.TryRequireStream(serialize.StreamName, defined, out error) ||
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
            !IoPlanner.TryRequireStream(deserialize.StreamName, defined, out error))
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

    internal static bool TryRequireStream(
        string streamName,
        IReadOnlySet<string> defined,
        out string? error)
    {
        error = null;
        if (!defined.Contains(streamName))
        {
            error = $"The program reads or writes the stream '{streamName}' before opening it.";
            return false;
        }

        return true;
    }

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
