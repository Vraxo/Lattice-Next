using System.Collections.Immutable;
using System.Globalization;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Generation;

/// <summary>
/// Builds a generic geometry-based interaction detector from semantic entities, positions, shapes, and field
/// boundaries. It produces Boolean observations for movement/collision/scoring projectors without naming a
/// game or graphics library.
/// </summary>
public static class SemanticGameInteractionRequirementProjector
{
    public static bool TryCreate(
        SemanticGameProfile profile,
        out FunctionRequirement? detector,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        detector = null;
        error = null;

        var interactions = profile.Relations
            .Where(assertion => assertion.Relation == "instance-of" && assertion.Object == "game-interaction")
            .Select(assertion => assertion.Subject)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(interaction => interaction, StringComparer.Ordinal)
            .ToArray();
        if (interactions.Length == 0)
        {
            error = "The game profile does not declare any interactions.";
            return false;
        }

        var parameters = new Dictionary<string, FunctionParameter>(StringComparer.Ordinal);
        var body = ImmutableArray.CreateBuilder<ProgramRequirement>();
        var entries = ImmutableArray.CreateBuilder<SemanticRecordEntry>();
        foreach (var interaction in interactions)
        {
            var participants = SemanticGameGeometryReader.GetObjects(profile.Relations, interaction, "interaction-involves-entity");
            var boundaries = participants.Where(entity =>
                SemanticGameGeometryReader.GetObjects(profile.Relations, entity, "boundary-has-edge-direction").Length > 0).ToArray();
            SemanticExpression condition;
            if (boundaries.Length == 1)
            {
                var movingEntities = participants.Where(entity => entity != boundaries[0]).ToArray();
                if (movingEntities.Length != 1 ||
                    !TryCreateBoundaryCondition(profile, movingEntities[0], boundaries[0], out condition, parameters, out error))
                {
                    error ??= $"Interaction '{interaction}' must identify one moving entity and one boundary.";
                    return false;
                }
            }
            else if (boundaries.Length == 0 && participants.Length == 2)
            {
                if (!TryCreateEntityContactCondition(profile, participants[0], participants[1], interaction,
                        body, out condition, parameters, out error))
                {
                    error ??= $"Interaction '{interaction}' has unsupported entity geometry.";
                    return false;
                }
            }
            else
            {
                error = $"Interaction '{interaction}' has ambiguous participants or boundary types.";
                return false;
            }

            var flag = SemanticGameRequirementProjector.CreateIdentifier(interaction + "_occurred");
            entries.Add(new SemanticRecordEntry(flag, condition));
        }

        var result = new SemanticRecordLiteralExpression(entries.ToImmutable());
        body.Add(new ReturnRequirement(result));
        detector = new FunctionRequirement(
            "detect_game_interactions",
            parameters.Values.OrderBy(parameter => parameter.Name, StringComparer.Ordinal).ToImmutableArray(),
            ReturnKind: null,
            body.ToImmutable());
        return true;
    }

    private static bool TryCreateBoundaryCondition(
        SemanticGameProfile profile,
        string entity,
        string boundary,
        out SemanticExpression condition,
        Dictionary<string, FunctionParameter> parameters,
        out string? error)
    {
        condition = new SemanticBooleanExpression(false);
        error = null;
        var directions = SemanticGameGeometryReader.GetObjects(profile.Relations, boundary, "boundary-has-edge-direction");
        if (directions.Length != 1 ||
            !SemanticGameGeometryReader.TryResolveAxis(profile.Relations, directions[0], out var axis, out var positiveSide))
        {
            error = $"Boundary '{boundary}' must declare one resolvable edge direction.";
            return false;
        }

        if (!SemanticGameGeometryReader.TryGetPosition(profile, entity, axis, parameters, out var position, out var anchor, out error))
        {
            return false;
        }

        if (SemanticGameGeometryReader.IsInstanceOf(profile.Relations, boundary, "goal-boundary"))
        {
            if (anchor != "center-point" ||
                !SemanticGameGeometryReader.TryGetFieldDimension(profile, boundary, axis, parameters, out var fieldDimension, out error))
            {
                error ??= $"Goal crossing for '{entity}' requires a center-based position and field dimension.";
                return false;
            }

            condition = SemanticGameExpressionFactory.Compare(
                positiveSide ? SemanticExpressionOperator.GreaterThanOrEqual : SemanticExpressionOperator.LessThanOrEqual,
                position,
                positiveSide ? fieldDimension : SemanticGameExpressionFactory.Number(0));
            return true;
        }

        if (!SemanticGameGeometryReader.TryGetEntityExtent(profile, entity, axis, anchor, parameters, out var extent, out error) ||
            !SemanticGameGeometryReader.TryGetFieldDimension(profile, boundary, axis, parameters, out var size, out error))
        {
            return false;
        }

        condition = positiveSide
            ? SemanticGameExpressionFactory.Compare(SemanticExpressionOperator.GreaterThanOrEqual,
                SemanticGameExpressionFactory.Add(position, extent), size)
            : SemanticGameExpressionFactory.Compare(SemanticExpressionOperator.LessThanOrEqual,
                SemanticGameExpressionFactory.Subtract(position, extent), SemanticGameExpressionFactory.Number(0));
        return true;
    }

