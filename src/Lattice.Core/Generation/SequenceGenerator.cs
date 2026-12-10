using System.Collections.Immutable;

namespace Lattice.Core.Generation;

public enum SequenceSymbolKind
{
    Terminal,
    Nonterminal,
    Binding
}

public sealed record SequenceSymbol(SequenceSymbolKind Kind, string Value)
{
    public static SequenceSymbol Token(string value) =>
        new(SequenceSymbolKind.Terminal, value);

    public static SequenceSymbol Symbol(string name) =>
        new(SequenceSymbolKind.Nonterminal, name);

    public static SequenceSymbol Bound(string name) =>
        new(SequenceSymbolKind.Binding, name);
}

public sealed record SequenceProduction(
    string Head,
    ImmutableArray<SequenceSymbol> Expansion,
    double Weight = 0);

public sealed record SequenceGrammar(ImmutableArray<SequenceProduction> Productions);

public sealed record SequenceGenerationRequest(
    string StartSymbol,
    ImmutableDictionary<string, ImmutableArray<string>> Bindings,
    int BeamWidth = 8,
    int MaxSteps = 2048,
    int MaxTokens = 512,
    SequenceTokenModel? TokenModel = null);

public sealed record SequenceContinuationRequest(
    ImmutableArray<string> ContextTokens,
    int BeamWidth = 8,
    int MaxTokens = 128);

public sealed record SequenceGenerationResult(
    ImmutableArray<string> Tokens,
    double Score,
    bool SearchLimitReached)
{
    public string Text => string.Concat(Tokens);
}

internal sealed record SequenceGenerationState(
    ImmutableArray<SequenceSymbol> Pending,
    ImmutableArray<string> Tokens,
    double Score);

public static class SequenceGenerator
{
    public static bool TryGenerate(
        SequenceGrammar grammar,
        SequenceGenerationRequest request,
        out SequenceGenerationResult? result,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(grammar);
        ArgumentNullException.ThrowIfNull(request);

        result = null;

        if (!SequenceGrammarValidator.TryValidateAndIndex(grammar, request, out var productions, out error))
        {
            return false;
        }

        var frontier = new List<SequenceGenerationState>
        {
            new(
                ImmutableArray.Create(SequenceSymbol.Symbol(request.StartSymbol)),
                ImmutableArray<string>.Empty,
                0)
        };
        var completed = new List<SequenceGenerationState>();
        string? lastError = null;
        var steps = 0;

        for (; steps < request.MaxSteps && frontier.Count > 0; steps++)
        {
            var next = new List<SequenceGenerationState>();

            foreach (var state in frontier)
            {
                if (state.Pending.IsDefaultOrEmpty)
                {
                    completed.Add(state);
                    continue;
                }

                var current = state.Pending[0];
                var remainder = state.Pending.RemoveAt(0);

                switch (current.Kind)
                {
                    case SequenceSymbolKind.Terminal:
                        if (state.Tokens.Length >= request.MaxTokens)
                        {
                            lastError = "The generated sequence exceeded the token limit.";
                            continue;
                        }

                        next.Add(AppendTokens(
                            state with { Pending = remainder },
                            [current.Value],
                            request.TokenModel));
                        break;

                    case SequenceSymbolKind.Binding:
                        if (!request.Bindings.TryGetValue(current.Value, out var boundTokens) ||
                            boundTokens.IsDefaultOrEmpty)
                        {
                            lastError = $"No surface tokens were supplied for binding '{current.Value}'.";
                            continue;
                        }

                        if (state.Tokens.Length + boundTokens.Length > request.MaxTokens)
                        {
                            lastError = "The generated sequence exceeded the token limit.";
                            continue;
                        }

                        next.Add(AppendTokens(
                            state with { Pending = remainder },
                            boundTokens,
                            request.TokenModel));
                        break;

                    case SequenceSymbolKind.Nonterminal:
                        if (!productions.TryGetValue(current.Value, out var alternatives))
                        {
                            lastError = $"The grammar has no production for symbol '{current.Value}'.";
                            continue;
                        }

                        foreach (var production in alternatives)
                        {
                            var score = state.Score + production.Weight;
                            if (!double.IsFinite(score))
                            {
                                lastError = "The accumulated production score is not finite.";
                                continue;
                            }

                            next.Add(new SequenceGenerationState(
                                production.Expansion.AddRange(remainder),
                                state.Tokens,
                                score));
                        }

                        break;

                    default:
                        lastError = $"Unsupported sequence symbol kind '{current.Kind}'.";
                        break;
                }
            }

            if (completed.Count > request.BeamWidth * 4)
            {
                completed = completed
                    .OrderByDescending(state => state.Score)
                    .ThenBy(state => SequenceSearchKeys.ForTokens(state.Tokens), StringComparer.Ordinal)
                    .Take(request.BeamWidth * 4)
                    .ToList();
            }

            frontier = next
                .OrderByDescending(state => state.Score)
                .ThenBy(state => SequenceSearchKeys.ForTokens(state.Tokens), StringComparer.Ordinal)
                .ThenBy(state => SequenceSearchKeys.ForPending(state.Pending), StringComparer.Ordinal)
                .Take(request.BeamWidth)
                .ToList();
        }

        foreach (var state in frontier.Where(state => state.Pending.IsDefaultOrEmpty))
        {
            completed.Add(state);
        }

        if (completed.Count == 0)
        {
            error = steps >= request.MaxSteps
                ? "Sequence generation reached its step limit without completing a sequence."
                : lastError ?? "No valid sequence could be generated from the supplied grammar and bindings.";
            return false;
        }

        var best = completed
            .OrderByDescending(state => state.Score)
            .ThenBy(state => SequenceSearchKeys.ForTokens(state.Tokens), StringComparer.Ordinal)
            .First();

        var searchLimitReached = steps >= request.MaxSteps &&
            frontier.Any(state => !state.Pending.IsDefaultOrEmpty);
        result = new SequenceGenerationResult(
            best.Tokens,
            best.Score,
            searchLimitReached);
        return true;
    }

    public static bool TryContinue(
        SequenceTokenModel model,
        SequenceContinuationRequest request,
        out SequenceGenerationResult? result,
        out string? error) =>
        SequenceContinuationGenerator.TryContinue(model, request, out result, out error);

    private static SequenceGenerationState AppendTokens(
        SequenceGenerationState state,
        ImmutableArray<string> tokens,
        SequenceTokenModel? tokenModel)
    {
        var emitted = state.Tokens;
        var score = state.Score;

        foreach (var token in tokens)
        {
            if (tokenModel is not null)
            {
                score += tokenModel.GetLogScore(emitted, token);
            }

            emitted = emitted.Add(token);
        }

        return state with
        {
            Tokens = emitted,
            Score = score
        };
    }
}
