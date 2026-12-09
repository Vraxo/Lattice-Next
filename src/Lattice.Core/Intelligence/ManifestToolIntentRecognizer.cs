using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lattice.Core.Tools;

namespace Lattice.Core.Intelligence;

/// <summary>
/// The tool-intent recognizer for one manifest intent. Matching and slot reading are done by
/// <see cref="ToolInputMatcher"/>, argument binding by <see cref="ToolArgumentBinder"/>, and response text by
/// <see cref="ToolResponseFormatter"/>; this type only decides whether the input is one intent or a chain.
/// </summary>
public sealed class ManifestToolIntentRecognizer : IToolIntentRecognizer
{
    private const int MaximumChainLength = 8;

    private static readonly Regex ChainSeparator = new(
        @"\s*,?\s+then\s+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly ToolDescriptor descriptor;
    private readonly ToolIntentDefinition definition;
    public ManifestToolIntentRecognizer(
        ToolDescriptor descriptor,
        ToolIntentDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(definition);

        this.descriptor = descriptor;
        this.definition = definition;
    }

    public bool TryRecognize(
        string input,
        ToolObservation? latestObservation,
        out ToolIntent? intent)
    {
        ArgumentNullException.ThrowIfNull(input);
        intent = null;

        if (ToolInputMatcher.TryMatch(definition, input, out var single))
        {
            intent = CreateIntent(single, latestObservation, Array.Empty<MatchedToolIntent>());
            return intent is not null;
        }

        var segments = ChainSeparator.Split(input.Trim());

        if (segments.Length <= 1 || segments.Length > MaximumChainLength ||
            !ToolInputMatcher.TryMatch(definition, segments[0], out var first))
        {
            return false;
        }

        var remaining = new List<MatchedToolIntent>();

        foreach (var segment in segments.Skip(1))
        {
            var matches = descriptor.Intents
                .Where(candidate => ToolInputMatcher.TryMatch(candidate, segment, out _))
                .Select(candidate =>
                {
                    ToolInputMatcher.TryMatch(candidate, segment, out var matched);
                    return matched;
                })
                .ToArray();

            if (matches.Length != 1 ||
                !matches[0].Definition.Arguments.Values.Any(binding =>
                    binding.Reference is { } reference &&
                    (reference == "previous" || reference.StartsWith("previous.", StringComparison.Ordinal))))
            {
                return false;
            }

            remaining.Add(matches[0]);
        }

        intent = CreateIntent(first, latestObservation, remaining);
        return intent is not null;
    }

    private ToolIntent? CreateIntent(
        MatchedToolIntent matched,
        ToolObservation? previous,
        IReadOnlyList<MatchedToolIntent> remaining)
    {
        if (!ToolArgumentBinder.TryBind(matched, previous, out var arguments))
        {
            return null;
        }

        Func<ToolObservation, ToolIntent?>? continuation = null;

        if (remaining.Count > 0)
        {
            var next = remaining[0];
            var later = remaining.Skip(1).ToArray();
            continuation = observation => CreateIntent(next, observation, later);
        }

        var argumentSources = matched.Definition.Arguments
            .Where(pair => pair.Value.Reference is { } reference &&
                (reference == "previous" || reference.StartsWith("previous.", StringComparison.Ordinal)))
            .Select(pair => new ToolIntentArgumentSource(
                pair.Key,
                pair.Value.Reference!,
                previous!.ToolId,
                previous!.ToolCallId,
                previous!.FunctionName))
            .ToImmutableArray();

        return new ToolIntent(
            descriptor.Id,
            JsonSerializer.Serialize(arguments),
            observation => ToolResponseFormatter.FormatResponse(matched.Definition, arguments, observation),
            continuation)
        {
            ArgumentSources = argumentSources
        };
    }
}
