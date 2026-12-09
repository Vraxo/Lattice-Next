using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Reasoning;

internal static class UniversalRuleConclusionBuilder
{
    internal static bool TryCreateExistentialConclusion(
        ExistentialQuantification existential,
        VariableTerm subject,
        out ExistentialRuleConclusion? conclusion)
    {
        conclusion = null;

        var conjuncts = existential.Body switch
        {
            PredicateApplication predicate => ImmutableArray.Create<SemanticFormula>(predicate),
            Conjunction conjunction when !conjunction.Conjuncts.IsDefaultOrEmpty =>
                conjunction.Conjuncts,
            _ => ImmutableArray<SemanticFormula>.Empty
        };

        if (conjuncts.IsDefaultOrEmpty)
        {
            return false;
        }

        PredicateApplication? relation = null;
        var conditions = ImmutableArray.CreateBuilder<PredicateApplication>();

        foreach (var conjunct in conjuncts)
        {
            if (conjunct is not PredicateApplication predicate ||
                string.IsNullOrWhiteSpace(predicate.Predicate.Value) ||
                predicate.Arguments.IsDefault)
            {
                return false;
            }

            if (predicate.Arguments.Length == 2 &&
                predicate.Arguments[0] is VariableTerm relationSubject &&
                relationSubject.Identifier == subject.Identifier &&
                predicate.Arguments[1] is VariableTerm relationWitness &&
                relationWitness.Identifier == existential.Variable.Identifier)
            {
                if (relation is not null)
                {
                    return false;
                }

                relation = predicate;
                continue;
            }

            if (predicate.Arguments.Length == 1 &&
                predicate.Arguments[0] is VariableTerm conditionWitness &&
                conditionWitness.Identifier == existential.Variable.Identifier)
            {
                conditions.Add(predicate);
                continue;
            }

            return false;
        }

        if (relation is null || conditions.Count == 0 ||
            string.IsNullOrWhiteSpace(subject.Identifier.Value) ||
            string.IsNullOrWhiteSpace(existential.Variable.Identifier.Value))
        {
            return false;
        }

        conclusion = new ExistentialRuleConclusion(
            existential.Variable,
            conditions.ToImmutable(),
            relation);

        return true;
    }

    internal static bool TryNormalizeUniversalConclusion(
        PredicateApplication conclusion,
        VariableTerm variable,
        out PredicateApplication normalizedConclusion,
        out List<PredicateApplication> descriptionFacts)
    {
        normalizedConclusion = conclusion;
        descriptionFacts = [];

        if (KnowledgeFactFactory.IsBoundUnaryPredicate(conclusion, variable))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(conclusion.Predicate.Value) ||
            string.IsNullOrWhiteSpace(variable.Identifier.Value) ||
            conclusion.Arguments.IsDefault ||
            conclusion.Arguments.Length != 2 ||
            conclusion.Arguments[0] is not VariableTerm subject ||
            subject.Identifier != variable.Identifier)
        {
            return false;
        }

        SemanticTerm objectTerm;

        switch (conclusion.Arguments[1])
        {
            case IndividualTerm individual when
                !string.IsNullOrWhiteSpace(individual.Identifier.Value):
                objectTerm = individual;
                break;

            case DescriptiveIndividualTerm description
                when KnowledgeFactFactory.IsValidDescription(description):
                objectTerm = new IndividualTerm(description.Identifier);
                descriptionFacts.Add(KnowledgeFactFactory.CreateUnaryFact(
                    description.Head,
                    description.Identifier));

                foreach (var modifier in description.Modifiers)
                {
                    descriptionFacts.Add(KnowledgeFactFactory.CreateUnaryFact(
                        modifier,
                        description.Identifier));
                }

                break;

            default:
                return false;
        }

        normalizedConclusion = conclusion with
        {
            Arguments = ImmutableArray.Create<SemanticTerm>(variable, objectTerm)
        };

        return true;
    }
}
