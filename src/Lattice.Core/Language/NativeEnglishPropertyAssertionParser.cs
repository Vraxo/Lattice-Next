using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class NativeEnglishPropertyAssertionParser
{
    internal static bool TryParseCoordinatedNamedPredicateAssertion(
        string[] tokens,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        if (tokens.Length < 6 ||
            !EnglishGrammarTokens.IsCapitalized(tokens[0]) ||
            EnglishGrammarTokens.Is(tokens[0], "It") ||
            !EnglishGrammarTokens.Is(tokens[1], "is") ||
            !EnglishTermFactory.TryCreateIndividual(
                tokens[0],
                allowPronoun: false,
                out var individual))
        {
            return false;
        }

        var conjunctionIndex = Array.FindIndex(
            tokens,
            2,
            tokens.Length - 2,
            token => EnglishGrammarTokens.Is(token, "and"));

        if (conjunctionIndex < 0 ||
            Array.FindIndex(
                tokens,
                conjunctionIndex + 1,
                tokens.Length - conjunctionIndex - 1,
                token => EnglishGrammarTokens.Is(token, "and")) >= 0 ||
            !TryParseCoordinatedNamedPredicate(
                tokens,
                2,
                conjunctionIndex,
                individual!,
                out var firstMeaning) ||
            !TryParseCoordinatedNamedPredicate(
                tokens,
                conjunctionIndex + 1,
                tokens.Length,
                individual!,
                out var secondMeaning) ||
            (EnglishGrammarTokens.Is(tokens[2], "not") &&
             !EnglishGrammarTokens.Is(tokens[conjunctionIndex + 1], "not") &&
             !EnglishGrammarTokens.IsArticle(tokens[conjunctionIndex + 1])))
        {
            return false;
        }

        utterance = new SemanticUtterance(
            UtteranceKind.Assertion,
            EnglishSemanticFactory.Combine([firstMeaning!, secondMeaning!]),
            sourceText);
        return true;
    }

    internal static bool TryParseNegatedNamedPredicateAssertion(
        string[] tokens,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        if (tokens.Length < 4 ||
            !EnglishGrammarTokens.IsCapitalized(tokens[0]) ||
            EnglishGrammarTokens.Is(tokens[0], "It") ||
            !EnglishGrammarTokens.Is(tokens[1], "is") ||
            !EnglishGrammarTokens.Is(tokens[2], "not") ||
            !EnglishTermFactory.TryCreateIndividual(tokens[0], allowPronoun: false, out var individual))
        {
            return false;
        }

        var conjunctionIndex = Array.FindIndex(
            tokens,
            3,
            token => EnglishGrammarTokens.Is(token, "and"));

        if (conjunctionIndex >= 0)
        {
            if (conjunctionIndex + 1 >= tokens.Length ||
                !EnglishGrammarTokens.Is(tokens[conjunctionIndex + 1], "not") ||
                !NativeEnglishPropertySyntax.TryParseNegatedPredicate(tokens, 3, conjunctionIndex, out var firstPredicate) ||
                !NativeEnglishPropertySyntax.TryParseNegatedPredicate(tokens, conjunctionIndex + 2, tokens.Length, out var secondPredicate))
            {
                return false;
            }

            utterance = new SemanticUtterance(
                UtteranceKind.Assertion,
                EnglishSemanticFactory.Combine(
                [
                    new Negation(EnglishSemanticFactory.Predicate(firstPredicate!, individual!)),
                    new Negation(EnglishSemanticFactory.Predicate(secondPredicate!, individual!))
                ]),
                sourceText);
            return true;
        }

        if (!NativeEnglishPropertySyntax.TryParseNegatedPredicate(tokens, 3, tokens.Length, out var predicate))
        {
            return false;
        }

        utterance = new SemanticUtterance(
            UtteranceKind.Assertion,
            new Negation(EnglishSemanticFactory.Predicate(predicate!, individual!)),
            sourceText);
        return true;
    }

    internal static bool TryParseDefinitePropertyAssertion(
        string[] tokens,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        for (var copulaIndex = 2; copulaIndex < tokens.Length - 1; copulaIndex++)
        {
            if (!EnglishGrammarTokens.Is(tokens[copulaIndex], "is") ||
                !EnglishTermFactory.TryCreateDefiniteDescription(tokens, 0, copulaIndex, out var description) ||
                !NativeEnglishPropertySyntax.TryParseSingleProperty(tokens, copulaIndex + 1, tokens.Length, out var property))
            {
                continue;
            }

            utterance = new SemanticUtterance(
                UtteranceKind.Assertion,
                EnglishSemanticFactory.Predicate(property!, description!),
                sourceText);
            return true;
        }

        if (tokens.Length >= 3 &&
            EnglishGrammarTokens.IsCapitalized(tokens[0]) &&
            !EnglishGrammarTokens.Is(tokens[0], "It") &&
            EnglishGrammarTokens.Is(tokens[1], "is") &&
            EnglishTermFactory.TryCreateIndividual(
                tokens[0],
                allowPronoun: false,
                out var individual) &&
            NativeEnglishPropertySyntax.TryParseNamedIndividualPropertyMeaning(
                tokens,
                2,
                tokens.Length,
                individual!,
                out var meaning))
        {
            utterance = new SemanticUtterance(
                UtteranceKind.Assertion,
                meaning!,
                sourceText);
            return true;
        }

        return false;
    }

    private static bool TryParseCoordinatedNamedPredicate(
        string[] tokens,
        int start,
        int end,
        SemanticTerm individual,
        out SemanticFormula? meaning)
    {
        meaning = null;

        if (start >= end)
        {
            return false;
        }

        var isNegative = EnglishGrammarTokens.Is(tokens[start], "not");
        var predicateStart = isNegative ? start + 1 : start;

        if (predicateStart >= end)
        {
            return false;
        }

        var parsed = isNegative
            ? NativeEnglishPropertySyntax.TryParseNegatedPredicate(tokens, predicateStart, end, out var negativePredicate)
            : NativeEnglishPropertySyntax.TryParseNamedIndividualPredicate(tokens, predicateStart, end, out negativePredicate);

        if (!parsed)
        {
            return false;
        }

        var predicateMeaning = EnglishSemanticFactory.Predicate(negativePredicate!, individual);
        meaning = isNegative ? new Negation(predicateMeaning) : predicateMeaning;
        return true;
    }
}
