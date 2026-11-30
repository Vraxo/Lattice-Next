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
            var participants = GetObjects(profile.Relations, interaction, "interaction-involves-entity");
            var boundaries = participants.Where(entity =>
                GetObjects(profile.Relations, entity, "boundary-has-edge-direction").Length > 0).ToArray();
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
        var directions = GetObjects(profile.Relations, boundary, "boundary-has-edge-direction");
        if (directions.Length != 1 ||
            !TryResolveAxis(profile.Relations, directions[0], out var axis, out var positiveSide))
        {
            error = $"Boundary '{boundary}' must declare one resolvable edge direction.";
            return false;
        }

        if (!TryGetPosition(profile, entity, axis, parameters, out var position, out var anchor, out error))
        {
            return false;
        }

        if (IsInstanceOf(profile.Relations, boundary, "goal-boundary"))
        {
            if (anchor != "center-point" ||
                !TryGetFieldDimension(profile, boundary, axis, parameters, out var fieldDimension, out error))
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

        if (!TryGetEntityExtent(profile, entity, axis, anchor, parameters, out var extent, out error) ||
            !TryGetFieldDimension(profile, boundary, axis, parameters, out var size, out error))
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
        var firstHasRadius = TryGetConfiguration(profile.Configuration, first, "entity-radius-pixels", out _);
        var secondHasRadius = TryGetConfiguration(profile.Configuration, second, "entity-radius-pixels", out _);
        if (firstHasRadius == secondHasRadius)
        {
            error = "Entity contact requires exactly one circular entity with a declared radius.";
            return false;
        }

        var circle = firstHasRadius ? first : second;
        var rectangle = firstHasRadius ? second : first;
        if (!TryGetPosition(profile, circle, "x-axis", parameters, out var circleX, out var circleAnchor, out error) ||
            !TryGetPosition(profile, circle, "y-axis", parameters, out var circleY, out _, out error) ||
            !TryGetPosition(profile, rectangle, "x-axis", parameters, out var rectangleX, out var rectangleAnchor, out error) ||
            !TryGetPosition(profile, rectangle, "y-axis", parameters, out var rectangleY, out _, out error) ||
            circleAnchor != "center-point" || rectangleAnchor != "top-left-corner" ||
            !TryGetConfiguration(profile.Configuration, circle, "entity-radius-pixels", out var radiusText) ||
            !TryGetEntityExtent(profile, rectangle, "x-axis", rectangleAnchor, parameters, out var rectangleWidth, out error) ||
            !TryGetEntityExtent(profile, rectangle, "y-axis", rectangleAnchor, parameters, out var rectangleHeight, out error))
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

    private static bool TryGetPosition(
        SemanticGameProfile profile,
        string entity,
        string axis,
        Dictionary<string, FunctionParameter> parameters,
        out SemanticExpression position,
        out string anchor,
        out string? error)
    {
        var property = axis == "x-axis" ? "entity-x-position-pixels" : "entity-y-position-pixels";
        if (!TryGetConfiguration(profile.Configuration, entity, property, out var value) ||
            !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
        {
            position = new SemanticBooleanExpression(false);
            anchor = string.Empty;
            error = $"Entity '{entity}' requires a numeric '{property}' value.";
            return false;
        }

        var anchors = GetObjects(profile.Relations, entity, "entity-position-measured-from");
        if (anchors.Length != 1 || anchors[0] is not ("center-point" or "top-left-corner"))
        {
            position = new SemanticBooleanExpression(false);
            anchor = string.Empty;
            error = $"Entity '{entity}' must have one supported position anchor.";
            return false;
        }

        var name = SemanticGameRequirementProjector.CreateIdentifier(entity + "_" + property);
        parameters[name] = new FunctionParameter(name, SemanticValueKind.Number);
        position = new SemanticNameExpression(name);
        anchor = anchors[0];
        error = null;
        return true;
    }

    private static bool TryGetEntityExtent(
        SemanticGameProfile profile,
        string entity,
        string axis,
        string anchor,
        Dictionary<string, FunctionParameter> parameters,
        out SemanticExpression extent,
        out string? error)
    {
        var dimensionProperty = axis == "x-axis" ? "entity-width-pixels" : "entity-height-pixels";
        if (TryGetConfiguration(profile.Configuration, entity, "entity-radius-pixels", out var radiusText) &&
            decimal.TryParse(radiusText, NumberStyles.Number, CultureInfo.InvariantCulture, out var radius) && radius >= 0)
        {
            var radiusName = SemanticGameRequirementProjector.CreateIdentifier(entity + "_entity-radius-pixels");
            parameters[radiusName] = new FunctionParameter(radiusName, SemanticValueKind.Number);
            extent = new SemanticNameExpression(radiusName);
            error = null;
            return true;
        }

        if (!TryGetConfiguration(profile.Configuration, entity, dimensionProperty, out var value) ||
            !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var size) || size < 0)
        {
            extent = new SemanticBooleanExpression(false);
            error = $"Entity '{entity}' requires a numeric '{dimensionProperty}' value.";
            return false;
        }

        var name = SemanticGameRequirementProjector.CreateIdentifier(entity + "_" + dimensionProperty);
        parameters[name] = new FunctionParameter(name, SemanticValueKind.Number);
        var dimension = new SemanticNameExpression(name);
        extent = anchor == "center-point"
            ? new SemanticBinaryExpression(SemanticExpressionOperator.Divide, dimension, Number(2))
            : dimension;
        error = null;
        return true;
    }

    private static bool TryGetFieldDimension(
        SemanticGameProfile profile,
        string boundary,
        string axis,
        Dictionary<string, FunctionParameter> parameters,
        out SemanticExpression dimension,
        out string? error)
    {
        var field = GetObjects(profile.Relations, boundary, "entity-on-field");
        var property = axis == "x-axis" ? "field-width-pixels" : "field-height-pixels";
        if (field.Length != 1 ||
            !TryGetConfiguration(profile.Configuration, field[0], property, out var value) ||
            !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
        {
            dimension = new SemanticBooleanExpression(false);
            error = $"Boundary '{boundary}' requires one field with a numeric '{property}' value.";
            return false;
        }

        var name = SemanticGameRequirementProjector.CreateIdentifier(field[0] + "_" + property);
        parameters[name] = new FunctionParameter(name, SemanticValueKind.Number);
        dimension = new SemanticNameExpression(name);
        error = null;
        return true;
    }

    private static bool TryResolveAxis(
        ImmutableArray<SemanticRelationAssertion> relations,
        string direction,
        out string axis,
        out bool positiveSide)
    {
        var matches = new List<(string Axis, bool Positive)>();
        foreach (var assertion in relations.Where(assertion =>
            assertion.Relation == "coordinate-axis-has-positive-direction"))
        {
            if (assertion.Object == direction)
            {
                matches.Add((assertion.Subject, true));
            }
            else if (GetObjects(relations, assertion.Object, "movement-direction-opposite").Contains(direction,
                         StringComparer.Ordinal))
            {
                matches.Add((assertion.Subject, false));
            }
        }

        var distinct = matches.Distinct().ToArray();
        axis = distinct.Length == 1 ? distinct[0].Axis : string.Empty;
        positiveSide = distinct.Length == 1 && distinct[0].Positive;
        return distinct.Length == 1 && axis is "x-axis" or "y-axis";
    }

    private static bool TryGetConfiguration(
        ImmutableArray<SemanticDataAssertion> configuration,
        string subject,
        string property,
        out string value)
    {
        var values = configuration.Where(assertion => assertion.Subject == subject && assertion.Property == property)
            .Select(assertion => assertion.Value).Distinct(StringComparer.Ordinal).ToArray();
        value = values.Length == 1 ? values[0] : string.Empty;
        return values.Length == 1;
    }

    private static bool IsInstanceOf(
        ImmutableArray<SemanticRelationAssertion> relations,
        string individual,
        string type)
    {
        var pending = new Queue<string>(relations
            .Where(assertion => assertion.Subject == individual && assertion.Relation == "instance-of")
            .Select(assertion => assertion.Object));
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (pending.TryDequeue(out var current))
        {
            if (current == type)
            {
                return true;
            }

            if (!visited.Add(current))
            {
                continue;
            }

            foreach (var parent in relations.Where(assertion => assertion.Subject == current && assertion.Relation == "is-a"))
            {
                pending.Enqueue(parent.Object);
            }
        }

        return false;
    }

    private static string[] GetObjects(
        ImmutableArray<SemanticRelationAssertion> relations,
        string subject,
        string relation) => relations.Where(assertion => assertion.Subject == subject && assertion.Relation == relation)
        .Select(assertion => assertion.Object).Distinct(StringComparer.Ordinal).ToArray();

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
