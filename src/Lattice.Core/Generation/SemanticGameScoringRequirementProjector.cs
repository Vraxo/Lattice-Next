using System.Collections.Immutable;
using System.Globalization;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects typed scoring facts into conditional, language-neutral score updates on an existing game-state
/// function. Trigger detection is supplied as Boolean interaction parameters; scoring quantities and targets
/// are read from semantic facts, not game-name branches.
/// </summary>
public static class SemanticGameScoringRequirementProjector
{
    public static bool TryAddToUpdateFunction(
        SemanticGameProfile profile,
        FunctionRequirement updateFunction,
        out FunctionRequirement? projectedFunction,
        out string? error) =>
        TryAddToUpdateFunction(profile, updateFunction, null, out projectedFunction, out error);

    public static bool TryAddToUpdateFunction(
        SemanticGameProfile profile,
        FunctionRequirement updateFunction,
        IReadOnlyDictionary<string, string>? configurationOverrides,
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

        var parameters = updateFunction.Parameters.ToDictionary(parameter => parameter.Name, StringComparer.Ordinal);
        var fields = returnState.Entries.ToDictionary(entry => entry.Name, entry => entry.Value, StringComparer.Ordinal);
        var body = updateFunction.Body.Take(updateFunction.Body.Length - 1).ToImmutableArray().ToBuilder();
        var scoringRules = profile.Relations
            .Where(assertion => assertion.Relation == "instance-of" && assertion.Object == "scoring-rule")
            .Select(assertion => assertion.Subject)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(rule => rule, StringComparer.Ordinal)
            .ToArray();

        foreach (var rule in scoringRules)
        {
            var scores = GetObjects(profile.Relations, rule, "scoring-rule-updates-score");
            var interactions = GetObjects(profile.Relations, rule, "game-rule-triggered-by");
            var points = profile.Configuration
                .Where(assertion => assertion.Subject == rule && assertion.Property == "points-awarded-value")
                .Select(assertion => assertion.Value)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var pointsValueText = configurationOverrides is not null &&
                (configurationOverrides.TryGetValue(
                     SemanticGameConfigurationOverrideResolver.CreateSubjectPropertyKey(rule, "points-awarded-value"),
                     out var requestedPoints) ||
                 configurationOverrides.TryGetValue("points-awarded-value", out requestedPoints))
                    ? requestedPoints
                    : points.Length == 1 ? points[0] : null;
            if (scores.Length == 0 || interactions.Length == 0 || points.Length != 1 ||
                pointsValueText is null ||
                !decimal.TryParse(pointsValueText, NumberStyles.Number, CultureInfo.InvariantCulture, out var pointsValue) ||
                pointsValue < 0)
            {
                error = $"Scoring rule '{rule}' requires score targets, triggers, and one non-negative point value.";
                return false;
            }

            var pointExpression = new SemanticNumberExpression(pointsValue.ToString(CultureInfo.InvariantCulture));
            foreach (var score in scores)
            {
                var scoreValue = profile.Configuration.FirstOrDefault(assertion =>
                    assertion.Subject == score && assertion.Property == "current-score-value");
                if (scoreValue is null ||
                    !decimal.TryParse(scoreValue.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
                {
                    error = $"Score '{score}' has no numeric current value.";
                    return false;
                }

                var variable = SemanticGameRequirementProjector.CreateIdentifier(score + "_current-score-value");
                if (!fields.ContainsKey(variable))
                {
                    fields[variable] = new SemanticNameExpression(variable);
                    parameters[variable] = new FunctionParameter(variable, SemanticValueKind.Number);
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
                    body.Add(new ConditionalRequirement(
                        new SemanticNameExpression(flag),
                        [new AugmentedAssignmentRequirement(
                            new SemanticNameExpression(variable),
                            SemanticExpressionOperator.Add,
                            pointExpression)],
                        ImmutableArray<ProgramRequirement>.Empty));
                }
            }
        }

        if (scoringRules.Length > 0 && body.Count == updateFunction.Body.Length - 1)
        {
            error = "The profile declares scoring rules but none could be projected.";
            return false;
        }

        body.Add(new ReturnRequirement(new SemanticRecordLiteralExpression(fields
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new SemanticRecordEntry(pair.Key, pair.Value))
            .ToImmutableArray())));
        projectedFunction = updateFunction with
        {
            Parameters = parameters.Values
                .OrderBy(parameter => parameter.Name, StringComparer.Ordinal)
                .ToImmutableArray(),
            Body = body.ToImmutable()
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
