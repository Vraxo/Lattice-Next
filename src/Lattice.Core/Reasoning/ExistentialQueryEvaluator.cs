using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Reasoning;

/// <summary>
/// Answers existential questions: it grounds the queried conjunction over known unary facts and, for
/// each anchor fact, joins the remaining conditions through RulePremiseMatcher so the answer carries
/// the premises it rests on. One reason to change: how existence is proven.
/// </summary>
internal static class ExistentialQueryEvaluator
{
    internal static ReasoningResult Ask(
        KnowledgeBase knowledgeBase,
        ExistentialQuantification query)
    {
        ArgumentNullException.ThrowIfNull(knowledgeBase);
        ArgumentNullException.ThrowIfNull(query);

        if (!TryGetBoundUnaryPredicates(query.Body, query.Variable, out var conditions))
        {
            return new ReasoningResult(null);
        }

        var knownFacts = FactDeriver.DeriveUnaryFacts(knowledgeBase);
        var proofs = new List<ProofNode>();

        foreach (var candidate in knownFacts)
        {
            if (!ProofOperations.TryGetFactKey(candidate.Predicate, out var candidateKey) ||
                !string.Equals(
                    candidateKey.Predicate,
                    conditions[0].Predicate.Value,
                    StringComparison.Ordinal))
            {
                continue;
            }

            var combinations = RulePremiseMatcher.GetAdditionalPremiseCombinations(
                conditions.Skip(1),
                candidateKey.Individual,
                knownFacts);

            foreach (var combination in combinations)
            {
                var additionalPremises = candidate.AdditionalPremises.IsDefault
                    ? ImmutableArray<ProofNode>.Empty
                    : candidate.AdditionalPremises;

                ProofOperations.AddUniqueProof(
                    proofs,
                    candidate with
                    {
                        AdditionalPremises = additionalPremises.AddRange(combination)
                    });
            }
        }

        return ProofOperations.CreateResult(proofs);
    }

    private static bool TryGetBoundUnaryPredicates(
        SemanticFormula formula,
        VariableTerm variable,
        out ImmutableArray<PredicateApplication> predicates)
    {
        predicates = formula switch
        {
            PredicateApplication predicate => ImmutableArray.Create(predicate),
            Conjunction conjunction when !conjunction.Conjuncts.IsDefaultOrEmpty =>
                conjunction.Conjuncts
                    .OfType<PredicateApplication>()
                    .ToImmutableArray(),
            _ => ImmutableArray<PredicateApplication>.Empty
        };

        if (predicates.IsDefaultOrEmpty ||
            (formula is Conjunction compound &&
             predicates.Length != compound.Conjuncts.Length))
        {
            return false;
        }

        return !string.IsNullOrWhiteSpace(variable.Identifier.Value) &&
            predicates.All(predicate =>
                !string.IsNullOrWhiteSpace(predicate.Predicate.Value) &&
                !predicate.Arguments.IsDefault &&
                predicate.Arguments.Length == 1 &&
                predicate.Arguments[0] is VariableTerm argument &&
                argument.Identifier == variable.Identifier);
    }
}
