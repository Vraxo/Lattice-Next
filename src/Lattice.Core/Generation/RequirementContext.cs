using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// What the surrounding requirements make available to the requirement being validated: the program's function
/// declarations, the enclosing function's declared names, and the enclosing function's result kind when the
/// requirement is inside a function body.
/// </summary>
internal sealed record RequirementContext(
    ImmutableDictionary<string, SemanticProgramValidator.FunctionSignature> Functions,
    ImmutableDictionary<string, SemanticValueKind> FunctionResults,
    ImmutableDictionary<string, SemanticValueKind> Names,
    bool InsideDeclaration,
    SemanticValueKind? ReturnKind,
    bool InsideIteration)
{
    public static RequirementContext Empty { get; } = new(
        ImmutableDictionary.Create<string, SemanticProgramValidator.FunctionSignature>(StringComparer.Ordinal),
        ImmutableDictionary.Create<string, SemanticValueKind>(StringComparer.Ordinal),
        ImmutableDictionary.Create<string, SemanticValueKind>(StringComparer.Ordinal),
        false,
        null,
        false);
}
