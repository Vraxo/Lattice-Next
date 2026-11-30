using System.Collections.Immutable;
using System.Globalization;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects one unambiguous semantic winning condition and its termination relationship into a generic
/// Boolean game-loop predicate. The target score comes from profile configuration or an explicit override.
/// </summary>
public static class SemanticGameWinningRequirementProjector
{
    public static bool TryCreateGameActiveFunction(
        SemanticGameProfile profile,
        IReadOnlyDictionary<string, string>? configurationOverrides,
        out FunctionRequirement? function,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        function = null;
        error = null;

        var winningConditions = profile.Relations
            .Where(assertion => assertion.Subject == profile.Game.Id &&
                assertion.Relation == "game-has-winning-condition")
            .Select(assertion => assertion.Object)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (winningConditions.Length != 1)
        {
            error = "The profile must declare exactly one unambiguous winning condition.";
            return false;
        }

        var terminationConditions = profile.Relations
            .Where(assertion => assertion.Subject == profile.Game.Id &&
                assertion.Relation == "game-has-termination-condition")
            .Select(assertion => assertion.Object)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (terminationConditions.Length == 0 ||
            !terminationConditions.Any(condition => profile.Relations.Any(assertion =>
                assertion.Subject == condition && assertion.Relation == "termination-condition-stops-game" &&
                assertion.Object == profile.Game.Id)))
        {
            error = "The winning condition has no declared game termination relationship.";
            return false;
        }

        var scores = profile.Relations
            .Where(assertion => assertion.Subject == winningConditions[0] &&
                assertion.Relation == "winning-condition-targets-score")
            .Select(assertion => assertion.Object)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(score => score, StringComparer.Ordinal)
            .ToArray();
        if (scores.Length == 0)
        {
            error = "The winning condition does not identify a target score.";
            return false;
        }

        var parameters = ImmutableArray.CreateBuilder<FunctionParameter>();
        SemanticExpression? activeCondition = null;
        foreach (var score in scores)
        {
            if (!TryReadValue(profile.Configuration, score, "current-score-value", null,
                    out _, out error) ||
                !TryReadValue(profile.Configuration, score, "winning-score-value", configurationOverrides,
                    out _, out error))
            {
                return false;
            }

            var currentName = SemanticGameRequirementProjector.CreateIdentifier(score + "_current-score-value");
            var targetName = SemanticGameRequirementProjector.CreateIdentifier(score + "_winning-score-value");
            parameters.Add(new FunctionParameter(currentName, SemanticValueKind.Number));
            parameters.Add(new FunctionParameter(targetName, SemanticValueKind.Number));

            var remainsBelowTarget = new SemanticBinaryExpression(
                SemanticExpressionOperator.LessThan,
                new SemanticNameExpression(currentName),
                new SemanticNameExpression(targetName));
            activeCondition = activeCondition is null
                ? remainsBelowTarget
                : new SemanticBinaryExpression(
                    SemanticExpressionOperator.And,
                    activeCondition,
                    remainsBelowTarget);
        }

        function = new FunctionRequirement(
            "is_game_active",
            parameters.DistinctBy(parameter => parameter.Name)
                .OrderBy(parameter => parameter.Name, StringComparer.Ordinal)
                .ToImmutableArray(),
            SemanticValueKind.Boolean,
            [new ReturnRequirement(activeCondition!)]);
        return true;
    }

    private static bool TryReadValue(
        ImmutableArray<SemanticDataAssertion> configuration,
        string subject,
        string property,
        IReadOnlyDictionary<string, string>? overrides,
        out decimal number,
        out string? error)
    {
        error = null;
        number = 0;
        var values = configuration
            .Where(assertion => assertion.Subject == subject && assertion.Property == property)
            .Select(assertion => assertion.Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (values.Length != 1)
        {
            error = $"Score '{subject}' must declare exactly one '{property}' value.";
            return false;
        }

        var value = values[0];
        if (property == "winning-score-value" && overrides is not null &&
            (overrides.TryGetValue(
                 SemanticGameConfigurationOverrideResolver.CreateSubjectPropertyKey(subject, property),
                 out var requestedValue) ||
             overrides.TryGetValue(property, out requestedValue)))
        {
            value = requestedValue;
        }

        if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out number))
        {
            error = $"The '{property}' value for score '{subject}' is not a supported number.";
            return false;
        }

        return true;
    }
}
