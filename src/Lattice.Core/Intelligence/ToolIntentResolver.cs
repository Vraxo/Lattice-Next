using System.Text.RegularExpressions;

namespace Lattice.Core.Intelligence;

public sealed class ToolIntentResolver
{
    private const int MaximumChainLength = 8;

    private static readonly Regex ChainSeparator = new(
        @"\s*,?\s+then\s+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly IReadOnlyList<IToolIntentRecognizer> recognizers;

    public ToolIntentResolver(IEnumerable<IToolIntentRecognizer> recognizers)
    {
        ArgumentNullException.ThrowIfNull(recognizers);
        this.recognizers = recognizers.ToArray();
    }

    public ToolIntentResolution Resolve(
        string input,
        Lattice.Core.Tools.ToolObservation? latestObservation = null)
    {
        ArgumentNullException.ThrowIfNull(input);

        var direct = ResolveSingle(input, latestObservation);

        if (direct.Status != ToolIntentResolutionStatus.NotRecognized)
        {
            return direct;
        }

        var segments = ChainSeparator.Split(input.Trim());

        if (segments.Length <= 1 || segments.Length > MaximumChainLength)
        {
            return direct;
        }

        var first = ResolveSingle(segments[0], latestObservation);

        if (!first.IsResolved || first.Intent is null)
        {
            return direct;
        }

        var validationObservation = new Lattice.Core.Tools.ToolObservation(
            "chain-validation",
            """{"stdout":"","stderr":"","output":"","status":"completed","exitCode":0,"durationSeconds":0}""");

        foreach (var segment in segments.Skip(1))
        {
            var withoutPrevious = ResolveSingle(segment);
            var withPrevious = ResolveSingle(segment, validationObservation);

            // A continuation must consume an explicitly supported field from the previous observation. Requiring
            // failure without it prevents unrelated commands from being chained together.
            if (withoutPrevious.Status != ToolIntentResolutionStatus.NotRecognized ||
                !withPrevious.IsResolved)
            {
                return direct;
            }
        }

        return new ToolIntentResolution(
            ToolIntentResolutionStatus.Resolved,
            AttachContinuation(first.Intent, segments, 1));
    }

    private ToolIntentResolution ResolveSingle(
        string input,
        Lattice.Core.Tools.ToolObservation? latestObservation = null)
    {
        ToolIntent? match = null;

        foreach (var recognizer in recognizers)
        {
            if (!recognizer.TryRecognize(input, latestObservation, out var intent) ||
                intent is null)
            {
                continue;
            }

            if (match is not null)
            {
                return new ToolIntentResolution(
                    ToolIntentResolutionStatus.Ambiguous,
                    null);
            }

            match = intent;
        }

        return match is null
            ? new ToolIntentResolution(ToolIntentResolutionStatus.NotRecognized, null)
            : new ToolIntentResolution(ToolIntentResolutionStatus.Resolved, match);
    }

    private ToolIntent AttachContinuation(
        ToolIntent intent,
        IReadOnlyList<string> segments,
        int nextIndex)
    {
        if (nextIndex >= segments.Count)
        {
            return intent;
        }

        return intent with
        {
            Continue = observation =>
            {
                var next = ResolveSingle(segments[nextIndex], observation);

                return next.IsResolved && next.Intent is not null
                    ? AttachContinuation(next.Intent, segments, nextIndex + 1)
                    : null;
            }
        };
    }
}
