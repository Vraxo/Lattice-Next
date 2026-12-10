using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class EnumerationRemainderQuestionParser
{
    internal static bool TryParse(string source, string text, out SemanticUtterance? utterance)
    {
        utterance = null;

        var enumerationRemainder = SemanticWorldModelQuestionPatterns.EnumerationRemainderPattern.Match(text);
        if (enumerationRemainder.Success &&
            SemanticWorldModelQuestionNormalization.TryParseCardinal(enumerationRemainder.Groups["count"].Value, out var expectedCount) &&
            SemanticWorldModelQuestionNormalization.TryParseOrdinal(enumerationRemainder.Groups["ordinal"].Value, out var missingPosition))
        {
            var namedMembers = enumerationRemainder.Groups["known"].Value
                .Split(", ", StringSplitOptions.RemoveEmptyEntries)
                .Select(SemanticWorldModelQuestionNormalization.Normalize)
                .ToImmutableArray();
            var member = SemanticWorldModelQuestionNormalization.Normalize(enumerationRemainder.Groups["member"].Value);
            var group = SemanticWorldModelQuestionNormalization.Normalize(enumerationRemainder.Groups["group"].Value);
            var questionGroup = SemanticWorldModelQuestionNormalization.Normalize(enumerationRemainder.Groups["questionGroup"].Value);

            if (expectedCount > 0 &&
                missingPosition == expectedCount &&
                SemanticWorldModelQuestionNormalization.SingularizeEnumerationGroup(group) == SemanticWorldModelQuestionNormalization.SingularizeEnumerationGroup(questionGroup) &&
                namedMembers.Length == expectedCount - 1 &&
                namedMembers.Distinct(StringComparer.Ordinal).Count() == namedMembers.Length &&
                !namedMembers.Contains(member, StringComparer.Ordinal))
            {
                utterance = new SemanticUtterance(
                    UtteranceKind.Question,
                    new EnumerationRemainderQuestionFormula(
                        member,
                        group,
                        expectedCount,
                        missingPosition,
                        namedMembers),
                    source);
                return true;
            }
        }

        return false;
    }
}
