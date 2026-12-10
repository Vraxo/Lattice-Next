using System.Collections.Immutable;
using Lattice.Core.Language;
using Lattice.Core.Semantics;

namespace Lattice.Core.Reasoning;

public sealed class KnowledgeBase
{
    private readonly List<KnowledgeFact> facts = [];
    private readonly List<UniversalRule> rules = [];
    private readonly List<KnowledgeAttribute> attributes = [];
    private readonly IReadOnlyList<KnowledgeFact> readOnlyFacts;
    private readonly IReadOnlyList<UniversalRule> readOnlyRules;
    private readonly IReadOnlyList<KnowledgeAttribute> readOnlyAttributes;
    private long nextExistentialWitnessId;

    public KnowledgeBase()
    {
        readOnlyFacts = facts.AsReadOnly();
        readOnlyRules = rules.AsReadOnly();
        readOnlyAttributes = attributes.AsReadOnly();
    }

    public IReadOnlyList<KnowledgeFact> Facts => readOnlyFacts;

    public IReadOnlyList<UniversalRule> Rules => readOnlyRules;

    public IReadOnlyList<KnowledgeAttribute> Attributes => readOnlyAttributes;

    public bool TryAddAttribute(KnowledgeAttribute attribute, out string? error)
    {
        ArgumentNullException.ThrowIfNull(attribute);

        error = null;

        if (string.IsNullOrWhiteSpace(attribute.Subject.Value) ||
            string.IsNullOrWhiteSpace(attribute.Name.Value) ||
            !KnowledgeStructureRules.IsValidAttributeValue(attribute.Value) ||
            string.IsNullOrWhiteSpace(attribute.SourceText))
        {
            error = "A knowledge attribute requires a subject, name, valid typed value, and source text.";
            return false;
        }

        var existingIndex = attributes.FindIndex(existing =>
            existing.Subject == attribute.Subject &&
            existing.Name == attribute.Name &&
            KnowledgeStructureRules.AreSameAttributeValue(existing.Value, attribute.Value));

        if (existingIndex < 0)
        {
            attributes.Add(attribute);
            return true;
        }

        var existingAttribute = attributes[existingIndex];
        var sources = existingAttribute.Sources
            .AddRange(attribute.Sources)
            .Distinct()
            .ToImmutableArray();

        attributes[existingIndex] = existingAttribute with
        {
            AdditionalSources = sources.Skip(1).ToImmutableArray(),
            IncludeInSummary = existingAttribute.IncludeInSummary || attribute.IncludeInSummary,
            IsObjectiveCandidate = existingAttribute.IsObjectiveCandidate || attribute.IsObjectiveCandidate
        };
        return true;
    }

    public bool TryAdd(
        SemanticUtterance utterance,
        out KnowledgeEntryKind kind,
        out string? error,
        KnowledgeSourceKind sourceKind = KnowledgeSourceKind.UserAssertion,
        string? sourceId = null)
    {
        ArgumentNullException.ThrowIfNull(utterance);

        kind = default;
        error = null;

        if (utterance.Kind != UtteranceKind.Assertion)
        {
            error = "Questions cannot be added to the knowledge base.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(utterance.SourceText))
        {
            error = "The source sentence is missing.";
            return false;
        }

        if (utterance.Meaning is ExistentialQuantification existential &&
            KnowledgeFactFactory.TryGetBoundUnaryPredicates(
                existential.Body,
                existential.Variable,
                out var existentialConditions))
        {
            var witness = new AnonymousIndividualTerm(
                new SemanticIdentifier($"witness-{++nextExistentialWitnessId}"));

            foreach (var fact in KnowledgeFactFactory.CreateExistentialFacts(
                existentialConditions,
                witness,
                utterance.SourceText,
                sourceKind,
                sourceId))
            {
                AddFact(fact);
            }

            kind = KnowledgeEntryKind.Fact;
            return true;
        }

        if (KnowledgeFactFactory.TryCreateGroundFacts(
            utterance.Meaning,
            utterance.SourceText,
            utterance.ResolvedReferent,
            sourceKind,
            sourceId,
            out var groundFacts))
        {
            foreach (var fact in groundFacts)
            {
                AddFact(fact);
            }

            kind = KnowledgeEntryKind.Fact;
            return true;
        }

        if (UniversalRuleFactory.TryCreate(
            utterance.Meaning,
            utterance.SourceText,
            sourceKind,
            sourceId,
            out var candidateRule,
            out var conclusionDescriptionFacts))
        {
            var existingRuleIndex = rules.FindIndex(rule =>
                rule.ConclusionPolarity == candidateRule.ConclusionPolarity &&
                KnowledgeStructureRules.AreSamePremises(rule.Premises, candidateRule.Premises) &&
                KnowledgeStructureRules.AreSamePremises(rule.NegativePremises, candidateRule.NegativePremises) &&
                KnowledgeStructureRules.AreSameRelationalPremises(rule.RelationalPremises, candidateRule.RelationalPremises) &&
                KnowledgeStructureRules.AreSameRelationalPremises(rule.NegativeRelationalPremises, candidateRule.NegativeRelationalPremises) &&
                KnowledgeStructureRules.AreSameExistentialPremises(rule.ExistentialPremises, candidateRule.ExistentialPremises) &&
                KnowledgeStructureRules.AreSameExistentialConclusion(rule.ExistentialConclusion, candidateRule.ExistentialConclusion) &&
                KnowledgeStructureRules.IsSamePredicate(rule.Conclusion, candidateRule.Conclusion));

            if (existingRuleIndex < 0)
            {
                rules.Add(candidateRule);
            }
            else
            {
                var existingRule = rules[existingRuleIndex];
                var sources = existingRule.Sources
                    .Add(new KnowledgeSource(sourceKind, utterance.SourceText, SourceId: sourceId))
                    .Distinct()
                    .ToImmutableArray();
                rules[existingRuleIndex] = existingRule with
                {
                    AdditionalSources = sources.Skip(1).ToImmutableArray()
                };
            }

            foreach (var fact in conclusionDescriptionFacts)
            {
                AddFact(fact);
            }

            kind = KnowledgeEntryKind.Rule;
            return true;
        }

        error =
            "Only ground facts, existential assertions with unary conditions, and supported universal rules with unary premises, optionally multiple fixed-object or existential relational premises, and either a unary conclusion, a fixed-object relation, or one existential relational conclusion are supported by the current reasoning engine.";
        return false;
    }

    private void AddFact(KnowledgeFact fact)
    {
        var existingFactIndex = facts.FindIndex(existing =>
            existing.Polarity == fact.Polarity &&
            KnowledgeStructureRules.IsSamePredicate(existing.Predicate, fact.Predicate));

        if (existingFactIndex < 0)
        {
            facts.Add(fact);
            return;
        }

        var existingFact = facts[existingFactIndex];
        var sources = existingFact.Sources
            .AddRange(fact.Sources)
            .Distinct()
            .ToImmutableArray();

        facts[existingFactIndex] = existingFact with
        {
            AdditionalSources = sources.Skip(1).ToImmutableArray()
        };
    }
}
