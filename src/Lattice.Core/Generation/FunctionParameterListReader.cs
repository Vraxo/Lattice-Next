using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class FunctionParameterListReader
{
    /// <summary>
    /// Reads the parameter list of every declared function. A declaration group carries one captured
    /// parameter list per function, and each captured list names its parameters in call order.
    /// </summary>
    internal static ImmutableArray<ImmutableArray<FunctionParameter>>? GetParameterLists(
        SequenceSemanticFact declaration,
        int count,
        out string? error)
    {
        error = null;
        ImmutableArray<string> declared;
        if (declaration.Collections.TryGetValue(FunctionFactIds.FunctionParametersValueId, out var collection))
        {
            declared = collection;
        }
        else if (declaration.Values.TryGetValue(FunctionFactIds.FunctionParametersValueId, out var single))
        {
            declared = [single];
        }
        else
        {
            error = "A generic function requirement requires declared parameters.";
            return null;
        }

        if (declared.IsDefault || declared.Length == 0)
        {
            error = "A generic function requirement requires declared parameters.";
            return null;
        }

        if (count == 1)
        {
            // A single declaration captures one entry per spoken parameter, so every entry names a parameter.
            var names = declared
                .SelectMany(entry => entry.Split(
                    ',',
                    StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                .ToImmutableArray();
            if (names.IsDefaultOrEmpty || names.Any(string.IsNullOrWhiteSpace))
            {
                error = "A generic function requirement requires named parameters.";
                return null;
            }

            return [names.Select(name => new FunctionParameter(name, null)).ToImmutableArray()];
        }

        if (declared.Length != count)
        {
            error = "A generic function requirement requires one parameter list per declared function.";
            return null;
        }

        var lists = ImmutableArray.CreateBuilder<ImmutableArray<FunctionParameter>>();
        foreach (var entry in declared)
        {
            var parameterNames = entry.Split(
                ',',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parameterNames.Length == 0)
            {
                error = "A generic function requirement requires named parameters.";
                return null;
            }

            lists.Add(parameterNames
                .Select(name => new FunctionParameter(name, null))
                .ToImmutableArray());
        }

        return lists.ToImmutable();
    }
}
