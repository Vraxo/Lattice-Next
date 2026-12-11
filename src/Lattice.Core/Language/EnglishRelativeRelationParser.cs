using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

/// <summary>
/// Parses the relational relative clauses of a noun description, such as "that owns a garage". A clause
/// whose object is introduced by an article is turned into an existential witness and its conditions.
/// </summary>
internal static class EnglishRelativeRelationParser
{
    internal static bool TryParseRelationalRelativePredicate(
        string[] tokens,
        ref int index,
        int end,
        bool pluralSubject,
        VariableTerm relationSubject,
        List<(string Predicate, SemanticTerm Object, bool IsNegative)> relations,
        List<SemanticFormula> existentialConditions,
        bool allowExistentialRelationalObjects,
        bool allowNegativeRelationalRelativePredicates)
    {
        if (index + 1 >= end)
        {
            return false;
        }

        var auxiliary = tokens[index + 1];
        var isNegative = EnglishGrammarTokens.Is(auxiliary, pluralSubject ? "do" : "does");
        if (isNegative && !allowNegativeRelationalRelativePredicates)
        {
            return false;
        }

        int verbIndex;
        int objectStart;

        if (EnglishGrammarTokens.Is(auxiliary, "do") ||
            EnglishGrammarTokens.Is(auxiliary, "does"))
        {
            if (!isNegative ||
                index + 3 >= end ||
                !EnglishGrammarTokens.Is(tokens[index + 2], "not") ||
                !EnglishGrammarTokens.IsLowerWord(tokens[index + 3]) ||
                !EnglishRelationLexicon.IsBaseRelationVerb(tokens[index + 3]))
            {
                return false;
            }

            verbIndex = index + 3;
            objectStart = index + 4;
        }
        else
        {
            var verb = auxiliary;

            if (pluralSubject)
            {
                if (!EnglishRelationLexicon.IsBaseRelationVerb(verb))
                {
                    return false;
                }
            }
            else if (!EnglishMorphology.IsThirdPersonVerb(verb))
            {
                return false;
            }

            verbIndex = index + 1;
            objectStart = index + 2;
        }

        var predicate = isNegative || pluralSubject
            ? EnglishMorphology.InflectThirdPersonSingular(tokens[verbIndex])
            : tokens[verbIndex].ToLowerInvariant();

        var objectEnd = FindNextRelationalConjunction(tokens, objectStart, end, pluralSubject);
        if (objectStart < objectEnd && EnglishGrammarTokens.IsArticle(tokens[objectStart]))
        {
            if (!allowExistentialRelationalObjects || isNegative)
            {
                return false;
            }

            var witness = CreateExistentialWitness(
                relationSubject,
                existentialConditions.Count);
            if (!EnglishDescriptionParser.TryParseDescription(
                tokens,
                objectStart + 1,
                objectEnd,
                expectPluralHead: false,
                out var objectDescription,
                allowNegatedRelativePredicates: true,
                allowRelationalRelativePredicates: true,
                relationSubject: witness,
                allowExistentialRelationalObjects: true,
                allowNegativeRelationalRelativePredicates: false))
            {
                return false;
            }

            var objectConditions = EnglishSemanticFactory.GetConjuncts(
                objectDescription!.ToExistentialConditions(witness));
            var relation = new PredicateApplication(
                new SemanticIdentifier(predicate),
                ImmutableArray.Create<SemanticTerm>(
                    relationSubject,
                    witness));
            existentialConditions.Add(new ExistentialQuantification(
                witness,
                EnglishSemanticFactory.Combine(objectConditions.Add(relation))));
        }
        else
        {
            if (!EnglishTermFactory.TryCreateObjectTerm(tokens, objectStart, objectEnd, out var relationObject) ||
                relationObject is not IndividualTerm individual ||
                string.IsNullOrWhiteSpace(individual.Identifier.Value))
            {
                return false;
            }

            relations.Add((predicate, individual, isNegative));
        }

        index = objectEnd < end ? objectEnd : end;
        return true;
    }

    private static VariableTerm CreateExistentialWitness(
        VariableTerm subject,
        int index)
    {
        var variableNames = new[] { "x", "y", "z", "w", "v", "u", "t", "s", "r", "q", "p" };
        var subjectName = subject.Identifier.Value;
        var subjectIndex = Array.IndexOf(variableNames, subjectName);
        string name;

        if (subjectIndex >= 0)
        {
            var witnessIndex = subjectIndex + index + 1;
            name = witnessIndex < variableNames.Length
                ? variableNames[witnessIndex]
                : $"witness{witnessIndex + 1}";
        }
        else if (subjectName.StartsWith("witness", StringComparison.Ordinal) &&
            int.TryParse(subjectName["witness".Length..], out var parentWitnessIndex))
        {
            name = $"witness{parentWitnessIndex + index + 1}";
        }
        else
        {
            name = $"witness{variableNames.Length + index + 1}";
        }

        return new VariableTerm(EnglishGrammarTokens.CreateIdentifier(name));
    }

    private static int FindNextRelationalConjunction(
        string[] tokens,
        int objectStart,
        int end,
        bool pluralSubject)
    {
        for (var index = objectStart + 1; index + 1 < end; index++)
        {
            if (!EnglishGrammarTokens.Is(tokens[index], "and"))
            {
                continue;
            }

            var next = tokens[index + 1];
            if (EnglishRelationLexicon.IsBaseRelationVerb(next) ||
                EnglishMorphology.IsThirdPersonVerb(next))
            {
                return index;
            }

            if (index + 3 < end &&
                EnglishGrammarTokens.Is(next, pluralSubject ? "do" : "does") &&
                EnglishGrammarTokens.Is(tokens[index + 2], "not") &&
                EnglishRelationLexicon.IsBaseRelationVerb(tokens[index + 3]))
            {
                return index;
            }
        }

        return end;
    }
}
