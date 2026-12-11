using Lattice.Core.Generation;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>
/// Maps the game profile's declared controls onto the Pygame key contracts the adapter exposes. This is
/// adapter knowledge: the profile itself stays language and library neutral.
/// </summary>
internal static class PygameControlBindings
{
    internal static bool TryCreatePygameBindings(
        SemanticGameProfile profile,
        out IReadOnlyDictionary<string, SemanticExpression> inputBindings,
        out SemanticGameGraphicsApiContracts graphics,
        out string? error)
    {
        var resolvedBindings = new Dictionary<string, SemanticExpression>(StringComparer.Ordinal);
        inputBindings = resolvedBindings;
        graphics = new SemanticGameGraphicsApiContracts(
            "pygame-draw-rectangle", "pygame-draw-circle", "pygame-surface-fill", "pygame-present");
        error = null;

        foreach (var input in profile.Relations
                     .Where(assertion => assertion.Relation == "control-activated-by")
                     .Select(assertion => assertion.Object)
                     .Distinct(StringComparer.Ordinal))
        {
            var keyToken = input.EndsWith("-key", StringComparison.Ordinal)
                ? input[..^"-key".Length]
                : string.Empty;
            keyToken = keyToken switch
            {
                "up-arrow" => "up",
                "down-arrow" => "down",
                "left-arrow" => "left",
                "right-arrow" => "right",
                _ => keyToken
            };
            var keyContract = "pygame-key-" + keyToken;
            if (keyToken.Length == 0)
            {
                error = $"The Pygame adapter cannot bind the declared control input '{input}'.";
                return false;
            }

            resolvedBindings[input] = new SemanticApiExpression(keyContract);
        }

        if (resolvedBindings.Count == 0)
        {
            error = "The game profile does not declare any input controls.";
            return false;
        }

        return true;
    }
}
