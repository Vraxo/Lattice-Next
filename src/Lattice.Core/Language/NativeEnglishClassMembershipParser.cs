using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class NativeEnglishClassMembershipParser
{
    internal static bool TryParseClassMembershipAssertion(
        string[] tokens,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        if (tokens.Length != 7 ||
            !EnglishGrammarTokens.IsCapitalized(tokens[0]) ||
            !EnglishGrammarTokens.Is(tokens[1], "belongs") ||
            !EnglishGrammarTokens.Is(tokens[2], "to") ||
            !EnglishGrammarTokens.Is(tokens[3], "the") ||
            !EnglishGrammarTokens.Is(tokens[4], "class") ||
            !EnglishGrammarTokens.Is(tokens[5], "of") ||
            !EnglishMorphology.IsPluralHead(tokens[6]))
        {
            return false;
        }

        utterance = new SemanticUtterance(
            UtteranceKind.Assertion,
            EnglishSemanticFactory.Predicate(EnglishMorphology.Singularize(tokens[6]), new IndividualTerm(EnglishGrammarTokens.CreateIdentifier(tokens[0]))),
            sourceText);
        return true;
    }

    internal static bool TryParseClassMembershipQuestion(
        string[] tokens,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        if (tokens.Length != 6 ||
            !EnglishGrammarTokens.Is(tokens[0], "Does") ||
            !EnglishGrammarTokens.IsCapitalized(tokens[1]) ||
            !EnglishGrammarTokens.Is(tokens[2], "count") ||
            !EnglishGrammarTokens.Is(tokens[3], "as") ||
            !EnglishGrammarTokens.IsArticle(tokens[4]) ||
            !EnglishGrammarTokens.IsLowerWord(tokens[5]))
        {
            return false;
        }

        utterance = new SemanticUtterance(
            UtteranceKind.Question,
            EnglishSemanticFactory.Predicate(tokens[5], new IndividualTerm(EnglishGrammarTokens.CreateIdentifier(tokens[1]))),
            sourceText);
        return true;
    }
}