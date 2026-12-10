using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Lattice.Core.Generation;

/// <summary>
/// Trains a token model from example sequences, enforcing the training limits.
/// </summary>
public static class SequenceTokenTrainer
{
    private const int MaximumObservations = 250_000;
    private const int MaxSupportedContextLength = 8;
    private const int MaximumTrainingTokens = 1_000_000;

    public static bool TryTrain(
        ImmutableArray<ImmutableArray<string>> sequences,
        out SequenceTokenModel? model,
        out string? error,
        int maximumContextLength = 3,
        double smoothing = 0.1)
    {
        model = null;
        error = null;

        if (sequences.IsDefaultOrEmpty ||
            sequences.Length > MaximumObservations ||
            maximumContextLength is < 0 or > MaxSupportedContextLength ||
            !double.IsFinite(smoothing) ||
            smoothing is <= 0 or > 10)
        {
            error = "A valid non-empty sequence corpus and supported model settings are required.";
            return false;
        }

        var aggregates = new Dictionary<
            (string ContextKey, string NextToken),
            (ImmutableArray<string> Context, long Count)>();
        long totalTokens = 0;

        foreach (var sequence in sequences)
        {
            if (sequence.IsDefaultOrEmpty ||
                sequence.Any(token => !SequenceTokenModel.IsValidToken(token) || token == SequenceTokenModel.EndToken))
            {
                error = "Training sequences must contain valid, non-empty tokens and must not contain the reserved end token.";
                return false;
            }

            totalTokens += sequence.Length;
            if (totalTokens > MaximumTrainingTokens)
            {
                error = "The training corpus exceeds the supported token limit.";
                return false;
            }

            for (var index = 0; index <= sequence.Length; index++)
            {
                var nextToken = index == sequence.Length
                    ? SequenceTokenModel.EndToken
                    : sequence[index];
                var maximumContext = Math.Min(maximumContextLength, index);

                for (var contextLength = 0; contextLength <= maximumContext; contextLength++)
                {
                    var context = contextLength == 0
                        ? ImmutableArray<string>.Empty
                        : sequence
                            .Skip(index - contextLength)
                            .Take(contextLength)
                            .ToImmutableArray();
                    var key = (SequenceTokenModel.BuildContextKey(context), nextToken);

                    if (aggregates.TryGetValue(key, out var existing))
                    {
                        try
                        {
                            aggregates[key] = (existing.Context, checked(existing.Count + 1));
                        }
                        catch (OverflowException)
                        {
                            error = "The accumulated training count exceeds the supported range.";
                            return false;
                        }
                    }
                    else
                    {
                        if (aggregates.Count >= MaximumObservations)
                        {
                            error = "The training corpus produces too many distinct token observations.";
                            return false;
                        }

                        aggregates.Add(key, (context, 1));
                    }
                }
            }
        }

        var observations = aggregates
            .Select(item => new SequenceTokenObservation(
                item.Value.Context,
                item.Key.NextToken,
                item.Value.Count))
            .ToImmutableArray();

        return SequenceTokenModel.TryCreate(
            observations,
            out model,
            out error,
            maximumContextLength,
            smoothing);
    }
}
