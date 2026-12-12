using System.Collections.Immutable;
using System.Globalization;
using Lattice.Client;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

using static Lattice.Runtime.SemanticResponseFormatting;
using static Lattice.Runtime.SemanticWorldModelResponseReasoningHelpers;
namespace Lattice.Runtime;

/// <summary>
/// Answers what a concept is, describing individuals and type membership in words.
/// </summary>
internal static class SemanticConceptDefinitionExplainer
{
    internal static bool TryDefinition(
        string concept,
        SemanticWorldModel model,
        SemanticWorldModelReasoner reasoner,
        out string message,
        out ImmutableArray<LatticeEvidence> evidence)
    {
        message = string.Empty;
        evidence = ImmutableArray<LatticeEvidence>.Empty;

        var individual = model.FindConcept(concept, SemanticConceptKind.Individual);
        if (individual is not null)
        {
            return TryDescribeIndividual(individual, model, reasoner, out message, out evidence);
        }

        var type = model.FindConcept(concept, SemanticConceptKind.Type);
        var definition = type is null ? null : model.FindDefinition(type.Id);
        if (type is null || definition is null)
        {
            return false;
        }

        var parent = reasoner.GetDirectSupertypes(type.Id)
            .Select(parentId => model.FindConcept(parentId, SemanticConceptKind.Type))
            .FirstOrDefault(candidate => candidate is not null);

        if (definition.DefinitionKind == SemanticDefinitionKind.Primitive)
        {
            var necessaryPhrases = definition.NecessaryConditions
                .Select(condition => FormatCondition(condition, model))
                .Where(phrase => phrase is not null)
                .Select(phrase => phrase!)
                .ToArray();
            var necessaryClause = necessaryPhrases.Length == 0
                ? string.Empty
                : $" Its instances must {JoinConditions(necessaryPhrases)}.";
            message = parent is null
                ? $"{Capitalize(type.Label)} is a primitive root type in the current model; it has no further structural definition.{necessaryClause}"
                : $"{Capitalize(type.Label)} is currently modeled as a primitive subtype of {IndefinitePhrase(parent.Label)}; the model does not claim a sufficient structural definition for it.{necessaryClause}";
            evidence = ImmutableArray.Create(ToEvidence([definition.Source], LatticeEvidenceKind.Asserted));
            return true;
        }

        if (SemanticClassExpressionPhraseBuilder.TryBuild(
            definition.SufficientExpression,
            model,
            out var relativeClause))
        {
            var subject = new EnglishNounPhrase(type.Label, GetDeterminer(type.Label));

            if (parent is null)
            {
                var instances = new EnglishNounPhrase(
                    "instances",
                    EnglishDeterminer.None,
                    EnglishGrammaticalNumber.Plural,
                    RelativeClause: relativeClause);
                message = EnglishSentenceRealizer.Realize(
                    new EnglishVerbClause(subject, "is defined by", instances));
            }
            else
            {
                var complement = new EnglishNounPhrase(
                    parent.Label,
                    GetDeterminer(parent.Label),
                    RelativeClause: relativeClause);
                message = EnglishSentenceRealizer.Realize(
                    new EnglishCopularClause(subject, complement));
            }
        }
        else
        {
            var expressionPhrase = FormatExpression(definition.SufficientExpression, model);
            if (expressionPhrase is null)
            {
                return false;
            }

            message = parent is null
                ? $"{Capitalize(IndefinitePhrase(type.Label))} is defined by instances that {expressionPhrase}."
                : $"{Capitalize(IndefinitePhrase(type.Label))} is {IndefinitePhrase(parent.Label)} that {expressionPhrase}.";
        }

        evidence = ImmutableArray.Create(ToEvidence([definition.Source], LatticeEvidenceKind.Asserted));
        return true;
    }

    private static EnglishDeterminer GetDeterminer(string phrase) =>
        Indefinite(phrase) is "a" or "an"
            ? EnglishDeterminer.Indefinite
            : EnglishDeterminer.None;

