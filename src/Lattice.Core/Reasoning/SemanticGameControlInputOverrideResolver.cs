using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace Lattice.Core.Reasoning;

/// <summary>
/// Resolves explicit control-to-input bindings using the control and input individuals already declared in a
/// game profile. It changes only request-scoped facts and never adds undeclared inputs or key semantics.
/// </summary>
public static class SemanticGameControlInputOverrideResolver
{
    public static bool TryApply(
        SemanticGameProfile profile,
        string? request,
        out SemanticGameProfile? resolvedProfile,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        resolvedProfile = profile;
        error = null;
        if (string.IsNullOrWhiteSpace(request))
        {
            return true;
        }

        var controls = profile.Relations
            .Where(assertion => assertion.Relation == "instance-of" && assertion.Object == "control")
            .Select(assertion => assertion.Subject)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var inputs = profile.Relations
            .Where(assertion => assertion.Relation == "instance-of" && assertion.Object == "control-input")
            .Select(assertion => assertion.Subject)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (controls.Length == 0 || inputs.Length == 0)
        {
            return true;
        }

        var overrides = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var control in controls)
        {
            var controlAliases = GetAliases(profile, control);
            if (controlAliases.Length == 0)
            {
                continue;
            }

            foreach (var input in inputs)
            {
                var inputAliases = GetAliases(profile, input);
                if (inputAliases.Length == 0)
                {
                    continue;
                }

                var controlPattern = string.Join("|", controlAliases.Select(ToPhrasePattern));
                var inputPattern = string.Join("|", inputAliases.Select(ToPhrasePattern));
                var pattern = $"(?<![\\p{{L}}\\p{{N}}_])(?:map|change|set|bind)?\\s*(?:the\\s+)?(?:{controlPattern})" +
                    $"\\s+(?:to|as|with|uses?|activated\\s+by|is\\s+activated\\s+by)\\s+(?:use\\s+)?(?:{inputPattern})" +
                    "(?![\\p{L}\\p{N}_])";
                if (!Regex.IsMatch(request, pattern,
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                {
                    continue;
                }

                if (overrides.TryGetValue(control, out var existing) && existing != input)
                {
                    error = $"The request gives conflicting input bindings for control '{control}'.";
                    return false;
                }

                overrides[control] = input;
            }
        }

        if (overrides.Count == 0)
        {
            return true;
        }

        var relations = profile.Relations
            .Where(assertion => !overrides.ContainsKey(assertion.Subject) || assertion.Relation != "control-activated-by")
            .ToImmutableArray()
            .ToBuilder();
        var source = new SemanticWorldModelSource("request-control-input-override");
        foreach (var (control, input) in overrides.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            relations.Add(new SemanticRelationAssertion(control, "control-activated-by", input, source));
        }

        resolvedProfile = profile with { Relations = relations.ToImmutable() };
        return true;
    }

    private static string[] GetAliases(SemanticGameProfile profile, string individual) =>
        profile.Lexemes
            .Where(lexeme => lexeme.Concept == individual)
            .Select(lexeme => lexeme.Form)
            .Append(individual.Replace('-', ' '))
            .Where(alias => !string.IsNullOrWhiteSpace(alias))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(alias => alias.Length)
            .ToArray();

    private static string ToPhrasePattern(string phrase) =>
        string.Join("[\\s-]+", phrase.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(Regex.Escape));
}
