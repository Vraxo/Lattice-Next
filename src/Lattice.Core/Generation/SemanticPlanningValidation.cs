namespace Lattice.Core.Generation;

/// <summary>
/// Validates planning-time symbol spellings, API contract names, and definite-assignment availability
/// against the selected language pack and current scope.
/// </summary>
internal static class SemanticPlanningValidation
{
    /// <summary>
    /// Requires a name the pack can spell: one identifier, or identifiers joined by the separator the pack
    /// writes between a module and the member it exposes, such as a library error type.
    /// </summary>
    internal static bool TryRequireQualifiedName(
        string name,
        GenerationLanguagePack pack,
        string description,
        out string qualified,
        out string? error)
    {
        qualified = string.Empty;
        error = null;
        if (string.IsNullOrWhiteSpace(name) || pack.InputSyntax is not { } syntax)
        {
            error = $"The {description} '{name}' is not a name of the '{pack.Language}' language pack.";
            return false;
        }

        var segments = name.Split('.', StringSplitOptions.None);
        if (segments.Length > 4 ||
            segments.Any(segment => !GenerationInputSyntaxParser.IsIdentifier(segment, syntax)))
        {
            error = $"The {description} '{name}' is not a name of the '{pack.Language}' language pack.";
            return false;
        }

        qualified = string.Join(syntax.MemberAccessFormat?.Separator ?? ".", segments);
        return true;
    }

    internal static bool TryRequireIdentifier(
        string name,
        GenerationLanguagePack pack,
        string description,
        out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(name) ||
            pack.InputSyntax is not { } syntax ||
            !GenerationInputSyntaxParser.IsIdentifier(name, syntax))
        {
            error = $"The {description} '{name}' is not an identifier of the '{pack.Language}' language pack.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Requires that an API contract is spelled like the knowledge spells its ids, so a contract the knowledge
    /// could not have declared is refused before any operation is selected.
    /// </summary>
    internal static bool TryRequireContract(string contract, out string? error)
    {
        if (string.IsNullOrWhiteSpace(contract) ||
            contract.Length > 128 ||
            !contract.All(character =>
                char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
        {
            error = $"'{contract}' is not a valid API contract identifier.";
            return false;
        }

        error = null;
        return true;
    }

    internal static bool TryRequireAvailable(
        SemanticExpression expression,
        IReadOnlySet<string> defined,
        out string? error,
        params string[] boundByRequirement)
    {
        error = null;
        var bound = boundByRequirement;
        foreach (var name in SemanticExpressionAnalysis.GetBoundNames(expression))
        {
            if (!bound.Contains(name, StringComparer.Ordinal))
            {
                bound = [.. bound, name];
            }
        }

        foreach (var name in SemanticExpressionAnalysis.GetReferencedNames(expression))
        {
            if (!defined.Contains(name) &&
                !bound.Contains(name, StringComparer.Ordinal))
            {
                error = $"The program uses the value '{name}' before any requirement defines it.";
                return false;
            }
        }

        return true;
    }
}
