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
        if (profile.Configuration.IsDefaultOrEmpty && profile.Relations.IsDefaultOrEmpty)
        {
            error = "A game profile must contain relationship or configuration facts.";
            return false;
        }

        var requirements = ImmutableArray.CreateBuilder<ProgramRequirement>();
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        var relationFacts = profile.Relations
            .DistinctBy(assertion => (assertion.Subject, assertion.Relation, assertion.Object))
            .OrderBy(assertion => assertion.Subject, StringComparer.Ordinal)
            .ThenBy(assertion => assertion.Relation, StringComparer.Ordinal)
            .ThenBy(assertion => assertion.Object, StringComparer.Ordinal)
            .ToArray();
        foreach (var (chunk, index) in relationFacts.Chunk(64).Select((chunk, index) => (chunk, index)))
        {
            var variable = CreateIdentifier(profile.Game.Id + "_relationships_" + index.ToString(CultureInfo.InvariantCulture));
            if (!identifiers.Add(variable))
            {
                error = $"The game profile maps more than one value to '{variable}'.";
                return false;
            }

            var members = chunk.Select(assertion => (SemanticExpression)new SemanticRecordLiteralExpression(
            [
                new SemanticRecordEntry("subject", new SemanticTextExpression(assertion.Subject)),
                new SemanticRecordEntry("relation", new SemanticTextExpression(assertion.Relation)),
                new SemanticRecordEntry("object", new SemanticTextExpression(assertion.Object))
            ])).ToImmutableArray();
            requirements.Add(new AssignmentRequirement(variable, new SemanticListLiteralExpression(members)));
        }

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
            error = "The profile contains no relationships or configuration values that project to program requirements.";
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
