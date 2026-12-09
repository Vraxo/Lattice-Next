using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Core.Tools;

namespace Lattice.Core.Intelligence;

/// <summary>Binds the arguments one matched intent declares from its constants, slots, and the previous observation.</summary>
internal static class ToolArgumentBinder
{
    internal static bool TryBind(
        MatchedToolIntent matched,
        ToolObservation? previous,
        out Dictionary<string, object?> arguments)
    {
        arguments = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var pair in matched.Definition.Arguments)
        {
            var binding = pair.Value;

            if (binding.Reference is null)
            {
                if (binding.Constant is not { } constant ||
                    !TryGetConstant(constant, out var constantValue))
                {
                    return false;
                }

                arguments.Add(pair.Key, constantValue);
                continue;
            }

            if (binding.Reference == "previous" ||
                binding.Reference.StartsWith("previous.", StringComparison.Ordinal))
            {
                if (!ToolObservationReference.TryResolve(previous, binding.Reference, out var previousValue))
                {
                    return false;
                }

                arguments.Add(pair.Key, previousValue);
                continue;
            }

            if (!matched.Slots.TryGetValue(binding.Reference, out var slotValue))
            {
                return false;
            }

            arguments.Add(pair.Key, slotValue);
        }

        return true;
    }

    private static bool TryGetConstant(JsonElement value, out object? result)
    {
        result = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };

        return result is not null;
    }
}
