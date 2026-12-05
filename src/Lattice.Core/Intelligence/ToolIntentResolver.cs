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

        if (direct.IsResolved)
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

        var numericValidationObservation = new Lattice.Core.Tools.ToolObservation(
            "chain-validation",
            "1");
        var structuredValidationObservation = new Lattice.Core.Tools.ToolObservation(
            "lattice_pi_test_diagnostics",
            """{"stdout":"validation","stderr":"","output":"validation","status":"diagnosed","exitCode":0,"durationSeconds":1,"sourceFile":"validation.cs","truncated":false}""");
        var workspaceReadValidationObservation = new Lattice.Core.Tools.ToolObservation(
            "lattice_pi_workspace",
            """{"tool":"read","operation":"read","status":"completed","output":"validation","sourceFile":"validation.cs","truncated":false,"imageCount":0}""");

        foreach (var segment in segments.Skip(1))
        {
            var withNumericPrevious = ResolveSingle(segment, numericValidationObservation);
            var withStructuredPrevious = ResolveSingle(segment, structuredValidationObservation);
            var withWorkspaceReadPrevious = ResolveSingle(segment, workspaceReadValidationObservation);

            // A continuation must bind at least one argument to an explicitly supported previous-result
            // reference. Checking the resulting bindings is more reliable than requiring the same phrase to
            // become unrecognized without a placeholder observation.
            var consumesPrevious =
                (withNumericPrevious.IsResolved &&
                 withNumericPrevious.Intent is { ArgumentSources.Length: > 0 }) ||
                (withStructuredPrevious.IsResolved &&
                 withStructuredPrevious.Intent is { ArgumentSources.Length: > 0 }) ||
                (withWorkspaceReadPrevious.IsResolved &&
                 withWorkspaceReadPrevious.Intent is { ArgumentSources.Length: > 0 });

            if (!consumesPrevious)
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
