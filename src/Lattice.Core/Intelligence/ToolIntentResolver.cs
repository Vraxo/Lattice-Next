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

        var segments = ChainSeparator.Split(input.Trim());

        if (segments.Length <= 1)
        {
            return ResolveSingle(input, latestObservation);
        }

        if (segments.Length > MaximumChainLength)
        {
            return new ToolIntentResolution(ToolIntentResolutionStatus.NotRecognized, null);
        }

        var first = ResolveSingle(segments[0], latestObservation);

        if (!first.IsResolved || first.Intent is null)
        {
            return new ToolIntentResolution(ToolIntentResolutionStatus.NotRecognized, null);
        }

        var numericValidationObservation = new Lattice.Core.Tools.ToolObservation(
            "chain-validation",
            "1");
        var structuredValidationObservation = new Lattice.Core.Tools.ToolObservation(
            "chain-validation",
            """{"stdout":"validation","stderr":"","output":"validation","status":"completed","exitCode":0,"durationSeconds":1}""");

        foreach (var segment in segments.Skip(1))
        {
            var withoutPrevious = ResolveSingle(segment);
            var withNumericPrevious = ResolveSingle(segment, numericValidationObservation);
            var withStructuredPrevious = ResolveSingle(segment, structuredValidationObservation);

            // A continuation must consume an explicitly supported field from the previous observation. Legacy
            // numeric references consume scalar results; typed references consume structured result fields.
            // Requiring failure without either form prevents unrelated commands from being chained together.
            if (withoutPrevious.Status != ToolIntentResolutionStatus.NotRecognized ||
                (!withNumericPrevious.IsResolved && !withStructuredPrevious.IsResolved))
            {
                return new ToolIntentResolution(ToolIntentResolutionStatus.NotRecognized, null);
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