    private static bool TryCreateEntityContactCondition(
        SemanticGameProfile profile,
        string first,
        string second,
        string interaction,
        ImmutableArray<ProgramRequirement>.Builder body,
        out SemanticExpression condition,
        Dictionary<string, FunctionParameter> parameters,
        out string? error)
    {
        condition = new SemanticBooleanExpression(false);
        error = null;
        var firstHasRadius = SemanticGameGeometryReader.TryGetConfiguration(profile.Configuration, first, "entity-radius-pixels", out _);
        var secondHasRadius = SemanticGameGeometryReader.TryGetConfiguration(profile.Configuration, second, "entity-radius-pixels", out _);
        if (firstHasRadius == secondHasRadius)
        {
            error = "Entity contact requires exactly one circular entity with a declared radius.";
            return false;
        }

        var circle = firstHasRadius ? first : second;
        var rectangle = firstHasRadius ? second : first;
        if (!SemanticGameGeometryReader.TryGetPosition(profile, circle, "x-axis", parameters, out var circleX, out var circleAnchor, out error) ||
            !SemanticGameGeometryReader.TryGetPosition(profile, circle, "y-axis", parameters, out var circleY, out _, out error) ||
            !SemanticGameGeometryReader.TryGetPosition(profile, rectangle, "x-axis", parameters, out var rectangleX, out var rectangleAnchor, out error) ||
            !SemanticGameGeometryReader.TryGetPosition(profile, rectangle, "y-axis", parameters, out var rectangleY, out _, out error) ||
            circleAnchor != "center-point" || rectangleAnchor != "top-left-corner" ||
            !SemanticGameGeometryReader.TryGetConfiguration(profile.Configuration, circle, "entity-radius-pixels", out var radiusText) ||
            !SemanticGameGeometryReader.TryGetEntityExtent(profile, rectangle, "x-axis", rectangleAnchor, parameters, out var rectangleWidth, out error) ||
            !SemanticGameGeometryReader.TryGetEntityExtent(profile, rectangle, "y-axis", rectangleAnchor, parameters, out var rectangleHeight, out error))
        {
            error ??= "Circular-to-rectangular contact requires center and top-left anchors and declared dimensions.";
            return false;
        }

        if (!decimal.TryParse(radiusText, NumberStyles.Number, CultureInfo.InvariantCulture, out var radius) || radius < 0)
        {
            error = $"Entity '{circle}' has an unsupported radius.";
            return false;
        }

        var radiusName = SemanticGameRequirementProjector.CreateIdentifier(circle + "_entity-radius-pixels");
        parameters[radiusName] = new FunctionParameter(radiusName, SemanticValueKind.Number);
        var radiusExpression = new SemanticNameExpression(radiusName);
        var horizontalDistance = AddAxisDistanceRequirements(
            interaction + "_horizontal_separation", circleX, rectangleX, rectangleWidth, body);
        var verticalDistance = AddAxisDistanceRequirements(
            interaction + "_vertical_separation", circleY, rectangleY, rectangleHeight, body);
        var distanceSquared = SemanticGameExpressionFactory.Add(
            new SemanticBinaryExpression(SemanticExpressionOperator.Multiply, horizontalDistance, horizontalDistance),
            new SemanticBinaryExpression(SemanticExpressionOperator.Multiply, verticalDistance, verticalDistance));
        var radiusSquared = new SemanticBinaryExpression(
            SemanticExpressionOperator.Multiply, radiusExpression, radiusExpression);
        condition = SemanticGameExpressionFactory.Compare(
            SemanticExpressionOperator.LessThanOrEqual, distanceSquared, radiusSquared);
        return true;
    }

    private static SemanticExpression AddAxisDistanceRequirements(
        string name,
        SemanticExpression circlePosition,
        SemanticExpression rectangleStart,
        SemanticExpression rectangleExtent,
        ImmutableArray<ProgramRequirement>.Builder body)
    {
        var distance = SemanticGameRequirementProjector.CreateIdentifier(name + "_pixels");
        var distanceExpression = new SemanticNameExpression(distance);
        var rectangleEnd = SemanticGameExpressionFactory.Add(rectangleStart, rectangleExtent);
        body.Add(new AssignmentRequirement(distance, SemanticGameExpressionFactory.Number(0)));
        body.Add(new ConditionalRequirement(
            SemanticGameExpressionFactory.Compare(
                SemanticExpressionOperator.LessThan, circlePosition, rectangleStart),
            [new AssignmentRequirement(distance,
                SemanticGameExpressionFactory.Subtract(rectangleStart, circlePosition))],
            [new ConditionalRequirement(
                SemanticGameExpressionFactory.Compare(
                    SemanticExpressionOperator.GreaterThan, circlePosition, rectangleEnd),
                [new AssignmentRequirement(distance,
                    SemanticGameExpressionFactory.Subtract(circlePosition, rectangleEnd))],
                ImmutableArray<ProgramRequirement>.Empty)]));
        return distanceExpression;
    }
}
