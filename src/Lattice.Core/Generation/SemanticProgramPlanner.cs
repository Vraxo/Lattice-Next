using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans language-neutral program requirements onto declarative language operations and realizes each
/// statement through the shared sequence pipeline. Every token comes from the selected language pack;
/// this type contains no target-language syntax, task identities, or fixed sample values.
/// </summary>
public static class SemanticProgramPlanner
{
    private const int MaximumRequirements = 64;

    /// <summary>
    /// Request facts that describe capabilities planned by a later migration group. Exposed for
    /// knowledge guard verification.
    /// </summary>
    internal static readonly ImmutableArray<string> DeferredProgramFactPrefixes =
        SemanticProgramIntentGate.DeferredProgramFactPrefixes;

    /// <summary>Plans the ordered requirements of one program into realized statements.</summary>
    public static bool TryPlan(
        SemanticProgram program,
        GenerationLanguagePack pack,
        out ImmutableArray<PlannedProgramStatement> statements,
        out string? error)
    {
        statements = ImmutableArray<PlannedProgramStatement>.Empty;
        error = null;

        if (program is null || pack is null)
        {
            error = "A program plan requires a semantic program and a language pack.";
            return false;
        }

        if (program.Requirements.IsDefaultOrEmpty ||
            program.Requirements.Length > MaximumRequirements)
        {
            error = $"A program plan requires between one and {MaximumRequirements} requirements.";
            return false;
        }

        if (!SemanticProgramValidator.HasValidBreakContext(program.Requirements))
        {
            error = "An early repetition exit must be inside a loop, not across a function or method boundary.";
            return false;
        }

        var planned = ImmutableArray.CreateBuilder<PlannedProgramStatement>();
        var defined = new HashSet<string>(
            program.Collections.IsDefault
                ? Array.Empty<string>()
                : program.Collections.Select(collection => collection.Name),
            StringComparer.Ordinal);
        var context = new SemanticPlanningContext(pack, new SequenceGenerationPipeline(), planned);
        if (!SemanticRequirementPlanner.TryPlanRequirements(
                program.Requirements,
                depth: 0,
                defined,
                context,
                out error))
        {
            return false;
        }

        statements = planned.ToImmutable();
        return true;
    }

    /// <summary>
    /// Plans and renders a program from extracted request facts. Returns false when the facts describe a
    /// capability that another path still owns, so that no partial program is ever emitted.
    /// </summary>
    public static bool TryGenerateProgram(
        ImmutableArray<SequenceSemanticFact> facts,
        GenerationLanguagePack pack,
        out string code,
        out ImmutableArray<PlannedProgramStatement> statements,
        out string? error)
    {
        code = string.Empty;
        statements = ImmutableArray<PlannedProgramStatement>.Empty;
        error = null;

        if (facts.IsDefaultOrEmpty)
        {
            error = "A generated program requires extracted semantic facts.";
            return false;
        }

        if (pack is null)
        {
            error = "A program plan requires a semantic program and a language pack.";
            return false;
        }

        if (!SemanticProgramFactMapper.TryCreate(facts, pack.ExampleData, out var program, out error) ||
            program is null)
        {
            return false;
        }

        if (!SemanticProgramIntentGate.TryValidateIntent(facts, program, out error))
        {
            return false;
        }

        if (!TryPlan(program, pack, out statements, out error))
        {
            return false;
        }

        code = Render(statements);
        return code.Length > 0;
    }

    /// <summary>Renders planned statements as ordered source lines.</summary>
    public static string Render(ImmutableArray<PlannedProgramStatement> statements)
    {
        if (statements.IsDefaultOrEmpty)
        {
            return string.Empty;
        }

        return string.Join('\n', statements.Select(statement => statement.Text));
    }
}
