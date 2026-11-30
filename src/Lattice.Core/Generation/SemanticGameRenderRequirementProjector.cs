using System.Collections.Immutable;
using System.Globalization;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Generation;

public sealed record SemanticGameGraphicsApiContracts(
    string RectangleDraw,
    string CircleDraw,
    string ClearSurface,
    string PresentSurface);

/// <summary>
/// Projects positioned game geometry into a generic render function. The selected language/API layer supplies
/// draw, clear, and present contracts; no graphics library or game identity is named by the profile projector.
/// </summary>
public static class SemanticGameRenderRequirementProjector
{
    public static bool TryCreate(
        SemanticGameProfile profile,
        string rectangleDrawContract,
        string circleDrawContract,
        string clearSurfaceContract,
        string presentSurfaceContract,
        out FunctionRequirement? renderFunction,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        renderFunction = null;
        error = null;
        if (new[] { rectangleDrawContract, circleDrawContract, clearSurfaceContract, presentSurfaceContract }
            .Any(string.IsNullOrWhiteSpace))
        {
            error = "Rendering requires draw, clear, and present contracts from selected graphics knowledge.";
            return false;
        }

        var drawables = profile.Configuration
            .Where(assertion => assertion.Property is "entity-radius-pixels" or "entity-width-pixels" or "entity-height-pixels")
            .Select(assertion => assertion.Subject)
            .Distinct(StringComparer.Ordinal)
            .Where(entity => !IsInstanceOf(profile.Relations, entity, "game-boundary"))
            .OrderBy(entity => entity, StringComparer.Ordinal)
            .ToArray();
        if (drawables.Length == 0)
        {
            error = "The game profile has no positioned entities with drawable geometry.";
            return false;
        }

        var backgroundColors = profile.Relations
            .Where(assertion => assertion.Subject == profile.Game.Id && assertion.Relation == "game-has-background-color")
            .Select(assertion => assertion.Object)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (backgroundColors.Length != 1)
        {
            error = "The game profile must declare exactly one background color.";
            return false;
        }

        var parameters = new Dictionary<string, FunctionParameter>(StringComparer.Ordinal)
        {
            ["screen"] = new FunctionParameter("screen", null)
        };
        var body = ImmutableArray.CreateBuilder<ProgramRequirement>();
        body.Add(ApiCall(clearSurfaceContract,
            new SemanticNameExpression("screen"),
            new SemanticTextExpression(backgroundColors[0])));

        var drawnEntities = 0;
        foreach (var entity in drawables)
        {
            var hasRadius = TryGetUniqueValue(profile.Configuration, entity, "entity-radius-pixels", out var radiusText);
            var hasWidth = TryGetUniqueValue(profile.Configuration, entity, "entity-width-pixels", out var widthText);
            var hasHeight = TryGetUniqueValue(profile.Configuration, entity, "entity-height-pixels", out var heightText);
            if (hasRadius && (hasWidth || hasHeight))
            {
                error = $"Entity '{entity}' declares both circular and rectangular geometry.";
                return false;
            }

            var entityColor = ResolveColor(profile.Relations, entity, out error);
            if (entityColor is null)
            {
                return false;
            }

            var anchors = profile.Relations
                .Where(assertion => assertion.Subject == entity && assertion.Relation == "entity-position-measured-from")
                .Select(assertion => assertion.Object)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var expectedAnchor = hasRadius ? "center-point" : "top-left-corner";
            if (anchors.Length != 1 || anchors[0] != expectedAnchor)
            {
                error = $"Drawable entity '{entity}' must have one '{expectedAnchor}' position anchor.";
                return false;
            }

            if (!TryAddNumericParameter(profile.Configuration, entity, "entity-x-position-pixels", parameters,
                    out var x, out error) ||
                !TryAddNumericParameter(profile.Configuration, entity, "entity-y-position-pixels", parameters,
                    out var y, out error))
            {
                return false;
            }

            if (hasRadius)
            {
                if (!TryParseNonNegative(radiusText, out _))
                {
                    error = $"Entity '{entity}' has an unsupported radius.";
                    return false;
                }

                var radius = AddNumericParameter(entity, "entity-radius-pixels", parameters);
                body.Add(ApiCall(circleDrawContract,
                    new SemanticNameExpression("screen"),
                    entityColor,
                    new SemanticListLiteralExpression([x, y]),
                    radius));
            }
            else
            {
                if (!hasWidth || !hasHeight ||
                    !TryParseNonNegative(widthText, out _) || !TryParseNonNegative(heightText, out _))
                {
                    error = $"Rectangular entity '{entity}' requires numeric width and height values.";
                    return false;
                }

                var width = AddNumericParameter(entity, "entity-width-pixels", parameters);
                var height = AddNumericParameter(entity, "entity-height-pixels", parameters);
                body.Add(ApiCall(rectangleDrawContract,
                    new SemanticNameExpression("screen"),
                    entityColor,
                    new SemanticListLiteralExpression([x, y, width, height])));
            }

            drawnEntities++;
        }

        if (drawnEntities == 0)
        {
            error = "The game profile has no supported drawable entities.";
            return false;
        }

        body.Add(ApiCall(presentSurfaceContract));
        renderFunction = new FunctionRequirement(
            "render_game_state",
            parameters.Values.OrderBy(parameter => parameter.Name, StringComparer.Ordinal).ToImmutableArray(),
            ReturnKind: null,
            body.ToImmutable());
        return true;
    }

    private static CallRequirement ApiCall(string contract, params SemanticExpression[] arguments) =>
        new("invoke", arguments.ToImmutableArray()) { ApiContract = contract };

    private static bool TryAddNumericParameter(
        ImmutableArray<SemanticDataAssertion> configuration,
        string entity,
        string property,
        Dictionary<string, FunctionParameter> parameters,
        out SemanticExpression expression,
        out string? error)
    {
        if (!TryGetUniqueValue(configuration, entity, property, out var value) || !TryParseNonNegative(value, out _))
        {
            expression = new SemanticBooleanExpression(false);
            error = $"Drawable entity '{entity}' requires a numeric '{property}' value.";
            return false;
        }

        expression = AddNumericParameter(entity, property, parameters);
        error = null;
        return true;
    }

    private static SemanticNameExpression AddNumericParameter(
        string entity,
        string property,
        Dictionary<string, FunctionParameter> parameters)
    {
        var name = SemanticGameRequirementProjector.CreateIdentifier(entity + "_" + property);
        parameters[name] = new FunctionParameter(name, SemanticValueKind.Number);
        return new SemanticNameExpression(name);
    }

    private static bool TryGetUniqueValue(
        ImmutableArray<SemanticDataAssertion> configuration,
        string subject,
        string property,
        out string value)
    {
        var values = configuration.Where(assertion => assertion.Subject == subject && assertion.Property == property)
            .Select(assertion => assertion.Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        value = values.Length == 1 ? values[0] : string.Empty;
        return values.Length == 1;
    }

    private static bool TryParseNonNegative(string value, out decimal number) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out number) && number >= 0;

    private static SemanticExpression? ResolveColor(
        ImmutableArray<SemanticRelationAssertion> relations,
        string entity,
        out string? error)
    {
        var color = relations
            .Where(assertion => assertion.Subject == entity && assertion.Relation == "entity-has-display-color")
            .Select(assertion => assertion.Object)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (color.Length != 1)
        {
            error = "Each drawable entity type must declare exactly one display color.";
            return null;
        }

        error = null;
        return new SemanticTextExpression(color[0]);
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
}
