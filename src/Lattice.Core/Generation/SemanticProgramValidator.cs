using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Structural validation for the language-neutral requirement model. It checks that a program is well formed —
/// identifiers, expressions, branch bodies, nesting, function declarations, calls, returns, and collection
/// bindings — without picking a target language; the selected language pack still decides whether a name is
/// writable. The per-shape rules live in the requirement validators this type coordinates.
/// </summary>
public static class SemanticProgramValidator
{
    public const int MaximumRequirements = 64;
    public const int MaximumDepth = 4;
    public const int MaximumNameLength = 64;
    public const int MaximumParameters = 8;

    /// <summary>The parameters and result kind of one declared function; a null entry is undeclared.</summary>
    internal sealed record FunctionSignature(
        ImmutableArray<SemanticValueKind?> ParameterKinds,
        SemanticValueKind? ReturnKind);

    /// <summary>Returns true when the program is structurally valid.</summary>
    public static bool IsValid(SemanticProgram? program)
    {
        if (program is null ||
            program.Requirements.IsDefaultOrEmpty ||
            program.Requirements.Length > MaximumRequirements ||
            program.Collections.IsDefault)
        {
            return false;
        }

        if (program.Collections.Length > MaximumRequirements ||
            !program.Collections.All(IsValidBinding))
        {
            return false;
        }

        if (!FunctionRequirementValidator.TryCollectFunctions(program.Requirements, out var context))
        {
            return false;
        }

        return AreValid(program.Requirements, depth: 0, context);
    }

    /// <summary>Checks early-exit placement without replacing the planner's detailed diagnostics.</summary>
    internal static bool HasValidBreakContext(
        ImmutableArray<ProgramRequirement> requirements, bool insideIteration = false, int depth = 0) =>
        ControlFlowRequirementValidator.HasValidBreakContext(requirements, insideIteration, depth);

    internal static bool AreValid(
        ImmutableArray<ProgramRequirement> requirements,
        int depth,
        RequirementContext context)
    {
        if (requirements.IsDefault ||
            requirements.Length > MaximumRequirements ||
            depth > MaximumDepth)
        {
            return false;
        }

        return requirements.All(requirement => ProgramRequirementValidator.IsValid(requirement, depth, context));
    }

    private static bool IsValidBinding(CollectionBinding binding) =>
        binding is not null &&
        ProgramNameRules.IsValidName(binding.Name) &&
        binding.ElementKind is SemanticCollectionItemKind.Number or SemanticCollectionItemKind.Text;
}
