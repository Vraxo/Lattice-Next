using System.Collections.Immutable;
using System.Globalization;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Generation;

/// <summary>Reads entity positions, extents, and axes out of a game profile.</summary>
internal static class SemanticGameGeometryReader
{
    internal static bool TryGetPosition(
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

    internal static bool TryGetEntityExtent(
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
            ? new SemanticBinaryExpression(SemanticExpressionOperator.Divide, dimension, SemanticGameExpressionFactory.Number(2))
            : dimension;
        error = null;
        return true;
    }

    internal static bool TryGetFieldDimension(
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

    internal static bool TryResolveAxis(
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

    internal static bool TryGetConfiguration(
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

    internal static bool IsInstanceOf(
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

    internal static string[] GetObjects(
        ImmutableArray<SemanticRelationAssertion> relations,
        string subject,
        string relation) => relations.Where(assertion => assertion.Subject == subject && assertion.Relation == relation)
        .Select(assertion => assertion.Object).Distinct(StringComparer.Ordinal).ToArray();
}
