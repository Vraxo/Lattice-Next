using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Lattice.Core.Generation;

/// <summary>
/// A frequency observation for a possible next token after a token context.
/// An empty context represents an unconditional token observation.
/// </summary>
public sealed record SequenceTokenObservation(
    ImmutableArray<string> Context,
    string NextToken,
    long Count);

/// <summary>
/// A small, format-agnostic n-gram continuation model.
/// </summary>
public sealed class SequenceTokenModel
{
    private const int MaximumObservations = 250_000;
    private const int MaxSupportedContextLength = 8;
    private const int MaximumTokenLength = 4096;

    private readonly ImmutableDictionary<string, TokenDistribution> distributions;
    private readonly int vocabularySize;
    private readonly double smoothing;

    internal SequenceTokenModel(
        ImmutableDictionary<string, TokenDistribution> distributions,
        int vocabularySize,
        int maximumContextLength,
        double smoothing)
    {
        this.distributions = distributions;
        this.vocabularySize = vocabularySize;
        MaximumContextLength = maximumContextLength;
        this.smoothing = smoothing;
    }

    public const string EndToken = "<|lattice.end|>";

    private const int MaximumCandidatesPerContext = 128;

    public int MaximumContextLength { get; }

    public static bool TryCreate(
        ImmutableArray<SequenceTokenObservation> observations,
        out SequenceTokenModel? model,
        out string? error,
        int maximumContextLength = 3,
        double smoothing = 0.1)
    {
        model = null;
        error = null;

        if (observations.IsDefaultOrEmpty || observations.Length > MaximumObservations)
        {
            error = "A non-empty token observation collection within the supported size limit is required.";
            return false;
        }

        if (maximumContextLength is < 0 or > MaxSupportedContextLength ||
            !double.IsFinite(smoothing) ||
            smoothing is <= 0 or > 10)
        {
            error = "The token model context length or smoothing value is outside its supported range.";
            return false;
        }

        var mutableDistributions = new Dictionary<string, Dictionary<string, long>>(StringComparer.Ordinal);
        var vocabulary = new HashSet<string>(StringComparer.Ordinal);

        foreach (var observation in observations)
        {
            if (observation is null ||
                observation.Context.IsDefault ||
                observation.Context.Length > maximumContextLength ||
                observation.Context.Any(token => !IsValidToken(token)) ||
                !IsValidToken(observation.NextToken) ||
                observation.Count <= 0)
            {
                error = "Every token observation requires a valid context, next token, and positive count.";
                return false;
            }

            var contextKey = BuildContextKey(observation.Context);
            if (!mutableDistributions.TryGetValue(contextKey, out var nextTokens))
            {
                nextTokens = new Dictionary<string, long>(StringComparer.Ordinal);
                mutableDistributions.Add(contextKey, nextTokens);
            }

            nextTokens.TryGetValue(observation.NextToken, out var existingCount);
            try
            {
                nextTokens[observation.NextToken] = checked(existingCount + observation.Count);
            }
            catch (OverflowException)
            {
                error = "The accumulated token observation count exceeds the supported range.";
                return false;
            }

            vocabulary.Add(observation.NextToken);
        }

        if (vocabulary.Count == 0)
        {
            error = "The token model must contain at least one observed token.";
            return false;
        }

        var distributions = ImmutableDictionary.CreateBuilder<string, TokenDistribution>(StringComparer.Ordinal);
        foreach (var item in mutableDistributions)
        {
            long total = 0;
            try
            {
                foreach (var count in item.Value.Values)
                {
                    total = checked(total + count);
                }
            }
            catch (OverflowException)
            {
                error = "The total token observation count exceeds the supported range.";
                return false;
            }

            distributions.Add(
                item.Key,
                new TokenDistribution(
                    item.Value.ToImmutableDictionary(StringComparer.Ordinal),
                    total));
        }

        model = new SequenceTokenModel(
            distributions.ToImmutable(),
            vocabulary.Count,
            maximumContextLength,
            smoothing);
        return true;
    }

    internal ImmutableArray<string> GetNextTokens(
        ImmutableArray<string> precedingTokens)
    {
        var maximumLength = Math.Min(MaximumContextLength, precedingTokens.Length);
        var candidates = new HashSet<string>(StringComparer.Ordinal);

        for (var contextLength = maximumLength; contextLength >= 0; contextLength--)
        {
            var context = contextLength == 0
                ? ImmutableArray<string>.Empty
                : precedingTokens
                    .Skip(precedingTokens.Length - contextLength)
                    .ToImmutableArray();

            if (!distributions.TryGetValue(BuildContextKey(context), out var distribution))
            {
                continue;
            }

            foreach (var candidate in distribution.Counts
                .OrderByDescending(item => item.Value)
                .ThenBy(item => item.Key, StringComparer.Ordinal)
                .Take(MaximumCandidatesPerContext))
            {
                candidates.Add(candidate.Key);
            }

            if (distribution.Counts.ContainsKey(EndToken))
            {
                candidates.Add(EndToken);
            }
        }

        return candidates
            .OrderByDescending(candidate => GetLogScore(precedingTokens, candidate))
            .ThenBy(candidate => candidate, StringComparer.Ordinal)
            .ToImmutableArray();
    }

    internal double GetLogScore(
        ImmutableArray<string> precedingTokens,
        string nextToken)
    {
        var maximumLength = Math.Min(MaximumContextLength, precedingTokens.Length);

        for (var contextLength = maximumLength; contextLength >= 0; contextLength--)
        {
            var context = contextLength == 0
                ? ImmutableArray<string>.Empty
                : precedingTokens
                    .Skip(precedingTokens.Length - contextLength)
                    .ToImmutableArray();
            var contextKey = BuildContextKey(context);

            if (!distributions.TryGetValue(contextKey, out var distribution))
            {
                continue;
            }

            if (!distribution.Counts.TryGetValue(nextToken, out var observedCount))
            {
                continue;
            }

            var numerator = observedCount + smoothing;
            var denominator = distribution.Total + (smoothing * vocabularySize);
            return Math.Log(numerator / denominator);
        }

        // An unseen context contributes no preference; grammar and other constraints
        // remain free to select a continuation until relevant observations exist.
        return 0;
    }

    internal static string BuildContextKey(ImmutableArray<string> context)
    {
        var builder = new StringBuilder();
        foreach (var token in context)
        {
            builder.Append(token.Length.ToString(CultureInfo.InvariantCulture));
            builder.Append(':');
            builder.Append(token);
        }

        return builder.ToString();
    }

    internal static bool IsValidToken(string? token) =>
        !string.IsNullOrEmpty(token) &&
        token.Length <= MaximumTokenLength;

    internal sealed record TokenDistribution(
        ImmutableDictionary<string, long> Counts,
        long Total);
}
