namespace Lattice.Core.Generation;

/// <summary>
/// Validates a generation request against its grammar before search runs: supported limits,
/// production shape, a production for the start symbol, no undefined nonterminals, and
/// initialized bindings. On success it returns the productions indexed by head for the search.
/// </summary>
internal static class SequenceGrammarValidator
{
    internal static bool TryValidateAndIndex(
        SequenceGrammar grammar,
        SequenceGenerationRequest request,
        out Dictionary<string, List<SequenceProduction>> productions,
        out string? error)
    {
        error = null;
        // Assigned up front so every rejection path leaves the out parameter valid; the caller
        // only reads the map when this returns true.
        productions = new Dictionary<string, List<SequenceProduction>>(StringComparer.Ordinal);

        if (grammar.Productions.IsDefaultOrEmpty ||
            string.IsNullOrWhiteSpace(request.StartSymbol) ||
            request.Bindings is null)
        {
            error = "A grammar, start symbol, and initialized binding map are required.";
            return false;
        }

        if (request.BeamWidth is < 1 or > 128 ||
            request.MaxSteps is < 1 or > 10000 ||
            request.MaxTokens is < 1 or > 8192)
        {
            error = "Generation limits are outside their supported ranges.";
            return false;
        }

        foreach (var production in grammar.Productions)
        {
            if (production is null ||
                string.IsNullOrWhiteSpace(production.Head) ||
                production.Expansion.IsDefault ||
                !double.IsFinite(production.Weight) ||
                production.Expansion.Any(symbol => !IsValidSymbol(symbol)))
            {
                error = "Every production requires a head, an initialized expansion, valid symbols, and a finite weight.";
                return false;
            }

            if (!productions.TryGetValue(production.Head, out var alternatives))
            {
                alternatives = [];
                productions.Add(production.Head, alternatives);
            }

            alternatives.Add(production);
        }

        if (!productions.ContainsKey(request.StartSymbol))
        {
            error = $"The grammar has no production for start symbol '{request.StartSymbol}'.";
            return false;
        }

        foreach (var production in grammar.Productions)
        {
            foreach (var symbol in production.Expansion)
            {
                if (symbol.Kind == SequenceSymbolKind.Nonterminal &&
                    !productions.ContainsKey(symbol.Value))
                {
                    error = $"The grammar references undefined symbol '{symbol.Value}'.";
                    return false;
                }
            }
        }

        foreach (var binding in request.Bindings)
        {
            if (string.IsNullOrWhiteSpace(binding.Key) ||
                binding.Value.IsDefault ||
                binding.Value.Any(string.IsNullOrEmpty))
            {
                error = $"Binding '{binding.Key}' must contain initialized, non-empty surface tokens.";
                return false;
            }
        }

        return true;
    }

    private static bool IsValidSymbol(SequenceSymbol? symbol)
    {
        if (symbol is null || !Enum.IsDefined(symbol.Kind) || string.IsNullOrEmpty(symbol.Value))
        {
            return false;
        }

        return symbol.Kind == SequenceSymbolKind.Terminal ||
            !string.IsNullOrWhiteSpace(symbol.Value);
    }
}
