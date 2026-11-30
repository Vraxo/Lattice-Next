using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects typed numeric configuration retrieved from any semantic game profile into ordinary program
/// assignments. Names are derived from the profile's individual and property IDs; no game identity, API,
/// language syntax, or stored implementation sequence is consulted.
/// </summary>
public static class SemanticGameRequirementProjector
{
    public static bool TryCreate(
        SemanticGameProfile profile,
        IReadOnlyDictionary<string, string>? overrides,
        out SemanticProgram? program,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        program = null;
        error = null;
        if (profile.Configuration.IsDefaultOrEmpty && profile.Relations.IsDefaultOrEmpty)
        {
            error = "A game profile must contain relationship or configuration facts.";
            return false;
        }

        var requirements = ImmutableArray.CreateBuilder<ProgramRequirement>();
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in profile.Relations
            .Where(assertion => assertion.Subject == profile.Game.Id &&
                assertion.Relation.StartsWith("game-has-", StringComparison.Ordinal))
            .GroupBy(assertion => assertion.Relation, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var variable = CreateIdentifier(profile.Game.Id + "_" + group.Key);
            if (!identifiers.Add(variable))
            {
                error = $"The game profile maps more than one relationship to '{variable}'.";
                return false;
            }

            var members = group.Select(assertion => (SemanticExpression)new SemanticTextExpression(assertion.Object))
                .ToImmutableArray();
            requirements.Add(new AssignmentRequirement(variable, new SemanticListLiteralExpression(members)));
        }

        var appliedOverrides = new HashSet<string>(StringComparer.Ordinal);
        foreach (var assertion in profile.Configuration)
        {
            var hasOverride = overrides is not null && overrides.TryGetValue(assertion.Property, out var requestedValue);
            var value = hasOverride ? requestedValue! : assertion.Value;
            if (hasOverride)
            {
                appliedOverrides.Add(assertion.Property);
            }
            if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
            {
                error = $"The game configuration value for '{assertion.Property}' is not a supported number.";
                return false;
            }

            var variable = CreateIdentifier(assertion.Subject + "_" + assertion.Property);
            if (!identifiers.Add(variable))
            {
                error = $"The game configuration maps more than one value to '{variable}'.";
                return false;
            }

            var magnitude = new SemanticNumberExpression(decimal.Abs(number).ToString(CultureInfo.InvariantCulture));
            SemanticExpression expression = number < 0
                ? new SemanticUnaryExpression(SemanticExpressionOperator.Negative, magnitude)
                : magnitude;
            requirements.Add(new AssignmentRequirement(variable, expression));
        }

        if (overrides is not null && overrides.Keys.Any(key => !appliedOverrides.Contains(key)))
        {
            error = "An explicit game configuration override did not match a declared profile property.";
            return false;
        }

        if (requirements.Count == 0)
        {
            error = "The profile contains no relationships or configuration values that project to program requirements.";
            return false;
        }

        program = new SemanticProgram(requirements.ToImmutable());
        return true;
    }

    private static string CreateIdentifier(string value)
    {
        var builder = new StringBuilder(value.Length);
        var underscorePending = false;
        foreach (var character in value)
        {
            if (char.IsAsciiLetterOrDigit(character))
            {
                if (underscorePending && builder.Length > 0)
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(character));
                underscorePending = false;
            }
            else
            {
                underscorePending = true;
            }
        }

        if (builder.Length == 0 || char.IsAsciiDigit(builder[0]))
        {
            builder.Insert(0, "value_");
        }

        return builder.ToString();
    }
}
