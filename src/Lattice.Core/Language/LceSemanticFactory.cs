using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

/// <summary>
/// Builds the semantic meaning of an LCE 0.9 sentence: predicates, relations, existential and
/// universal formulas, and the terms built from them. It decides how a matched sentence is spelled
/// in semantics; <see cref="LceParser"/> decides which sentences match.
/// </summary>
internal static class LceSemanticFactory
{
    internal static ExistentialQuantification CreateExistentialFormula(
        string description,
        string? additionalProperty)
    {
        var variable = new VariableTerm(new SemanticIdentifier("x"));
        var predicates = description
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => CreatePredicate(word, variable))
            .ToImmutableArray();

        var conditions = additionalProperty is null
            ? predicates
            : predicates.Add(CreatePredicate(additionalProperty, variable));

        SemanticFormula body = conditions.Length == 1
            ? conditions[0]
            : new Conjunction(conditions.Cast<SemanticFormula>().ToImmutableArray());

        return new ExistentialQuantification(variable, body);
    }

    internal static ImmutableArray<PredicateApplication> CreateUniversalPremises(
        string description,
        VariableTerm variable) =>
        description
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => CreatePredicate(word, variable))
            .ToImmutableArray();

    internal static PredicateApplication CreatePredicate(string predicate, SemanticTerm argument) =>
        new(
            CreateIdentifier(predicate),
            ImmutableArray.Create(argument));

    internal static PredicateApplication CreateRelationPredicate(
        string predicate,
        string individual,
        string objectValue) =>
        new(
            CreateIdentifier(predicate),
            ImmutableArray.Create<SemanticTerm>(
                CreateRelationSubjectTerm(individual),
                CreateRelationObjectTerm(objectValue)));

    internal static SemanticTerm CreateRelationSubjectTerm(string value) =>
        value is "It" or "it"
            ? CreateUnresolvedReference()
            : CreateSubjectTerm(value);

    internal static SemanticTerm CreateRelationObjectTerm(string value) =>
        value == "it"
            ? CreateUnresolvedReference()
            : CreateSubjectTerm(value);

    internal static bool HasMultipleUnresolvedReferences(PredicateApplication predicate) =>
        predicate.Arguments.Count(argument => argument is UnresolvedReferenceTerm) > 1;

    internal static string InflectThirdPersonSingular(string verb)
    {
        if (verb is "have" or "do" or "go")
        {
            return verb switch
            {
                "have" => "has",
                "do" => "does",
                "go" => "goes",
                _ => verb
            };
        }

        if (verb.Length > 1 &&
            verb[^1] == 'y' &&
            verb[^2] is not ('a' or 'e' or 'i' or 'o' or 'u'))
        {
            return $"{verb[..^1]}ies";
        }

        if (verb.EndsWith("s", StringComparison.Ordinal) ||
            verb.EndsWith("x", StringComparison.Ordinal) ||
            verb.EndsWith("z", StringComparison.Ordinal) ||
            verb.EndsWith("ch", StringComparison.Ordinal) ||
            verb.EndsWith("sh", StringComparison.Ordinal) ||
            verb.EndsWith("o", StringComparison.Ordinal))
        {
            return $"{verb}es";
        }

        return $"{verb}s";
    }

    internal static SemanticTerm CreateSubjectTerm(string value)
    {
        if (!value.StartsWith("the ", StringComparison.OrdinalIgnoreCase))
        {
            return new IndividualTerm(CreateIdentifier(value));
        }

        var words = value[4..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var modifiers = words[..^1]
            .Select(CreateIdentifier)
            .ToImmutableArray();

        return new DescriptiveIndividualTerm(
            CreateIdentifier(words[^1]),
            modifiers);
    }

    internal static UnresolvedReferenceTerm CreateUnresolvedReference() =>
        new(new SemanticIdentifier("it"));

    internal static SemanticIdentifier CreateIdentifier(string value) =>
        new(value.ToLowerInvariant());
}
