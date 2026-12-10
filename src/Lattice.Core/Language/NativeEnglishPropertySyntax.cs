using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class NativeEnglishPropertySyntax
{
    internal static bool TryParseNegatedPredicate(
        string[] tokens,
        int start,
        int end,
        out string? predicate)
    {
        predicate = null;

        if (end - start == 2 &&
            EnglishGrammarTokens.IsArticle(tokens[start]) &&
            EnglishGrammarTokens.IsLowerWord(tokens[start + 1]) &&
            !EnglishGrammarTokens.IsReservedIndividualTerm(tokens[start + 1]) &&
            !EnglishMorphology.IsPlural(tokens[start + 1]))
        {
            predicate = tokens[start + 1].ToLowerInvariant();
            return true;
        }

        return end - start == 1 &&
            TryParseNamedIndividualProperty(tokens, start, end, out predicate);
    }

    internal static bool TryParseNamedIndividualPropertyMeaning(
        string[] tokens,
        int start,
        int end,
        SemanticTerm individual,
        out SemanticFormula? meaning)
    {
        meaning = null;

        var conjunctionIndex = Array.FindIndex(
            tokens,
            start,
            end - start,
            token => EnglishGrammarTokens.Is(token, "and"));

        if (conjunctionIndex < 0)
        {
            if (!TryParseNamedIndividualPredicate(tokens, start, end, out var predicate))
            {
                return false;
            }

            meaning = EnglishSemanticFactory.Predicate(predicate!, individual);
            return true;
        }

        if (Array.FindIndex(
                tokens,
                conjunctionIndex + 1,
                end - conjunctionIndex - 1,
                token => EnglishGrammarTokens.Is(token, "and")) >= 0 ||
            !TryParseNamedIndividualPredicate(tokens, start, conjunctionIndex, out var firstPredicate) ||
            !TryParseNamedIndividualPredicate(tokens, conjunctionIndex + 1, end, out var secondPredicate))
        {
            return false;
        }

        meaning = EnglishSemanticFactory.Combine(
        [
            EnglishSemanticFactory.Predicate(firstPredicate!, individual),
            EnglishSemanticFactory.Predicate(secondPredicate!, individual)
        ]);
        return true;
    }

    internal static bool TryParseNamedIndividualPredicate(
        string[] tokens,
        int start,
        int end,
        out string? predicate)
    {
        predicate = null;

        if (TryParseNamedIndividualProperty(tokens, start, end, out predicate))
        {
            return true;
        }

        if (end - start != 2 ||
            !EnglishGrammarTokens.IsArticle(tokens[start]) ||
            !EnglishGrammarTokens.IsLowerWord(tokens[start + 1]) ||
            EnglishGrammarTokens.IsReservedIndividualTerm(tokens[start + 1]) ||
            EnglishMorphology.IsPlural(tokens[start + 1]))
        {
            return false;
        }

        predicate = tokens[start + 1].ToLowerInvariant();
        return true;
    }

    internal static bool TryParseNamedIndividualProperty(
        string[] tokens,
        int start,
        int end,
        out string? property)
    {
        property = null;

        if (end - start != 1 ||
            !EnglishGrammarTokens.IsLowerWord(tokens[start]) ||
            !EnglishLexicon.NamedIndividualPropertyAdjectives.Contains(tokens[start]))
        {
            return false;
        }

        property = tokens[start].ToLowerInvariant();
        return true;
    }

    internal static bool TryParseSingleProperty(
        string[] tokens,
        int start,
        int end,
        out string? property)
    {
        property = null;

        if (end - start == 1 &&
            EnglishGrammarTokens.IsLowerWord(tokens[start]) &&
            !EnglishGrammarTokens.IsReservedIndividualTerm(tokens[start]))
        {
            property = tokens[start].ToLowerInvariant();
            return true;
        }

        if (end - start == 2 &&
            EnglishGrammarTokens.IsArticle(tokens[start]) &&
            EnglishGrammarTokens.IsLowerWord(tokens[start + 1]) &&
            !EnglishGrammarTokens.IsReservedIndividualTerm(tokens[start + 1]) &&
            !EnglishMorphology.IsPlural(tokens[start + 1]))
        {
            property = tokens[start + 1].ToLowerInvariant();
            return true;
        }

        return false;
    }
}
