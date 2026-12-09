using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Reasoning;

internal static class UniversalRulePremiseReader
{
    internal static bool TryGetBoundRulePremises(
        SemanticFormula formula,
        VariableTerm variable,
        out ImmutableArray<PredicateApplication> positivePremises,
        out ImmutableArray<PredicateApplication> negativePremises,
        out ImmutableArray<PredicateApplication> relationalPremises,
        out ImmutableArray<PredicateApplication> negativeRelationalPremises,
        out ImmutableArray<ExistentialRulePremise> existentialPremises)
    {
        positivePremises = ImmutableArray<PredicateApplication>.Empty;
        negativePremises = ImmutableArray<PredicateApplication>.Empty;
        relationalPremises = ImmutableArray<PredicateApplication>.Empty;
        negativeRelationalPremises = ImmutableArray<PredicateApplication>.Empty;
        existentialPremises = ImmutableArray<ExistentialRulePremise>.Empty;

        var conjuncts = formula switch
        {
            PredicateApplication predicate => ImmutableArray.Create<SemanticFormula>(predicate),
            ExistentialQuantification existential => ImmutableArray.Create<SemanticFormula>(existential),
            Negation { Formula: PredicateApplication predicate } =>
                ImmutableArray.Create<SemanticFormula>(new Negation(predicate)),
            Conjunction conjunction when !conjunction.Conjuncts.IsDefaultOrEmpty =>
                conjunction.Conjuncts,
            _ => ImmutableArray<SemanticFormula>.Empty
        };

        if (conjuncts.IsDefaultOrEmpty ||
            (formula is Conjunction compound &&
             conjuncts.Length != compound.Conjuncts.Length))
        {
            return false;
        }

        var positiveBuilder = ImmutableArray.CreateBuilder<PredicateApplication>();
        var negativeBuilder = ImmutableArray.CreateBuilder<PredicateApplication>();
        var relationalBuilder = ImmutableArray.CreateBuilder<PredicateApplication>();
        var negativeRelationalBuilder = ImmutableArray.CreateBuilder<PredicateApplication>();
        var existentialBuilder = ImmutableArray.CreateBuilder<ExistentialRulePremise>();

        foreach (var conjunct in conjuncts)
        {
            if (conjunct is ExistentialQuantification existential)
            {
                if (!TryCreateExistentialPremise(existential, variable, out var existentialPremise))
                {
                    return false;
                }

                existentialBuilder.Add(existentialPremise!);
                continue;
            }

            var isNegative = conjunct is Negation;
            var predicate = conjunct switch
            {
                PredicateApplication positive => positive,
                Negation { Formula: PredicateApplication negative } => negative,
                _ => null
            };

            if (predicate is null || string.IsNullOrWhiteSpace(predicate.Predicate.Value) || predicate.Arguments.IsDefault) return false;
            if (predicate.Arguments.Length == 1 && KnowledgeFactFactory.IsBoundUnaryPredicate(predicate, variable))
            {
                if (isNegative) negativeBuilder.Add(predicate);
                else positiveBuilder.Add(predicate);
                continue;
            }
            if (predicate.Arguments.Length == 2 &&
                predicate.Arguments[0] is VariableTerm subject && subject.Identifier == variable.Identifier &&
                predicate.Arguments[1] is IndividualTerm objectTerm && !string.IsNullOrWhiteSpace(objectTerm.Identifier.Value))
            {
                if (isNegative) negativeRelationalBuilder.Add(predicate);
                else relationalBuilder.Add(predicate);
                continue;
            }
            return false;
        }

        positivePremises = positiveBuilder.ToImmutable();
        negativePremises = negativeBuilder.ToImmutable();
        relationalPremises = relationalBuilder.ToImmutable();
        negativeRelationalPremises = negativeRelationalBuilder.ToImmutable();
        existentialPremises = existentialBuilder.ToImmutable();
        return !positivePremises.IsEmpty || !negativePremises.IsEmpty;
    }
    private static bool TryCreateExistentialPremise(
        ExistentialQuantification existential,
        VariableTerm subject,
        out ExistentialRulePremise? premise)
    {
        premise = null;
        if (string.IsNullOrWhiteSpace(existential.Variable.Identifier.Value) ||
            existential.Variable.Identifier == subject.Identifier)
        {
            return false;
        }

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

        var conditions = ImmutableArray.CreateBuilder<PredicateApplication>();
        var negativeConditions = ImmutableArray.CreateBuilder<PredicateApplication>();
        var relations = ImmutableArray.CreateBuilder<PredicateApplication>();
        var fixedObjectRelations = ImmutableArray.CreateBuilder<PredicateApplication>();
        var nestedPremises = ImmutableArray.CreateBuilder<ExistentialRulePremise>();
        foreach (var conjunct in conjuncts)
        {
            if (conjunct is ExistentialQuantification nestedExistential)
            {
                if (!TryCreateExistentialPremise(
                    nestedExistential,
                    existential.Variable,
                    out var nestedPremise))
                {
                    return false;
                }

                nestedPremises.Add(nestedPremise!);
                continue;
            }

            var isNegative = conjunct is Negation;
            var predicate = conjunct switch
            {
                PredicateApplication positive => positive,
                Negation { Formula: PredicateApplication negative } => negative,
                _ => null
            };
            if (predicate is null ||
                string.IsNullOrWhiteSpace(predicate.Predicate.Value) ||
                predicate.Arguments.IsDefault)
            {
                return false;
            }

            if (predicate.Arguments.Length == 1 &&
                KnowledgeFactFactory.IsBoundUnaryPredicate(predicate, existential.Variable))
            {
                if (isNegative)
                {
                    negativeConditions.Add(predicate);
                }
                else
                {
                    conditions.Add(predicate);
                }

                continue;
            }

            if (isNegative)
            {
                return false;
            }

            if (predicate.Arguments.Length == 2 &&
                predicate.Arguments[0] is VariableTerm relationSubject &&
                relationSubject.Identifier == subject.Identifier &&
                predicate.Arguments[1] is VariableTerm relationWitness &&
                relationWitness.Identifier == existential.Variable.Identifier)
            {
                relations.Add(predicate);
                continue;
            }

            if (predicate.Arguments.Length == 2 &&
                predicate.Arguments[0] is VariableTerm witnessSubject &&
                witnessSubject.Identifier == existential.Variable.Identifier &&
                predicate.Arguments[1] is IndividualTerm objectTerm &&
                !string.IsNullOrWhiteSpace(objectTerm.Identifier.Value))
            {
                fixedObjectRelations.Add(predicate);
                continue;
            }

            return false;
        }

        if (conditions.Count == 0 || relations.Count == 0)
        {
            return false;
        }

        premise = new ExistentialRulePremise(
            existential.Variable,
            conditions.ToImmutable(),
            negativeConditions.ToImmutable(),
            relations.ToImmutable(),
            fixedObjectRelations.ToImmutable(),
            nestedPremises.ToImmutable());
        return true;
    }
}
