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
                if (!TryCreateEntityContactCondition(profile, participants[0], participants[1],
                        out condition, parameters, out error))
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
        detector = new FunctionRequirement(
            "detect_game_interactions",
            parameters.Values.OrderBy(parameter => parameter.Name, StringComparer.Ordinal).ToImmutableArray(),
            ReturnKind: null,
            [new ReturnRequirement(result)]);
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

            condition = Compare(
                positiveSide ? SemanticExpressionOperator.GreaterThanOrEqual : SemanticExpressionOperator.LessThanOrEqual,
                position,
                positiveSide ? fieldDimension : Number(0));
            return true;
        }

        if (!SemanticGameGeometryReader.TryGetEntityExtent(profile, entity, axis, anchor, parameters, out var extent, out error) ||
            !SemanticGameGeometryReader.TryGetFieldDimension(profile, boundary, axis, parameters, out var size, out error))
        {
            return false;
        }

        condition = positiveSide
            ? Compare(SemanticExpressionOperator.GreaterThanOrEqual,
                Add(position, extent), size)
            : Compare(SemanticExpressionOperator.LessThanOrEqual,
                Subtract(position, extent), Number(0));
        return true;
    }

    private static bool TryCreateEntityContactCondition(
        SemanticGameProfile profile,
        string first,
        string second,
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
        var xOverlaps = And(
            Compare(SemanticExpressionOperator.GreaterThanOrEqual,
                Add(circleX, radiusExpression), rectangleX),
            Compare(SemanticExpressionOperator.LessThanOrEqual,
                Subtract(circleX, radiusExpression), Add(rectangleX, rectangleWidth)));
        var yOverlaps = And(
            Compare(SemanticExpressionOperator.GreaterThanOrEqual,
                Add(circleY, radiusExpression), rectangleY),
            Compare(SemanticExpressionOperator.LessThanOrEqual,
                Subtract(circleY, radiusExpression), Add(rectangleY, rectangleHeight)));
        condition = And(xOverlaps, yOverlaps);
        return true;
    }


    private static SemanticExpression Number(decimal value) =>
        new SemanticNumberExpression(value.ToString(CultureInfo.InvariantCulture));

    private static SemanticExpression Add(SemanticExpression left, SemanticExpression right) =>
        new SemanticBinaryExpression(SemanticExpressionOperator.Add, left, right);

    private static SemanticExpression Subtract(SemanticExpression left, SemanticExpression right) =>
        new SemanticBinaryExpression(SemanticExpressionOperator.Subtract, left, right);

    private static SemanticExpression Compare(
        SemanticExpressionOperator operation,
        SemanticExpression left,
        SemanticExpression right) =>
        new SemanticBinaryExpression(operation, left, right);

    private static SemanticExpression And(SemanticExpression left, SemanticExpression right) =>
        new SemanticBinaryExpression(SemanticExpressionOperator.And, left, right);
}
