using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class ImportPlanner
{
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
}
