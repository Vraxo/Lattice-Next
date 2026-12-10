using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class NativeEnglishPropertyQuestionParser
{
    internal static bool TryParseNegatedNamedPredicateQuestion(
        string[] tokens,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        if (tokens.Length is not (4 or 5) ||
            !EnglishGrammarTokens.Is(tokens[0], "Is") ||
            !EnglishGrammarTokens.IsCapitalized(tokens[1]) ||
            EnglishGrammarTokens.Is(tokens[1], "It") ||
            !EnglishGrammarTokens.Is(tokens[2], "not") ||
            !EnglishTermFactory.TryCreateIndividual(tokens[1], allowPronoun: false, out var individual) ||
            !NativeEnglishPropertySyntax.TryParseNegatedPredicate(tokens, 3, tokens.Length, out var predicate))
        {
            return false;
        }

        utterance = new SemanticUtterance(
            UtteranceKind.Question,
            new Negation(EnglishSemanticFactory.Predicate(predicate!, individual!)),
            sourceText);
        return true;
    }

    internal static bool TryParseDefinitePropertyQuestion(
        string[] tokens,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        if (tokens.Length < 4 || !EnglishGrammarTokens.Is(tokens[0], "Is") ||
            !EnglishTermFactory.TryCreateDefiniteDescription(tokens, 1, tokens.Length - 2, out var description) ||
            !EnglishGrammarTokens.IsLowerWord(tokens[^1]) ||
            EnglishGrammarTokens.IsReservedIndividualTerm(tokens[^1]))
        {
            return false;
        }

        utterance = new SemanticUtterance(
            UtteranceKind.Question,
            EnglishSemanticFactory.Predicate(tokens[^1], description!),
            sourceText);
        return true;
    }

    internal static bool TryParseNamedPropertyQuestion(
        string[] tokens,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        if (tokens.Length != 3 ||
            !EnglishGrammarTokens.Is(tokens[0], "Is") ||
            !EnglishGrammarTokens.IsCapitalized(tokens[1]) ||
            EnglishGrammarTokens.Is(tokens[1], "It") ||
            !EnglishTermFactory.TryCreateIndividual(
                tokens[1],
                allowPronoun: false,
                out var individual) ||
            !NativeEnglishPropertySyntax.TryParseNamedIndividualProperty(tokens, 2, 3, out var property))
        {
            return false;
        }

        utterance = new SemanticUtterance(
            UtteranceKind.Question,
            EnglishSemanticFactory.Predicate(property!, individual!),
            sourceText);
        return true;
    }
}
