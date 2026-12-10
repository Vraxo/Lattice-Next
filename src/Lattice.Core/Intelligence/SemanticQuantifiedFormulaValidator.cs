using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Intelligence;

/// <summary>
/// Validates the quantified shapes a translator candidate may take: existential claims and
/// universal rules, including the flat unary conditions their bodies are restricted to.
/// </summary>
internal static class SemanticQuantifiedFormulaValidator
{
    internal static bool TryValidateExistential(
        ExistentialQuantification existential,
        out string? error)
    {
        if (existential.Variable is null ||
            !SemanticGroundPredicateValidator.IsValidIdentifier(existential.Variable.Identifier.Value))
        {
            error = "An existential claim must declare a valid variable.";
            return false;
        }

        return TryValidateUnaryConditions(
            existential.Body,
            existential.Variable,
            out error);
    }

    internal static bool TryValidateUniversalRule(
        UniversalQuantification universal,
        out string? error)
    {
        if (universal.Variable is null ||
            !SemanticGroundPredicateValidator.IsValidIdentifier(universal.Variable.Identifier.Value) ||
            universal.Body is not Implication implication)
        {
            error = "A universal assertion must contain one implication with a valid bound variable.";
            return false;
        }

        if (!TryValidateUniversalConditions(implication.Premise, universal.Variable, out error))
        {
            return false;
        }

        var conclusion = implication.Conclusion switch
        {
            PredicateApplication predicate => predicate,
            Negation { Formula: PredicateApplication predicate } => predicate,
            _ => null
        };

        if (conclusion is null ||
            !SemanticGroundPredicateValidator.IsValidIdentifier(conclusion.Predicate.Value) ||
            conclusion.Arguments.IsDefault)
        {
            error = "A universal rule must conclude with a supported predicate or its explicit negation.";
            return false;
        }

        if (conclusion.Arguments.Length == 1 &&
            conclusion.Arguments[0] is VariableTerm unaryVariable &&
            unaryVariable.Identifier == universal.Variable.Identifier)
        {
            return true;
        }

        if (conclusion.Arguments.Length == 2 &&
            conclusion.Arguments[0] is VariableTerm subject &&
            subject.Identifier == universal.Variable.Identifier &&
            SemanticGroundPredicateValidator.IsConcreteIndividual(conclusion.Arguments[1]))
        {
            return true;
        }

        error = "A universal rule must conclude with its bound individual or relate it to one fixed concrete object.";
        return false;
    }

    internal static bool TryValidateUniversalConditions(SemanticFormula formula, VariableTerm variable, out string? error)
    {
        if (!TryGetFlatConjuncts(formula, out var conjuncts))
        {
            error = "Universal conditions must be a flat, non-empty conjunction of supported premises.";
            return false;
        }
        var hasUnaryPremise = false;
        foreach (var conjunct in conjuncts)
        {
            var isNegative = conjunct is Negation;
            var predicate = conjunct switch
            {
                PredicateApplication positive => positive,
                Negation { Formula: PredicateApplication negative } => negative,
                _ => null
            };
            if (predicate is null || !SemanticGroundPredicateValidator.IsValidIdentifier(predicate.Predicate.Value) || predicate.Arguments.IsDefault)
            {
                error = "Every universal condition must be a supported predicate.";
                return false;
            }
            if (predicate.Arguments.Length == 1 &&
                predicate.Arguments[0] is VariableTerm unary && unary.Identifier == variable.Identifier)
            {
                hasUnaryPremise = true;
                continue;
            }
            if (!isNegative && predicate.Arguments.Length == 2 &&
                predicate.Arguments[0] is VariableTerm subject && subject.Identifier == variable.Identifier &&
                SemanticGroundPredicateValidator.IsConcreteIndividual(predicate.Arguments[1])) continue;
            error = "Universal conditions may contain unary premises and positive relations to one fixed concrete object.";
            return false;
        }
        if (!hasUnaryPremise)
        {
            error = "A universal rule must include at least one unary premise to identify its subject.";
            return false;
        }
        error = null;
        return true;
    }

    internal static bool TryValidateUnaryConditions(
        SemanticFormula formula,
        VariableTerm variable,
        out string? error,
        bool allowNegation = false)
    {
        if (!TryGetFlatConjuncts(formula, out var conjuncts))
        {
            error = "Quantified conditions must be one unary predicate or a flat, non-empty conjunction of unary predicates.";
            return false;
        }

        foreach (var conjunct in conjuncts)
        {
            var predicate = conjunct switch
            {
                PredicateApplication positive => positive,
                Negation { Formula: PredicateApplication negative } when allowNegation => negative,
                _ => null
            };

            if (predicate is null ||
                !SemanticGroundPredicateValidator.IsValidIdentifier(predicate.Predicate.Value) ||
                predicate.Arguments.IsDefault ||
                predicate.Arguments.Length != 1 ||
                predicate.Arguments[0] is not VariableTerm argument ||
                argument.Identifier != variable.Identifier)
            {
                error = allowNegation
                    ? "Every quantified condition must be a unary predicate or its explicit negation over the declared variable."
                    : "Every quantified condition must be a unary predicate over the declared variable.";
                return false;
            }
        }

        error = null;
        return true;
    }

    private static bool TryGetFlatConjuncts(
        SemanticFormula formula,
        out ImmutableArray<SemanticFormula> conjuncts)
    {
        switch (formula)
        {
            case PredicateApplication predicate:
                conjuncts = ImmutableArray.Create<SemanticFormula>(predicate);
                return true;

            case Negation { Formula: PredicateApplication }:
                conjuncts = ImmutableArray.Create(formula);
                return true;

            case Conjunction conjunction when !conjunction.Conjuncts.IsDefaultOrEmpty:
                conjuncts = conjunction.Conjuncts;
                return true;

            default:
                conjuncts = ImmutableArray<SemanticFormula>.Empty;
                return false;
        }
    }
}
