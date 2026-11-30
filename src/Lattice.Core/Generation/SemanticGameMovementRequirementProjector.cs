using System.Collections.Immutable;
using System.Globalization;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Generation;

/// <summary>
/// Turns typed movement facts into a reusable language-neutral state-update function. Axis orientation,
/// direction, speed, entity state, and controls all come from the semantic profile; this projector has no
/// game-name or target-library dispatch.
/// </summary>
public static class SemanticGameMovementRequirementProjector
{
    public static bool TryCreate(
        SemanticGameProfile profile,
        out ImmutableArray<AssignmentRequirement> initialValues,
        out FunctionRequirement? updateFunction,
        out string? error) =>
        TryCreate(profile, null, out initialValues, out updateFunction, out error);

    public static bool TryCreate(
        SemanticGameProfile profile,
        IReadOnlyDictionary<string, string>? configurationOverrides,
        out ImmutableArray<AssignmentRequirement> initialValues,
        out FunctionRequirement? updateFunction,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        initialValues = ImmutableArray<AssignmentRequirement>.Empty;
        updateFunction = null;
        error = null;

        var movementRules = profile.Relations
            .Where(assertion => assertion.Relation == "instance-of" && assertion.Object == "movement-rule")
            .Select(assertion => assertion.Subject)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(rule => rule, StringComparer.Ordinal)
            .ToArray();
        if (movementRules.Length == 0)
        {
            error = "The game profile does not declare any movement rules.";
            return false;
        }

        var parameters = new Dictionary<string, SemanticValueKind>(StringComparer.Ordinal);
        var body = ImmutableArray.CreateBuilder<ProgramRequirement>();
        var initial = ImmutableArray.CreateBuilder<AssignmentRequirement>();
        var velocityInitialValues = new Dictionary<string, string>(StringComparer.Ordinal);
        var returnedValues = new SortedDictionary<string, SemanticExpression>(StringComparer.Ordinal);

        foreach (var rule in movementRules)
        {
            if (!TryGetSingleObject(profile.Relations, rule, "movement-applies-to", out var entity, out error) ||
                !TryGetSingleObject(profile.Relations, rule, "movement-rule-uses-axis", out var axis, out error) ||
                !TryGetSingleObject(profile.Relations, rule, "movement-rule-has-direction", out var direction, out error))
            {
                error ??= $"Movement rule '{rule}' requires one entity, axis, and direction.";
                return false;
            }

            var coordinateProperty = axis switch
            {
                "x-axis" => "entity-x-position-pixels",
                "y-axis" => "entity-y-position-pixels",
                _ => null
            };
            if (coordinateProperty is null)
            {
                error = $"Movement rule '{rule}' uses an unsupported coordinate axis '{axis}'.";
                return false;
            }

            var coordinateAssertion = profile.Configuration.FirstOrDefault(assertion =>
                assertion.Subject == entity && assertion.Property == coordinateProperty);
            if (coordinateAssertion is null ||
                !decimal.TryParse(coordinateAssertion.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            {
                error = $"Movement rule '{rule}' has no numeric initial position for '{entity}' on '{axis}'.";
                return false;
            }

            var speedAssertion = profile.Configuration.FirstOrDefault(assertion =>
                assertion.Subject == rule && assertion.Property == "movement-speed-per-frame");
            var speedValue = configurationOverrides is not null &&
                (configurationOverrides.TryGetValue(
                     SemanticGameConfigurationOverrideResolver.CreateSubjectPropertyKey(rule, "movement-speed-per-frame"),
                     out var requestedSpeed) ||
                 configurationOverrides.TryGetValue("movement-speed-per-frame", out requestedSpeed))
                    ? requestedSpeed
                    : speedAssertion?.Value;
            if (speedValue is null ||
                !decimal.TryParse(speedValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var speed) ||
                speed < 0)
            {
                error = $"Movement rule '{rule}' has no non-negative numeric speed.";
                return false;
            }

            var positiveDirection = profile.Relations
                .Where(assertion => assertion.Subject == axis &&
                    assertion.Relation == "coordinate-axis-has-positive-direction")
                .Select(assertion => assertion.Object)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            if (positiveDirection.Length != 1)
            {
                error = $"Coordinate axis '{axis}' must declare exactly one positive direction.";
                return false;
            }

            var movesPositive = direction == positiveDirection[0];
            if (!movesPositive)
            {
                var opposites = profile.Relations
                    .Where(assertion => assertion.Subject == positiveDirection[0] &&
                        assertion.Relation == "movement-direction-opposite")
                    .Select(assertion => assertion.Object)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                if (opposites.Length != 1 || direction != opposites[0])
                {
                    error = $"Direction '{direction}' is not resolved relative to the positive direction of '{axis}'.";
                    return false;
                }
            }

            var coordinateName = SemanticGameRequirementProjector.CreateIdentifier(entity + "_" + coordinateProperty);
            parameters[coordinateName] = SemanticValueKind.Number;
            returnedValues[coordinateName] = new SemanticNameExpression(coordinateName);

            var controls = profile.Relations
                .Where(assertion => assertion.Relation == "control-enables-movement" && assertion.Object == rule)
                .Select(assertion => assertion.Subject)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(control => control, StringComparer.Ordinal)
                .ToArray();

            SemanticExpression movementAmount;
            SemanticExpressionOperator movementOperator;
            if (controls.Length == 0 && HasReversalFor(profile.Relations, entity, axis))
            {
                var velocityName = SemanticGameRequirementProjector.CreateIdentifier(entity + "_" + axis + "_velocity_per_frame");
                var signedSpeed = movesPositive ? speed : -speed;
                if (velocityInitialValues.TryGetValue(velocityName, out var existingSpeed) &&
                    existingSpeed != signedSpeed.ToString(CultureInfo.InvariantCulture))
                {
                    error = $"The profile gives conflicting initial velocities for '{velocityName}'.";
                    return false;
                }

                velocityInitialValues[velocityName] = signedSpeed.ToString(CultureInfo.InvariantCulture);
                parameters[velocityName] = SemanticValueKind.Number;
                returnedValues[velocityName] = new SemanticNameExpression(velocityName);
                movementAmount = new SemanticNameExpression(velocityName);
                movementOperator = SemanticExpressionOperator.Add;
            }
            else
            {
                movementAmount = new SemanticNumberExpression(speed.ToString(CultureInfo.InvariantCulture));
                movementOperator = movesPositive
                    ? SemanticExpressionOperator.Add
                    : SemanticExpressionOperator.Subtract;
            }

            var update = new AugmentedAssignmentRequirement(
                new SemanticNameExpression(coordinateName), movementOperator, movementAmount);
            if (controls.Length == 0)
            {
                body.Add(update);
                continue;
            }

            foreach (var control in controls)
            {
                if (!TryGetSingleObject(profile.Relations, control, "control-activated-by", out var input, out error))
                {
                    error ??= $"Control '{control}' has no unique input binding.";
                    return false;
                }

                var inputParameter = SemanticGameRequirementProjector.CreateIdentifier(input + "_pressed");
                parameters[inputParameter] = SemanticValueKind.Boolean;
                body.Add(new ConditionalRequirement(
                    new SemanticNameExpression(inputParameter),
                    [update],
                    ImmutableArray<ProgramRequirement>.Empty));
            }
        }

        foreach (var (variable, value) in velocityInitialValues.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var number = decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture);
            var magnitude = new SemanticNumberExpression(decimal.Abs(number).ToString(CultureInfo.InvariantCulture));
            SemanticExpression expression = number < 0
                ? new SemanticUnaryExpression(SemanticExpressionOperator.Negative, magnitude)
                : magnitude;
            initial.Add(new AssignmentRequirement(variable, expression));
        }

        var result = new SemanticRecordLiteralExpression(returnedValues
            .Select(pair => new SemanticRecordEntry(pair.Key, pair.Value))
            .ToImmutableArray());
        body.Add(new ReturnRequirement(result));
        updateFunction = new FunctionRequirement(
            "advance_game_state",
            parameters.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new FunctionParameter(pair.Key, pair.Value))
                .ToImmutableArray(),
            ReturnKind: null,
            body.ToImmutable());
        initialValues = initial.ToImmutable();
        return true;
    }

    private static bool TryGetSingleObject(
        ImmutableArray<SemanticRelationAssertion> relations,
        string subject,
        string relation,
        out string value,
        out string? error)
    {
        var values = relations
            .Where(assertion => assertion.Subject == subject && assertion.Relation == relation)
            .Select(assertion => assertion.Object)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (values.Length == 1)
        {
            value = values[0];
            error = null;
            return true;
        }

        value = string.Empty;
        error = $"'{subject}' must have exactly one '{relation}' relationship.";
        return false;
    }

    private static bool HasReversalFor(
        ImmutableArray<SemanticRelationAssertion> relations,
        string entity,
        string axis)
    {
        var collisions = relations
            .Where(assertion => assertion.Relation == "collision-involves" && assertion.Object == entity)
            .Select(assertion => assertion.Subject)
            .ToHashSet(StringComparer.Ordinal);
        return relations.Any(assertion => collisions.Contains(assertion.Subject) &&
            assertion.Relation == "collision-rule-reverses-axis" && assertion.Object == axis);
    }
}
