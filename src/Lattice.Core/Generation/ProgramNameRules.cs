using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>The spelling rules the language-neutral program model applies to names, labels, paths, and formats.</summary>
internal static class ProgramNameRules
{
    private const int MaximumPathLength = 512;

    internal static bool IsValidQualifiedName(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name.Length <= 128 &&
        name.Split('.', StringSplitOptions.None) is { Length: >= 1 and <= 4 } segments &&
        segments.All(IsValidName);

    internal static bool IsValidFormat(string? format) =>
        !string.IsNullOrWhiteSpace(format) &&
        format.Length <= 32 &&
        format.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');

    internal static bool IsValidIndent(string? indent) =>
        !string.IsNullOrWhiteSpace(indent) &&
        indent.Length <= 8 &&
        indent.All(char.IsAsciiDigit);

    internal static bool IsValidModuleName(string? module) =>
        !string.IsNullOrWhiteSpace(module) &&
        module.Length <= 128 &&
        module.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '_');

    internal static bool IsValidPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) &&
        path.Length <= MaximumPathLength &&
        !path.Any(character => char.IsControl(character));

    internal static bool ReferencesName(SemanticExpression expression, string name) =>
        SemanticExpressionAnalysis.IsValid(expression) &&
        SemanticExpressionAnalysis.GetReferencedNames(expression).Contains(name, StringComparer.Ordinal);

    internal static bool IsValidLabel(string label) =>
        !string.IsNullOrWhiteSpace(label) &&
        label.Length <= 128 &&
        !label.Contains('\n') &&
        !label.Contains('\r');

    internal static bool IsValidName(string? name)
    {
        if (string.IsNullOrEmpty(name) ||
            name.Length > SemanticProgramValidator.MaximumNameLength ||
            char.IsDigit(name[0]) ||
            !(char.IsAsciiLetter(name[0]) || name[0] == '_'))
        {
            return false;
        }

        return name.All(character =>
            char.IsAsciiLetterOrDigit(character) || character == '_');
    }
    internal static bool IsValidValueKind(SemanticValueKind kind) => Enum.IsDefined(kind);
}
