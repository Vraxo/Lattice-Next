namespace Lattice.Core.Generation;

/// <summary>The identifier, delimiter, and semantic-expression-kind rules the sequence knowledge obeys.</summary>
internal static class SequenceKnowledgeVocabulary
{
    internal const int MaximumIdentifierLength = 128;
    internal const int MaximumDelimiterLength = 32;

    internal static bool IsValidSemanticExpressionKind(string? kind) =>
        kind is null or "arithmetic" or "boolean" or "value" or "text" or "functionCall" or "arguments" or "comparisonOperator";

    internal static bool IsValidIdentifier(string value) =>
        value.Length is > 0 and <= MaximumIdentifierLength &&
        !string.IsNullOrWhiteSpace(value) &&
        value.All(character =>
            char.IsAsciiLetterOrDigit(character) ||
            character is '.' or '-' or '_' or ':');

    internal static bool IsValidDelimiter(string value) =>
        value.Length is > 0 and <= MaximumDelimiterLength;
}
