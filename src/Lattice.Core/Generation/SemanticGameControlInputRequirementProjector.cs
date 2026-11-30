using System.Collections.Immutable;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects game control relationships into a control-state reader. Key expressions are supplied by the
/// selected language/API knowledge; the game ontology itself remains independent of keyboard libraries.
/// </summary>
public static class SemanticGameControlInputRequirementProjector
{
    public static bool TryCreate(
        SemanticGameProfile profile,
        IReadOnlyDictionary<string, SemanticExpression> inputBindings,
        out FunctionRequirement? reader,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(inputBindings);
        reader = null;
        error = null;

        var inputs = profile.Relations
            .Where(assertion => assertion.Relation == "control-activated-by")
            .Select(assertion => assertion.Object)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(input => input, StringComparer.Ordinal)
            .ToArray();
        if (inputs.Length == 0)
        {
            error = "The game profile does not declare any activated control inputs.";
            return false;
        }

        var missing = inputs.Where(input => !inputBindings.ContainsKey(input)).ToArray();
        if (missing.Length > 0)
        {
            error = $"No selected-language input binding is available for '{string.Join("', '", missing)}'.";
            return false;
        }

        var extra = inputBindings.Keys.Where(input => !inputs.Contains(input, StringComparer.Ordinal)).ToArray();
        if (extra.Length > 0)
        {
            error = $"The input bindings include undeclared controls: '{string.Join("', '", extra)}'.";
            return false;
        }

        var entries = ImmutableArray.CreateBuilder<SemanticRecordEntry>(inputs.Length);
        foreach (var input in inputs)
        {
            var expression = inputBindings[input];
            if (!SemanticExpressionAnalysis.IsValid(expression))
            {
                error = $"The selected-language binding for '{input}' is not a valid semantic expression.";
                return false;
            }

            entries.Add(new SemanticRecordEntry(
                SemanticGameRequirementProjector.CreateIdentifier(input + "_pressed"),
                new SemanticSubscriptExpression(new SemanticNameExpression("game_input_state"), expression)));
        }

        reader = new FunctionRequirement(
            "read_game_controls",
            [new FunctionParameter("game_input_state", null)],
            ReturnKind: null,
            [new ReturnRequirement(new SemanticRecordLiteralExpression(entries.ToImmutable()))]);
        return true;
    }
}