    private static bool TryDescribeIndividual(
        SemanticConcept individual,
        SemanticWorldModel model,
        SemanticWorldModelReasoner reasoner,
        out string message,
        out ImmutableArray<LatticeEvidence> evidence)
    {
        message = string.Empty;
        evidence = ImmutableArray<LatticeEvidence>.Empty;

        var types = reasoner.GetTypes(individual.Id);
        var specificTypes = types
            .Where(candidate => !types.Any(other =>
                other != candidate && IsSubtype(other, candidate, model)))
            .Select(type => model.FindConcept(type, SemanticConceptKind.Type))
            .Where(type => type is not null && type.Id is not (
                "entity" or "software" or "capability" or "research-publication"))
            .ToArray();

        var relations = reasoner.GetRelations(individual.Id)
            .Where(assertion => assertion.Relation is not ("instance-of" or "is-a"))
            .Select(assertion => (
                Assertion: assertion,
                Relation: model.FindRelation(assertion.Relation),
                Target: model.FindConcept(assertion.Object)))
            .Where(item => item.Relation is not null && item.Target is not null)
            .OrderBy(item => item.Relation!.Order)
            .ThenBy(item => item.Relation!.Id, StringComparer.Ordinal)
            .ThenBy(item => item.Target!.Id, StringComparer.Ordinal)
            .ToArray();

        var documentation = model.GetDataAssertions(individual.Id, "documentation-url");
        if (specificTypes.Length == 0 && relations.Length == 0 && documentation.Length == 0)
        {
            return false;
        }

        var clauses = new List<string>();
        var sources = new List<SemanticWorldModelSource>();

        if (specificTypes.Length > 0)
        {
            var typePhrases = specificTypes
                .Select(type => DescribeTypeMembership(type!))
                .ToArray();
            clauses.Add(EnglishSentenceRealizer.Realize(
                new EnglishCopularClause(
                    new EnglishNounPhrase(individual.Label, EnglishDeterminer.None),
                    EnglishNounPhrase.Coordinate(typePhrases))));
            sources.AddRange(specificTypes.SelectMany(type =>
                reasoner.GetMembershipEvidence(individual.Id, type!.Id)));
        }

        foreach (var item in relations)
        {
            var relation = item.Relation!;
            var target = item.Target!;
            var objectDeterminer = relation.Id is "supports-capability" or "used-for-domain"
                ? EnglishDeterminer.None
                : relation.ObjectRole is null
                    ? EnglishDeterminer.Definite
                    : Indefinite(target.Label) is "a" or "an"
                        ? EnglishDeterminer.Indefinite
                        : EnglishDeterminer.None;

            clauses.Add(EnglishSentenceRealizer.Realize(
                new EnglishVerbClause(
                    new EnglishNounPhrase("It", EnglishDeterminer.None),
                    relation.Verb,
                    new EnglishNounPhrase(target.Label, objectDeterminer),
                    relation.ObjectRole)));
            sources.Add(item.Assertion.Source);

            if (target.Kind == SemanticConceptKind.Individual && relation.RangeType is not null)
            {
                sources.AddRange(reasoner.GetMembershipEvidence(target.Id, relation.RangeType));
            }
        }

        if (documentation.Length > 0)
        {
            clauses.Add($"Its documentation is available at {documentation[0].Value}.");
            sources.AddRange(documentation.Select(assertion => assertion.Source));
        }

        message = string.Join(" ", clauses);
        evidence = ImmutableArray.Create(ToEvidence(
            sources.Distinct().ToImmutableArray(),
            LatticeEvidenceKind.Derived));
        return true;
    }

    private static EnglishNounPhrase DescribeTypeMembership(SemanticConcept type) =>
        new(
            type.Label,
            type.Id == "open-source-software"
                ? EnglishDeterminer.None
                : EnglishDeterminer.Indefinite);
}
