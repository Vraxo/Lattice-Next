using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class EnglishDescriptionParser
{
    internal static bool TryParseDescription(
        string[] tokens,
        int start,
        int end,
        bool expectPluralHead,
        out EnglishDescription? description,
        bool allowNegatedRelativePredicates = false,
        bool allowRelationalRelativePredicates = false,
        VariableTerm? relationSubject = null,
        bool allowExistentialRelationalObjects = true,
        bool allowNegativeRelationalRelativePredicates = true)
    {
        description = null;

        if (start >= end)
        {
            return false;
        }

        var lexicalWords = new List<string>();
        var relativeModifiers = new List<string>();
        var negativeRelativePredicates = new List<string>();
        var relativeRelations = new List<(string Predicate, SemanticTerm Object, bool IsNegative)>();
        var existentialRelativeConditions = new List<SemanticFormula>();
        var index = start;

        while (index < end && !EnglishGrammarTokens.Is(tokens[index], "that"))
        {
            if (!EnglishGrammarTokens.IsLowerWord(tokens[index]) ||
                EnglishGrammarTokens.IsReservedIndividualTerm(tokens[index]))
            {
                return false;
            }

            lexicalWords.Add(tokens[index].ToLowerInvariant());
            index++;

            if (index < end && EnglishGrammarTokens.Is(tokens[index], "and"))
            {
                index++;

                if (index >= end ||
                    EnglishGrammarTokens.Is(tokens[index], "that") ||
                    EnglishGrammarTokens.Is(tokens[index], "and") ||
                    EnglishMorphology.IsPluralHead(tokens[index]))
                {
                    return false;
                }
            }
        }

        if (lexicalWords.Count == 0)
        {
            return false;
        }

        while (index < end)
        {
            var relativeCopula = expectPluralHead ? "are" : "is";

            if (index + 1 >= end) return false;
            var startsRelationalClause = EnglishGrammarTokens.Is(tokens[index], "that") ||
                (EnglishGrammarTokens.Is(tokens[index], "and") && allowRelationalRelativePredicates);
            if (!startsRelationalClause) return false;
            if (!EnglishGrammarTokens.Is(tokens[index + 1], relativeCopula))
            {
                if (!allowRelationalRelativePredicates ||
                    !EnglishRelativeRelationParser.TryParseRelationalRelativePredicate(
                        tokens,
                        ref index,
                        end,
                        expectPluralHead,
                        relationSubject ?? new VariableTerm(EnglishGrammarTokens.CreateIdentifier("x")),
                        relativeRelations,
                        existentialRelativeConditions,
                        allowExistentialRelationalObjects,
                        allowNegativeRelationalRelativePredicates)) return false;
                continue;
            }
            if (!EnglishGrammarTokens.Is(tokens[index], "that")) return false;

            index += 2;

            if (index < end && EnglishGrammarTokens.Is(tokens[index], "not"))
            {
                if (!allowNegatedRelativePredicates ||
                    negativeRelativePredicates.Count > 0)
                {
                    return false;
                }

                index++;

                if (!TryParseRelativeNegatedPredicate(
                    tokens,
                    ref index,
                    end,
                    expectPluralHead,
                    out var negativePredicate))
                {
                    return false;
                }

                negativeRelativePredicates.Add(negativePredicate!);
            }
            else if (!TryParseRelativeAdjectives(tokens, ref index, end, relativeModifiers))
            {
                return false;
            }
        }

        var head = lexicalWords[^1];

        if (expectPluralHead)
        {
            if (!EnglishMorphology.IsPluralHead(head))
            {
                return false;
            }

            head = EnglishMorphology.Singularize(head);
        }
        else if (EnglishMorphology.IsPlural(head))
        {
            return false;
        }

        var modifiers = lexicalWords
            .Take(lexicalWords.Count - 1)
            .ToImmutableArray();

        description = new EnglishDescription(
            head,
            modifiers,
            relativeModifiers.ToImmutableArray(),
            negativeRelativePredicates.ToImmutableArray(),
            relativeRelations.ToImmutableArray(),
            existentialRelativeConditions.ToImmutableArray());
        return true;
    }

    private static bool TryParseRelativeNegatedPredicate(
        string[] tokens,
        ref int index,
        int end,
        bool expectPluralHead,
        out string? predicate)
    {
        predicate = null;

        if (index >= end)
        {
            return false;
        }

        if (EnglishGrammarTokens.IsArticle(tokens[index]))
        {
            if (index + 1 >= end ||
                !EnglishGrammarTokens.IsLowerWord(tokens[index + 1]) ||
                EnglishGrammarTokens.IsReservedIndividualTerm(tokens[index + 1]) ||
                EnglishMorphology.IsPlural(tokens[index + 1]))
            {
                return false;
            }

            predicate = tokens[index + 1].ToLowerInvariant();
            index += 2;
            return index == end || EnglishGrammarTokens.Is(tokens[index], "that");
        }

        var word = tokens[index];

        if (!EnglishGrammarTokens.IsLowerWord(word) ||
            EnglishGrammarTokens.IsReservedIndividualTerm(word))
        {
            return false;
        }

        if (EnglishMorphology.IsPlural(word))
        {
            if (!expectPluralHead)
            {
                return false;
            }

            predicate = EnglishMorphology.Singularize(word);
        }
        else
        {
            predicate = word.ToLowerInvariant();
        }

        index++;
        return index == end || EnglishGrammarTokens.Is(tokens[index], "that");
    }

    private static bool TryParseRelativeAdjectives(
        string[] tokens,
        ref int index,
        int end,
        List<string> modifiers)
    {
        if (index >= end ||
            !EnglishGrammarTokens.IsLowerWord(tokens[index]) ||
            EnglishGrammarTokens.IsReservedIndividualTerm(tokens[index]))
        {
            return false;
        }

        modifiers.Add(tokens[index].ToLowerInvariant());
        index++;

        while (index < end && EnglishGrammarTokens.Is(tokens[index], "and"))
        {
            index++;

            if (index >= end ||
                EnglishGrammarTokens.Is(tokens[index], "that") ||
                !EnglishGrammarTokens.IsLowerWord(tokens[index]) ||
                EnglishMorphology.IsPluralHead(tokens[index]) ||
                EnglishGrammarTokens.IsReservedIndividualTerm(tokens[index]))
            {
                return false;
            }

            modifiers.Add(tokens[index].ToLowerInvariant());
            index++;
        }

        return index == end || EnglishGrammarTokens.Is(tokens[index], "that");
    }
}
