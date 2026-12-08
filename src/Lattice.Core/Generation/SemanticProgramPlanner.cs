using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans language-neutral program requirements onto declarative language operations and realizes each
/// statement through the shared sequence pipeline. Every token comes from the selected language pack;
/// this type contains no target-language syntax, task identities, or fixed sample values.
/// </summary>
/// <remarks>
/// This facade owns only the public entry points: eligibility gating lives in
/// <see cref="ProgramPlanGate"/>, the requirement walk in <see cref="RequirementPlanner"/>, and each
/// statement family in its own planner class.
/// </remarks>
public static class SemanticProgramPlanner
{
    /// <summary>
    /// Request facts that describe capabilities planned by a later migration group. A request that carries
    /// one of them is left to its own path instead of being planned from its generic requirements. Every
    /// prefix here still matches a fact that extraction can produce; `SequenceKnowledgeGuardTests` fails when
    /// one stops doing so, so the list shrinks as each family moves onto generic requirements.
    /// </summary>
    internal static readonly ImmutableArray<string> DeferredProgramFactPrefixes =
        ProgramPlanGate.DeferredProgramFactPrefixes;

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
            program.Requirements.Length > PlanLimits.MaximumRequirements)
        {
            error = $"A program plan requires between one and {PlanLimits.MaximumRequirements} requirements.";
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
        if (!RequirementPlanner.TryPlanRequirements(
                program.Requirements,
                depth: 0,
                defined,
                pack,
                new SequenceGenerationPipeline(),
                planned,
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
        out string? error) =>
        TryGenerateProgram(facts, pack, out code, out statements, out _, out error);

    /// <summary>Plans the request and also exposes its validated language-neutral requirement tree.</summary>
    public static bool TryGenerateProgram(
        ImmutableArray<SequenceSemanticFact> facts,
        GenerationLanguagePack pack,
        out string code,
        out ImmutableArray<PlannedProgramStatement> statements,
        out SemanticProgram? semanticProgram,
        out string? error)
    {
        code = string.Empty;
        statements = ImmutableArray<PlannedProgramStatement>.Empty;
        semanticProgram = null;
        error = null;

        if (facts.IsDefaultOrEmpty)
        {
            error = "A generated program requires extracted semantic facts.";
            return false;
        }

        if (!SemanticProgramFactMapper.TryCreate(facts, pack.ExampleData, out var program, out error) ||
            program is null)
        {
            return false;
        }

        if (ProgramPlanGate.HasDeferredProgramIntent(facts, program))
        {
            error = "The request describes a capability that is not planned by the scalar program planner.";
            return false;
        }

        if (!ProgramPlanGate.CarriesDeclaredIntent(program.Requirements) && ProgramPlanGate.HasUnmappedScalarIntent(facts))
        {
            error = "The request expresses an output or arithmetic intent that its requirements do not carry.";
            return false;
        }

        if (!TryPlan(program, pack, out statements, out error))
        {
            return false;
        }

        code = Render(statements);
        if (code.Length == 0)
        {
            return false;
        }

        semanticProgram = program;
        return true;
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
