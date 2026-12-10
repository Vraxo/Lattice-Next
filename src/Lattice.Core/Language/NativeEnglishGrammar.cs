using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

/// <summary>
/// Compositional English grammar for the native language parser.
/// Sentences are mapped directly to semantic formulas; no LCE text is generated.
/// </summary>
internal static class NativeEnglishGrammar
{
    public static bool TryParse(
        string source,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        if (!EnglishGrammarTokens.TryReadSentence(source, out var tokens, out var terminal))
        {
            return false;
        }

        if (terminal == '?')
        {
            return NativeEnglishInformationQuestionParser.TryParseDefinitionQuestion(tokens, sourceText, out utterance) ||
                NativeEnglishUniversalQuestionParser.TryParseUniversalQuestion(tokens, sourceText, out utterance) ||
                NativeEnglishExistentialParser.TryParseExistenceQuestion(tokens, sourceText, out utterance) ||
                NativeEnglishClassMembershipParser.TryParseClassMembershipQuestion(tokens, sourceText, out utterance) ||
                NativeEnglishPropertyQuestionParser.TryParseNegatedNamedPredicateQuestion(tokens, sourceText, out utterance) ||
                NativeEnglishPropertyQuestionParser.TryParseDefinitePropertyQuestion(tokens, sourceText, out utterance) ||
            NativeEnglishPropertyQuestionParser.TryParseNamedPropertyQuestion(tokens, sourceText, out utterance) ||
                NativeEnglishRelationParser.TryParsePassiveRelation(tokens, sourceText, isQuestion: true, out utterance) ||
                NativeEnglishRelationParser.TryParseNegatedActiveRelationQuestion(tokens, sourceText, out utterance) ||
                NativeEnglishRelationParser.TryParseActiveRelationQuestion(tokens, sourceText, out utterance);
        }

        return NativeEnglishExistentialParser.TryParseExistentialAssertion(tokens, sourceText, out utterance) ||
            NativeEnglishQuantifiedRuleParser.TryParseQuantifiedRule(tokens, sourceText, out utterance) ||
            NativeEnglishClassMembershipParser.TryParseClassMembershipAssertion(tokens, sourceText, out utterance) ||
            NativeEnglishPropertyAssertionParser.TryParseCoordinatedNamedPredicateAssertion(tokens, sourceText, out utterance) ||
            NativeEnglishPropertyAssertionParser.TryParseNegatedNamedPredicateAssertion(tokens, sourceText, out utterance) ||
            NativeEnglishRelationParser.TryParsePassiveSomethingAssertion(tokens, sourceText, out utterance) ||
            NativeEnglishRelationParser.TryParsePassiveRelation(tokens, sourceText, isQuestion: false, out utterance) ||
            NativeEnglishPropertyAssertionParser.TryParseDefinitePropertyAssertion(tokens, sourceText, out utterance) ||
            NativeEnglishRelationParser.TryParseNegatedActiveRelationAssertion(tokens, sourceText, out utterance) ||
            NativeEnglishRelationParser.TryParseActiveRelationAssertion(tokens, sourceText, out utterance);
    }
}
