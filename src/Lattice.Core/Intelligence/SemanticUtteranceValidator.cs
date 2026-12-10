using Lattice.Core.Semantics;

namespace Lattice.Core.Intelligence;

public sealed class SemanticUtteranceValidator
{
    public bool TryValidate(
        SemanticTranslationCandidate? candidate,
        out string? error)
    {
        error = null;

        if (candidate is null || candidate.Meaning is null)
        {
            error = "The translator returned an incomplete semantic candidate.";
            return false;
        }

        return candidate.Kind switch
        {
            UtteranceKind.Assertion => TryValidateAssertion(candidate.Meaning, out error),
            UtteranceKind.Question => TryValidateQuestion(candidate.Meaning, out error),
            _ => SetError("The translator returned an unsupported utterance kind.", out error)
        };
    }

    private static bool TryValidateAssertion(
        SemanticFormula meaning,
        out string? error)
    {
        switch (meaning)
        {
            case PredicateApplication predicate:
                return SemanticGroundPredicateValidator.TryValidateGroundPredicate(predicate, allowUnresolvedReference: true, out error);

            case ExistentialQuantification existential:
                return SemanticQuantifiedFormulaValidator.TryValidateExistential(existential, out error);

            case UniversalQuantification universal:
                return SemanticQuantifiedFormulaValidator.TryValidateUniversalRule(universal, out error);

            default:
                error = "Assertions must be ground facts, supported existential claims, or supported universal rules.";
                return false;
        }
    }

    private static bool TryValidateQuestion(
        SemanticFormula meaning,
        out string? error)
    {
        switch (meaning)
        {
            case PredicateApplication predicate:
                return SemanticGroundPredicateValidator.TryValidateGroundPredicate(predicate, allowUnresolvedReference: true, out error);

            case ExistentialQuantification existential:
                return SemanticQuantifiedFormulaValidator.TryValidateExistential(existential, out error);

            default:
                error = "Questions must be ground predicate queries or supported existence queries.";
                return false;
        }
    }

    private static bool SetError(string message, out string? error)
    {
        error = message;
        return false;
    }
}
