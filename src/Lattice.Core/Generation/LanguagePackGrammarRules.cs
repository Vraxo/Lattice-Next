using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Checks a pack's grammar productions, bindings, operations, and escape rules against each other.</summary>
internal static class LanguagePackGrammarRules
{
    /// <summary>Validates the grammar sections and reports the first inconsistency it finds.</summary>
    internal static bool TryValidate(
        GenerationLanguagePack pack,
        out string? error)
    {
        error = null;

        var productions = new Dictionary<string, GenerationProduction>(StringComparer.Ordinal);
        foreach (var production in pack.Productions)
        {
            if (production is null ||
                !LanguagePackIdentifierRules.IsIdentifier(production.Head) ||
                production.Symbols.IsDefaultOrEmpty ||
                production.Symbols.Length > 64 ||
                !productions.TryAdd(production.Head, production))
            {
                error = "Every grammar production requires a unique head and a non-empty symbol sequence.";
                    return false;
            }

            foreach (var symbol in production.Symbols)
            {
                if (symbol is null ||
                    symbol.Kind is not ("terminal" or "nonterminal" or "binding") ||
                    string.IsNullOrEmpty(symbol.Value) ||
                    symbol.Value.Length > 2048)
                {
                    error = "A grammar symbol has an unsupported kind or invalid value.";
                            return false;
                }
            }
        }

        if (!productions.ContainsKey(pack.StartSymbol))
        {
            error = "The grammar start symbol has no production.";
            return false;
        }

        var bindings = new Dictionary<string, GenerationBinding>(StringComparer.Ordinal);
        foreach (var binding in pack.Bindings)
        {
            if (binding is null ||
                !LanguagePackIdentifierRules.IsIdentifier(binding.Name) ||
                binding.Source is not ("selected-operation" or "goal-argument" or "goal-binding" or "goal-collection") ||
                binding.Encoding is not ("none" or "string-literal" or "collection-literal") ||
                ((binding.Source == "goal-binding" || binding.Source == "goal-collection") &&
                    !LanguagePackIdentifierRules.IsIdentifier(binding.Key)) ||
                (binding.Source != "goal-binding" && binding.Source != "goal-collection" &&
                    binding.Key is not null) ||
                (binding.Source == "goal-collection" && binding.Encoding != "collection-literal") ||
                (binding.Encoding == "collection-literal" && binding.Source != "goal-collection") ||
                !bindings.TryAdd(binding.Name, binding))
            {
                error = "Every generation binding requires a unique name and a supported source and encoding.";
                    return false;
            }

            if (binding.Encoding == "string-literal" && binding.Source is not ("goal-argument" or "goal-binding"))
            {
                error = "String-literal encoding can only be applied to a semantic goal argument or named goal binding.";
                    return false;
            }
        }

        if (bindings.Values.Any(binding => binding.Encoding == "collection-literal") &&
            pack.CollectionLiteralFormat is null)
        {
            error = "A collection-literal binding requires a declarative collection format in the language pack.";
            return false;
        }

        foreach (var symbol in pack.Productions.SelectMany(production => production.Symbols))
        {
            if ((symbol.Kind == "nonterminal" && !productions.ContainsKey(symbol.Value)) ||
                (symbol.Kind == "binding" && !bindings.ContainsKey(symbol.Value)))
            {
                error = "The grammar references an undefined nonterminal or binding.";
                    return false;
            }
        }

        var grammarBindings = pack.Productions
            .SelectMany(production => production.Symbols)
            .Where(symbol => symbol.Kind == "binding")
            .Select(symbol => symbol.Value)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal);
        if (!grammarBindings.SequenceEqual(bindings.Keys.OrderBy(name => name, StringComparer.Ordinal)))
        {
            error = "Every declared generation binding must be used by the grammar, and every grammar binding must be declared.";
            return false;
        }

        var operationIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var operation in pack.Operations)
        {
            if (operation is null ||
                !LanguagePackIdentifierRules.IsIdentifier(operation.Id) ||
                string.IsNullOrWhiteSpace(operation.Symbol) ||
                operation.Symbol.Length > 128 ||
                !LanguagePackIdentifierRules.IsIdentifier(operation.Effect) ||
                !LanguagePackIdentifierRules.IsIdentifier(operation.ArgumentKind) ||
                operation.Prerequisites.IsDefault ||
                operation.Prerequisites.Any(prerequisite => !LanguagePackIdentifierRules.IsCapabilityIdentifier(prerequisite)) ||
                (operation.StartSymbol is not null &&
                    (!LanguagePackIdentifierRules.IsIdentifier(operation.StartSymbol) || !productions.ContainsKey(operation.StartSymbol))) ||
                (operation.MatchesArgumentValue is { } matchesArgumentValue &&
                    (string.IsNullOrWhiteSpace(matchesArgumentValue) ||
                     matchesArgumentValue.Length > 64)) ||
                !operationIds.Add(operation.Id))
            {
                error = "Every generation operation requires a unique identifier, symbol, effect, argument kind, and valid prerequisite list.";
                    return false;
            }
        }

        var escapeCharacters = new HashSet<string>(StringComparer.Ordinal);
        foreach (var escape in pack.StringLiteralFormat.Escapes)
        {
            if (escape is null ||
                escape.Character is null ||
                escape.Character.Length != 1 ||
                escape.Replacement is null ||
                !escapeCharacters.Add(escape.Character))
            {
                error = "String-literal escape rules must map unique single characters to replacement text.";
                return false;
            }
        }

        return true;
    }
}
