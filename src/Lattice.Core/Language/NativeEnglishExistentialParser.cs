using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class NativeEnglishExistentialParser
{
    internal static bool TryParseExistenceQuestion(
        string[] tokens,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        if (tokens.Length < 4 ||
            !EnglishGrammarTokens.Is(tokens[0], "Is") ||
            !EnglishGrammarTokens.Is(tokens[1], "there") ||
            !TryCreateExistentialFormula(tokens, 2, tokens.Length, out var meaning))
        {
            return false;
        }

        utterance = new SemanticUtterance(UtteranceKind.Question, meaning!, sourceText);
        return true;
    }

    internal static bool TryParseExistentialAssertion(
        string[] tokens,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        if (tokens.Length < 4 ||
            !EnglishGrammarTokens.Is(tokens[0], "There") ||
            !EnglishGrammarTokens.Is(tokens[1], "is") ||
            !TryCreateExistentialFormula(tokens, 2, tokens.Length, out var meaning))
        {
            return false;
        }

        utterance = new SemanticUtterance(UtteranceKind.Assertion, meaning!, sourceText);
        return true;
    }

    private static bool TryCreateExistentialFormula(
        string[] tokens,
        int start,
        int end,
        out ExistentialQuantification? meaning)
    {
        meaning = null;

        if (start >= end || !EnglishGrammarTokens.IsArticle(tokens[start]) ||
            !EnglishDescriptionParser.TryParseDescription(tokens, start + 1, end, expectPluralHead: false, out var description))
        {
            return false;
        }

        var variable = new VariableTerm(EnglishGrammarTokens.CreateIdentifier("x"));
        meaning = new ExistentialQuantification(
            variable,
            description!.ToExistentialConditions(variable));
        return true;
    }
}