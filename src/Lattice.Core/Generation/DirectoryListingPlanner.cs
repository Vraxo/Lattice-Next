using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class DirectoryListingPlanner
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
}
