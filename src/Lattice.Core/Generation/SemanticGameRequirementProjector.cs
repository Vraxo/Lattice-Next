using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects every retrieved typed relationship and numeric configuration value from any semantic game profile
/// into ordinary program assignments. Names are derived from the profile's individual, relation, and property
/// IDs; no game identity, API, language syntax, or stored implementation sequence is consulted.
/// </summary>
public static class SemanticGameRequirementProjector
{
    /// <summary>
    /// Resolves explicit numeric property values from request wording, then projects the profile through the
    /// same language-neutral requirement path used by callers that already have semantic overrides.
    /// </summary>
    public static bool TryCreateFromRequest(
        SemanticGameProfile profile,
        string? request,
        out SemanticProgram? program,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        program = null;
        if (!SemanticGameConfigurationOverrideResolver.TryExtract(profile, request,
                out var overrides, out error))
        {
            return false;
        }

        return TryCreate(profile, overrides, out program, out error);
    }

    public static bool TryCreate(
        SemanticGameProfile profile,
        IReadOnlyDictionary<string, string>? overrides,
        out SemanticProgram? program,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        program = null;
        error = null;
        if (profile.Configuration.IsDefaultOrEmpty)
        {
            error = "A game profile must contain numeric configuration facts to initialize program state.";
            return false;
        }

        // Relationships are planning knowledge consumed by the game requirement projectors. They are not
        // runtime program data and must never be serialized into the generated source.
        var requirements = ImmutableArray.CreateBuilder<ProgramRequirement>();
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        var appliedOverrides = new HashSet<string>(StringComparer.Ordinal);
        foreach (var assertion in profile.Configuration)
        {
            var value = assertion.Value;
            if (overrides is not null &&
                (overrides.TryGetValue(SemanticGameConfigurationOverrideResolver.CreateSubjectPropertyKey(
                     assertion.Subject, assertion.Property), out var subjectValue) ||
                 overrides.TryGetValue(assertion.Property, out subjectValue)))
            {
                value = subjectValue;
                appliedOverrides.Add(SemanticGameConfigurationOverrideResolver.CreateSubjectPropertyKey(
                    assertion.Subject, assertion.Property));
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
            error = "The profile contains no numeric configuration values that project to program requirements.";
            return false;
        }

        program = new SemanticProgram(requirements.ToImmutable());
        return true;
    }

    internal static string CreateIdentifier(string value)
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
