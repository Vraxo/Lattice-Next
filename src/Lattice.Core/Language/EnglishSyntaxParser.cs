using System.Collections.Immutable;

namespace Lattice.Core.Language;

/// <summary>
/// Builds a shallow, reusable constituent structure from lexical tokens.
/// It identifies clause predicates, noun phrases, and prepositional phrases
/// without assigning domain-specific meaning to them.
/// </summary>
internal static class EnglishSyntaxParser
{
    private static readonly HashSet<string> RelativeMarkers = new(StringComparer.OrdinalIgnoreCase)
    {
        "that", "which", "who", "whom", "whose"
    };

    private static readonly HashSet<string> CoordinatingMarkers = new(StringComparer.OrdinalIgnoreCase)
    {
        "and", "but", "or"
    };

    private static readonly HashSet<string> SubordinatingMarkers = new(StringComparer.OrdinalIgnoreCase)
    {
        "because", "although", "while", "when", "if"
    };

    private static readonly HashSet<string> LeadingAuxiliaries = new(StringComparer.OrdinalIgnoreCase)
    {
        "can", "could", "would", "will", "should", "may", "might", "must",
        "please", "do", "does"
    };

    internal static bool TryParse(string source, out EnglishSentenceSyntax? syntax)
    {
        ArgumentNullException.ThrowIfNull(source);
        syntax = null;

        var tokens = EnglishLexer.Tokenize(source)
            .Where(token => !token.IsPunctuation ||
                token.Value is "+" or "-" or "*" or "/" or "%")
            .ToImmutableArray();

        if (tokens.IsDefaultOrEmpty)
        {
            return false;
        }

        var verbIndexes = EnglishVerbRecognizer.FindVerbIndexes(tokens);
        if (verbIndexes.Count == 0)
        {
            return false;
        }

        var clauses = ImmutableArray.CreateBuilder<EnglishClause>();

        for (var index = 0; index < verbIndexes.Count; index++)
        {
            var verbIndex = verbIndexes[index];
            var previousVerbIndex = index == 0 ? -1 : verbIndexes[index - 1];
            var markerIndex = index == 0
                ? -1
                : FindClauseMarker(tokens, verbIndex, previousVerbIndex);
            var kind = index == 0
                ? EnglishClauseKind.Main
                : GetClauseKind(tokens, markerIndex);

            var clauseStart = index == 0 ? 0 : markerIndex + 1;
            if (clauseStart < 0 || clauseStart > verbIndex)
            {
                continue;
            }

            var nextMarker = index + 1 < verbIndexes.Count
                ? FindClauseMarker(tokens, verbIndexes[index + 1], verbIndex)
                : tokens.Length;
            if (nextMarker < 0)
            {
                nextMarker = verbIndexes[index + 1] - 1;
            }

            var clauseEnd = Math.Max(verbIndex, nextMarker - 1);
            var subjectStart = clauseStart;
            var subjectEnd = verbIndex;

            if (index == 0)
            {
                while (subjectStart < subjectEnd &&
                    LeadingAuxiliaries.Contains(tokens[subjectStart].Value))
                {
                    subjectStart++;
                }
            }

            var subject = kind is EnglishClauseKind.Relative or EnglishClauseKind.Infinitive
                ? null
                : EnglishPhraseParser.TryCreateNounPhrase(source, tokens, subjectStart, subjectEnd);

            var objectStart = verbIndex + 1;
            var firstPreposition = EnglishPhraseParser.FindNextPreposition(tokens, objectStart, clauseEnd + 1);
            var objectEnd = firstPreposition >= 0 ? firstPreposition : clauseEnd + 1;
            var objectPhrase = EnglishPhraseParser.TryCreateNounPhrase(source, tokens, objectStart, objectEnd);
            var prepositionalPhrases = EnglishPhraseParser.ParsePrepositionalPhrases(
                source,
                tokens,
                firstPreposition,
                clauseEnd + 1);

            var subjectBinding = subject is not null
                ? EnglishSubjectBinding.Explicit
                : kind switch
                {
                    EnglishClauseKind.Relative => EnglishSubjectBinding.Antecedent,
                    EnglishClauseKind.Infinitive or EnglishClauseKind.Coordinated or EnglishClauseKind.Subordinate
                        => EnglishSubjectBinding.PreviousClause,
                    _ => EnglishSubjectBinding.Implicit
                };

            clauses.Add(new EnglishClause(
                kind,
                EnglishVerbRecognizer.GetBaseVerb(tokens[verbIndex].Value),
                subject,
                objectPhrase,
                prepositionalPhrases,
                subjectBinding,
                verbIndex));
        }

        if (clauses.Count == 0)
        {
            return false;
        }

        syntax = new EnglishSentenceSyntax(tokens, clauses.ToImmutable());
        return true;
    }

    private static int FindClauseMarker(
        ImmutableArray<EnglishToken> tokens,
        int verbIndex,
        int previousVerbIndex)
    {
        for (var index = verbIndex - 1; index > previousVerbIndex; index--)
        {
            var marker = tokens[index].Value;
            var isMarker = RelativeMarkers.Contains(marker) ||
                CoordinatingMarkers.Contains(marker) ||
                SubordinatingMarkers.Contains(marker) ||
                marker.Equals("to", StringComparison.OrdinalIgnoreCase);

            if (!isMarker)
            {
                continue;
            }

            if (index == verbIndex - 1 || IsExplicitSubjectStart(tokens[index + 1]))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool IsExplicitSubjectStart(EnglishToken token) =>
        token.Value is "I" or "you" or "he" or "she" or "it" or "we" or "they" ||
        (token.Value.Length > 0 && char.IsUpper(token.Value[0])) ||
        token.Value.Equals("the", StringComparison.OrdinalIgnoreCase) ||
        token.Value.Equals("a", StringComparison.OrdinalIgnoreCase) ||
        token.Value.Equals("an", StringComparison.OrdinalIgnoreCase);

    private static EnglishClauseKind GetClauseKind(
        ImmutableArray<EnglishToken> tokens,
        int markerIndex)
    {
        if (markerIndex < 0)
        {
            return EnglishClauseKind.Coordinated;
        }

        var marker = tokens[markerIndex].Value;
        if (RelativeMarkers.Contains(marker))
        {
            return EnglishClauseKind.Relative;
        }

        if (marker.Equals("to", StringComparison.OrdinalIgnoreCase))
        {
            return EnglishClauseKind.Infinitive;
        }

        if (CoordinatingMarkers.Contains(marker))
        {
            return EnglishClauseKind.Coordinated;
        }

        return EnglishClauseKind.Subordinate;
    }
}
