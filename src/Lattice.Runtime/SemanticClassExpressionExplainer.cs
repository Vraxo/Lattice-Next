using System.Collections.Immutable;
using System.Globalization;
using Lattice.Client;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

using static Lattice.Runtime.SemanticResponseFormatting;
using static Lattice.Runtime.SemanticWorldModelResponseReasoningHelpers;
namespace Lattice.Runtime;

/// <summary>
/// Explains how a class expression filters individuals, phrase by phrase.
/// </summary>
internal static class SemanticClassExpressionExplainer
{
    internal static bool TryExplainExpression(
        string individual,
        SemanticClassExpression expression,
        SemanticWorldModel model,
        SemanticWorldModelReasoner reasoner,
        out ImmutableArray<string> phrases,
        out ImmutableArray<SemanticWorldModelSource> sources)
    {
        phrases = [];
        sources = [];
        if (expression.Kind == SemanticClassExpressionKind.Some)
        {
            foreach (var candidate in reasoner.GetRelations(individual, expression.Relation))
            {
                if (!reasoner.IsInstanceOf(candidate.Object, expression.TargetType!))
                {
                    continue;
                }

                var nestedPhrases = ImmutableArray<string>.Empty;
                var nestedSources = ImmutableArray<SemanticWorldModelSource>.Empty;
                if (expression.Filler is not null &&
                    !TryExplainExpression(
                        candidate.Object,
                        expression.Filler,
                        model,
                        reasoner,
                        out nestedPhrases,
                        out nestedSources))
                {
                    continue;
                }

                var phrase = FormatCondition(
                    new SemanticRestriction(expression.Relation!, expression.TargetType!),
                    model);
                if (phrase is null)
                {
                    return false;
                }

                if (!nestedPhrases.IsDefaultOrEmpty)
                {
                    phrase += $" that {JoinConditions(nestedPhrases)}";
                }

                phrases = [phrase];
                sources = ImmutableArray.Create(candidate.Source)
                    .AddRange(reasoner.GetMembershipEvidence(candidate.Object, expression.TargetType!))
                    .AddRange(nestedSources);
                return true;
            }

            return false;
        }

        if (expression.Kind == SemanticClassExpressionKind.All)
        {
            var relation = model.FindRelation(expression.Relation!);
            var target = model.FindConcept(expression.TargetType!, SemanticConceptKind.Type);
            if (relation is null || target is null)
            {
                return false;
            }

            var assertionSources = ImmutableArray.CreateBuilder<SemanticWorldModelSource>();
            foreach (var candidate in reasoner.GetRelations(individual, expression.Relation))
            {
                if (!reasoner.IsInstanceOf(candidate.Object, expression.TargetType!))
                {
                    return false;
                }

                assertionSources.Add(candidate.Source);
                assertionSources.AddRange(reasoner.GetMembershipEvidence(candidate.Object, expression.TargetType!));
                if (expression.Filler is not null)
                {
                    if (!TryExplainExpression(candidate.Object, expression.Filler, model, reasoner,
                        out _, out var nestedSources))
                    {
                        return false;
                    }

                    assertionSources.AddRange(nestedSources);
                }
            }

            var phrase = $"{relation.Verb} only elements of type {target.Label}";
            if (expression.Filler is not null)
            {
                var fillerPhrase = FormatExpression(expression.Filler, model);
                if (fillerPhrase is null)
                {
                    return false;
                }

                phrase += $" that {fillerPhrase}";
            }

            phrases = [phrase];
            sources = assertionSources.Distinct().ToImmutableArray();
            return true;
        }

        if (expression.Kind == SemanticClassExpressionKind.Cycle)
        {
            var startRelation = model.FindRelation(expression.StartRelation!);
            var traversalRelation = model.FindRelation(expression.Relation!);
            var targetType = model.FindConcept(expression.TargetType!, SemanticConceptKind.Type);
            var sourceConnection = expression.SourceConnectionRelation is null
                ? null
                : model.FindRelation(expression.SourceConnectionRelation);
            var targetConnection = expression.TargetConnectionRelation is null
                ? null
                : model.FindRelation(expression.TargetConnectionRelation);
            var cycleSources = reasoner.GetCycleEvidence(individual, expression);
            if (startRelation is null || traversalRelation is null ||
                targetType is null || cycleSources.IsDefaultOrEmpty)
            {
                return false;
            }

            phrases =
            [
                $"{startRelation.Verb} {IndefinitePhrase(targetType.Label)} and follows {traversalRelation.Verb} links for at least {expression.MinimumLength} elements before returning to that same element" +
                (sourceConnection is null || targetConnection is null
                    ? string.Empty
                    : $", with each transition matching {sourceConnection.Verb} to {targetConnection.Verb} by identity")
            ];
            sources = cycleSources;
            return true;
        }

        if (expression.Kind == SemanticClassExpressionKind.Or)
        {
            foreach (var operand in expression.Operands)
            {
                if (TryExplainExpression(individual, operand, model, reasoner, out phrases, out sources))
                {
                    return true;
                }
            }

            return false;
        }

        var phraseBuilder = ImmutableArray.CreateBuilder<string>();
        var sourceBuilder = ImmutableArray.CreateBuilder<SemanticWorldModelSource>();
        foreach (var operand in expression.Operands)
        {
            if (!TryExplainExpression(individual, operand, model, reasoner, out var childPhrases, out var childSources))
            {
                return false;
            }

            phraseBuilder.AddRange(childPhrases);
            sourceBuilder.AddRange(childSources);
        }

        phrases = phraseBuilder.ToImmutable();
        sources = sourceBuilder.ToImmutable();
        return true;
    }
}
