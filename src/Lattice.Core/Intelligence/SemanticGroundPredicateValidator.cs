using Lattice.Core.Semantics;

namespace Lattice.Core.Intelligence;

/// <summary>
/// Validates ground predicate candidates: predicate and argument shape, named individuals,
/// definite descriptions, one supported unresolved reference, and the lexical rules an
/// identifier or description must satisfy.
/// </summary>
internal static class SemanticGroundPredicateValidator
{
    internal static bool TryValidateGroundPredicate(
        PredicateApplication predicate,
        bool allowUnresolvedReference,
        out string? error)
    {
        if (!IsValidIdentifier(predicate.Predicate.Value) ||
            predicate.Arguments.IsDefault ||
            predicate.Arguments.Length is < 1 or > 2)
        {
            error = "A supported predicate must have a valid identifier and one or two arguments.";
            return false;
        }

        var unresolvedCount = 0;

        foreach (var argument in predicate.Arguments)
        {
            switch (argument)
            {
                case IndividualTerm individual when
                    IsValidIdentifier(individual.Identifier.Value):
                    break;

                case DescriptiveIndividualTerm description when
                    IsValidDescription(description):
                    break;

                case UnresolvedReferenceTerm reference when
                    allowUnresolvedReference &&
                    string.Equals(reference.Reference.Value, "it", StringComparison.Ordinal):
                    unresolvedCount++;

                    if (unresolvedCount > 1)
                    {
                        error = "A relation may contain at most one unresolved reference.";
                        return false;
                    }

                    break;

                default:
                    error = "A ground predicate may contain only named individuals, definite descriptions, and one supported unresolved reference.";
                    return false;
            }
        }

        if (unresolvedCount == 1 &&
            predicate.Arguments.Length == 2 &&
            !IsConcreteIndividual(predicate.Arguments[0] is UnresolvedReferenceTerm
                ? predicate.Arguments[1]
                : predicate.Arguments[0]))
        {
            error = "A relational reference must be paired with one concrete individual.";
            return false;
        }

        error = null;
        return true;
    }

    internal static bool IsConcreteIndividual(SemanticTerm? term) =>
        term switch
        {
            IndividualTerm individual => IsValidIdentifier(individual.Identifier.Value),
            DescriptiveIndividualTerm description => IsValidDescription(description),
            _ => false
        };

    private static bool IsValidDescription(DescriptiveIndividualTerm description) =>
        IsValidIdentifier(description.Head.Value) &&
        !description.Modifiers.IsDefault &&
        description.Modifiers.All(modifier => IsValidIdentifier(modifier.Value));

    internal static bool IsValidIdentifier(string? value)
    {
        if (string.IsNullOrEmpty(value) ||
            value[0] is < 'a' or > 'z')
        {
            return false;
        }

        return value.All(character =>
            character is >= 'a' and <= 'z' or
                >= '0' and <= '9' or '-');
    }
}
