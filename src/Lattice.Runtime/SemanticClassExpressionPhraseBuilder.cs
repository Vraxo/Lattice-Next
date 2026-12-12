using System.Collections.Immutable;
using Lattice.Core.Reasoning;

namespace Lattice.Runtime;

/// <summary>
/// Converts supported class-expression structures into reusable English relative-clause structure.
/// It does not generate sentences or choose response templates.
/// </summary>
internal static class SemanticClassExpressionPhraseBuilder
{
    internal static bool TryBuild(
        SemanticClassExpression? expression,
        SemanticWorldModel model,
        out EnglishRelativeClause? clause)
    {
        ArgumentNullException.ThrowIfNull(model);
        clause = null;

        if (expression is null)
        {
            return false;
        }

        if (expression.Kind is SemanticClassExpressionKind.Some or SemanticClassExpressionKind.All)
        {
            var relation = model.FindRelation(expression.Relation!);
            var target = model.FindConcept(expression.TargetType!, SemanticConceptKind.Type);
            if (relation is null || target is null)
            {
                return false;
            }

            var targetPhrase = expression.Kind == SemanticClassExpressionKind.All
                ? new EnglishNounPhrase(
                    "elements",
                    EnglishDeterminer.None,
                    EnglishGrammaticalNumber.Plural,
                    OfComplement: new EnglishNounPhrase($"type {target.Label}", EnglishDeterminer.None))
                : new EnglishNounPhrase(
                    target.Label,
                    Indefinite(target.Label) is "a" or "an"
                        ? EnglishDeterminer.Indefinite
                        : EnglishDeterminer.None);

            if (expression.Filler is not null)
            {
                if (!TryBuild(expression.Filler, model, out var filler))
                {
                    return false;
                }

                targetPhrase = targetPhrase with { RelativeClause = filler };
            }

            clause = new EnglishRelativeClause(
            [
                new EnglishVerbPredicate(
                    relation.Verb,
                    targetPhrase,
                    expression.Kind == SemanticClassExpressionKind.All ? "only" : null,
                    relation.ObjectRole)
            ]);
            return true;
        }

        if (expression.Kind is not (SemanticClassExpressionKind.And or SemanticClassExpressionKind.Or) ||
            expression.Operands.IsDefaultOrEmpty)
        {
            return false;
        }

        var conjunction = expression.Kind == SemanticClassExpressionKind.And
            ? EnglishConjunction.And
            : EnglishConjunction.Or;
        var predicates = ImmutableArray.CreateBuilder<EnglishVerbPredicate>();

        foreach (var operand in expression.Operands)
        {
            if (!TryBuild(operand, model, out var child) ||
                (child!.Conjunction != conjunction && child.Predicates.Length > 1))
            {
                return false;
            }

            predicates.AddRange(child.Predicates);
        }

        clause = new EnglishRelativeClause(predicates.ToImmutable(), conjunction);
        return true;
    }

    private static string Indefinite(string phrase) =>
        SemanticResponseFormatting.Indefinite(phrase);
}
