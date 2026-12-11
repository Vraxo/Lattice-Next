using System.Collections.Immutable;

namespace Lattice.Core.Reasoning;

internal static class SemanticClassExpressionValidator
{
    private static bool ValidateExpression(
        SemanticClassExpression expression,
        int depth,
        ref int nodeCount,
        IReadOnlyDictionary<string, SemanticRelationDefinition> relations,
        IReadOnlyDictionary<string, SemanticConcept> concepts,
        ImmutableArray<SemanticRestriction>.Builder restrictions)
    {
        if (depth > 8 || ++nodeCount > 64)
        {
            return false;
        }

        if (expression.Kind is SemanticClassExpressionKind.Some or SemanticClassExpressionKind.All)
        {
            if (string.IsNullOrWhiteSpace(expression.Relation) ||
                !relations.TryGetValue(expression.Relation, out var relation) ||
                relation.SubjectKind != SemanticRelationArgumentKind.Individual ||
                relation.ObjectKind != SemanticRelationArgumentKind.Individual ||
                relation.DomainType is null ||
                relation.RangeType is null ||
                string.IsNullOrWhiteSpace(expression.TargetType) ||
                !SemanticWorldModelValidation.IsType(concepts, expression.TargetType) ||
                !expression.Operands.IsDefaultOrEmpty ||
                expression.StartRelation is not null ||
                expression.MinimumLength != 0 ||
                expression.SourceConnectionRelation is not null ||
                expression.TargetConnectionRelation is not null ||
                (expression.Filler is not null &&
                 !ValidateExpression(expression.Filler, depth + 1, ref nodeCount, relations, concepts, restrictions)))
            {
                return false;
            }

            restrictions.Add(new SemanticRestriction(expression.Relation, expression.TargetType));
            return true;
        }

        if (expression.Kind == SemanticClassExpressionKind.Cycle)
        {
            return !string.IsNullOrWhiteSpace(expression.Relation) &&
                relations.TryGetValue(expression.Relation, out var traversalRelation) &&
                traversalRelation.SubjectKind == SemanticRelationArgumentKind.Individual &&
                traversalRelation.ObjectKind == SemanticRelationArgumentKind.Individual &&
                traversalRelation.DomainType is not null &&
                traversalRelation.RangeType is not null &&
                !string.IsNullOrWhiteSpace(expression.StartRelation) &&
                relations.TryGetValue(expression.StartRelation, out var startRelation) &&
                startRelation.SubjectKind == SemanticRelationArgumentKind.Individual &&
                startRelation.ObjectKind == SemanticRelationArgumentKind.Individual &&
                startRelation.DomainType is not null &&
                startRelation.RangeType is not null &&
                !string.IsNullOrWhiteSpace(expression.TargetType) &&
                SemanticWorldModelValidation.IsType(concepts, expression.TargetType) &&
                expression.MinimumLength is >= 2 and <= 64 &&
                ((expression.SourceConnectionRelation is null &&
                  expression.TargetConnectionRelation is null) ||
                 (SemanticWorldModelValidation.IsValidConnectionRelation(expression.SourceConnectionRelation, relations) &&
                  SemanticWorldModelValidation.IsValidConnectionRelation(expression.TargetConnectionRelation, relations))) &&
                expression.Filler is null &&
                expression.Operands.IsDefaultOrEmpty;
        }

        if (expression.Kind is not (SemanticClassExpressionKind.And or SemanticClassExpressionKind.Or) ||
            expression.Relation is not null ||
            expression.StartRelation is not null ||
            expression.TargetType is not null ||
            expression.MinimumLength != 0 ||
            expression.SourceConnectionRelation is not null ||
            expression.TargetConnectionRelation is not null ||
            expression.Filler is not null ||
            expression.Operands.IsDefault ||
            expression.Operands.Length < 2)
        {
            return false;
        }

        foreach (var operand in expression.Operands)
        {
            if (operand is null ||
                !ValidateExpression(operand, depth + 1, ref nodeCount, relations, concepts, restrictions))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool TryCreateExpression(
        string ownerType,
        SemanticClassExpression? expression,
        IReadOnlyDictionary<string, SemanticConcept> concepts,
        IReadOnlyDictionary<string, SemanticRelationDefinition> relations,
        out SemanticClassExpression? parsed,
        out ImmutableArray<SemanticRestriction> restrictions,
        out string? error)
    {
        parsed = null;
        restrictions = [];
        error = null;
        if (expression is null)
        {
            return true;
        }

        var collected = ImmutableArray.CreateBuilder<SemanticRestriction>();
        var nodeCount = 0;
        if (!ValidateExpression(expression, 0, ref nodeCount, relations, concepts, collected))
        {
            error = $"Type definition '{ownerType}' contains an invalid class expression. Use valid some, all, cycle, and/or expressions.";
            return false;
        }

        parsed = expression;
        restrictions = collected.ToImmutable();
        return true;
    }
}
