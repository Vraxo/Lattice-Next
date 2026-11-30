using System.Collections.Immutable;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects collision rules into conditional velocity updates. The generic update function receives observed
/// interaction flags as Boolean parameters; a runtime-neutral geometry/event projector can supply those flags.
/// No game identity or library API is inspected here.
/// </summary>
public static class SemanticGameCollisionRequirementProjector
{
    public static bool TryAddToUpdateFunction(
        SemanticGameProfile profile,
        FunctionRequirement updateFunction,
        out FunctionRequirement? projectedFunction,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(updateFunction);
        projectedFunction = null;
        error = null;

        if (updateFunction.Body.IsDefaultOrEmpty || updateFunction.Body[^1] is not ReturnRequirement returned ||
            returned.Value is not SemanticRecordLiteralExpression returnState)
        {
            error = "The game update function must return its projected state as a record.";
            return false;
        }

        var movingAxes = profile.Relations
            .Where(assertion => assertion.Relation == "movement-applies-to")
            .SelectMany(movement => profile.Relations
                .Where(axis => axis.Subject == movement.Subject && axis.Relation == "movement-rule-uses-axis")
                .Select(axis => (Entity: movement.Object, Axis: axis.Object)))
            .Distinct()
            .ToHashSet();
        var velocityFields = new HashSet<string>(
            returnState.Entries.Select(entry => entry.Name), StringComparer.Ordinal);
        var parameters = updateFunction.Parameters.ToDictionary(parameter => parameter.Name, StringComparer.Ordinal);
        var collisionRequirements = ImmutableArray.CreateBuilder<ProgramRequirement>();
        var collisionRules = profile.Relations
            .Where(assertion => assertion.Relation == "instance-of" && assertion.Object == "collision-rule")
            .Select(assertion => assertion.Subject)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(rule => rule, StringComparer.Ordinal)
            .ToArray();

        foreach (var rule in collisionRules)
        {
            var axes = GetObjects(profile.Relations, rule, "collision-rule-reverses-axis");
            var entities = GetObjects(profile.Relations, rule, "collision-involves");
            var interactions = GetObjects(profile.Relations, rule, "game-rule-triggered-by");
            if (axes.Length == 0 || entities.Length == 0 || interactions.Length == 0)
            {
                error = $"Collision rule '{rule}' requires an axis, involved entity, and triggering interaction.";
                return false;
            }

            foreach (var entity in entities)
            {
                foreach (var axis in axes)
                {
                    if (!movingAxes.Contains((entity, axis)))
                    {
                        continue;
                    }

                    var velocity = SemanticGameRequirementProjector.CreateIdentifier(entity + "_" + axis + "_velocity_per_frame");
                    if (!velocityFields.Contains(velocity) ||
                        !parameters.TryGetValue(velocity, out var velocityParameter) ||
                        velocityParameter.Kind != SemanticValueKind.Number)
                    {
                        error = $"Collision rule '{rule}' reverses '{entity}' on '{axis}', but no matching velocity state exists.";
                        return false;
                    }

                    foreach (var interaction in interactions)
                    {
                        var flag = SemanticGameRequirementProjector.CreateIdentifier(interaction + "_occurred");
                        if (parameters.TryGetValue(flag, out var existingParameter) &&
                            existingParameter.Kind != SemanticValueKind.Boolean)
                        {
                            error = $"Interaction state '{flag}' must be Boolean.";
                            return false;
                        }

                        parameters[flag] = new FunctionParameter(flag, SemanticValueKind.Boolean);
                        collisionRequirements.Add(new ConditionalRequirement(
                            new SemanticNameExpression(flag),
                            [new AssignmentRequirement(velocity,
                                new SemanticUnaryExpression(
                                    SemanticExpressionOperator.Negative,
                                    new SemanticNameExpression(velocity)))],
                            ImmutableArray<ProgramRequirement>.Empty));
                    }
                }
            }
        }

        if (collisionRules.Length > 0 && collisionRequirements.Count == 0)
        {
            error = "The profile's collision rules do not affect any moving entity axis.";
            return false;
        }

        var body = updateFunction.Body.Take(updateFunction.Body.Length - 1).ToImmutableArray()
            .AddRange(collisionRequirements)
            .Add(returned);
        projectedFunction = updateFunction with
        {
            Parameters = parameters.Values
                .OrderBy(parameter => parameter.Name, StringComparer.Ordinal)
                .ToImmutableArray(),
            Body = body
        };
        return true;
    }

    private static string[] GetObjects(
        ImmutableArray<SemanticRelationAssertion> relations,
        string subject,
        string relation) => relations
        .Where(assertion => assertion.Subject == subject && assertion.Relation == relation)
        .Select(assertion => assertion.Object)
        .Distinct(StringComparer.Ordinal)
        .OrderBy(value => value, StringComparer.Ordinal)
        .ToArray();
}
