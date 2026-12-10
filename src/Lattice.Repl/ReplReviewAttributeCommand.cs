using System.Globalization;
using System.Text.Json;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;
using Spectre.Console;

namespace Lattice.Repl;

internal sealed class ReplReviewAttributeCommand(
    ILatticeSession session,
    ConversationContext conversationContext)
{
    private const string AttributeCommandName = ":review-attribute";

    internal async ValueTask<bool> TryHandleAttributeAsync(string input)
    {
        var arguments = ReplCommandSupport.GetArguments(input, AttributeCommandName);
        if (string.IsNullOrWhiteSpace(arguments))
        {
            ReplCommandSupport.WriteError($"Usage: {AttributeCommandName} {{\"candidate\":\"Fernbank\",\"attributeName\":\"opening-hours\",\"value\":{{\"type\":\"timeWindow\",\"start\":\"08:00\",\"end\":\"18:00\"}},\"excerpt\":\"Fernbank is open from 08:00 to 18:00.\"}}");
            return true;
        }

        var observation = conversationContext.LatestToolObservation;
        if (observation is null ||
            !string.Equals(observation.ToolId, "web-page-fetch", StringComparison.OrdinalIgnoreCase))
        {
            ReplCommandSupport.WriteError("Fetch a public page with the web-page-fetch tool first. Only its latest observation can be reviewed.");
            return true;
        }

        if (!LatticeExternalPageObservationParser.TryParse(
                observation.Content,
                out var page,
                out var pageError))
        {
            ReplCommandSupport.WriteError(pageError ?? "The latest page observation could not be read.");
            return true;
        }

        if (!TryParseAttributeRequest(arguments, out var request, out var requestError))
        {
            ReplCommandSupport.WriteError(requestError ?? "The review request is invalid.");
            return true;
        }

        if (!LatticeReviewedCandidateAttributeEvidenceFactory.TryCreate(
                page!,
                request!.Value.Candidate,
                request.Value.AttributeName,
                request.Value.ValueJson,
                request.Value.Excerpt,
                out var evidence,
                out var evidenceError))
        {
            ReplCommandSupport.WriteError(evidenceError ?? "The reviewed candidate attribute evidence could not be created.");
            return true;
        }

        AnsiConsole.MarkupLine("[bold yellow]Review this external candidate attribute[/]");
        AnsiConsole.WriteLine($"Candidate: {evidence!.Candidate}");
        AnsiConsole.WriteLine($"Attribute: {evidence.AttributeName}");
        AnsiConsole.WriteLine($"Typed value: {FormatValue(request.Value.Value)}");
        AnsiConsole.WriteLine($"Source: {evidence.SourceUrl}");
        AnsiConsole.WriteLine($"Retrieved: {evidence.RetrievedAt:O}");
        AnsiConsole.WriteLine(evidence.FreshUntil is { } freshUntil
            ? $"Fresh until: {freshUntil:O}"
            : "Freshness: no cache expiry was supplied; this observation will remain unverified.");
        AnsiConsole.WriteLine($"Supporting excerpt: {evidence.SourceText}");
        AnsiConsole.WriteLine("Fetched text is untrusted. Check the page, typed value, and exact excerpt before accepting this claim.");
        AnsiConsole.Markup("[yellow]Type accept to add this evidence, or anything else to cancel: [/]" );

        if (!string.Equals(Console.ReadLine()?.Trim(), "accept", StringComparison.OrdinalIgnoreCase))
        {
            AnsiConsole.MarkupLine("[dim]Review cancelled; no candidate evidence was changed.[/]");
            AnsiConsole.WriteLine();
            return true;
        }

        var result = await session.AddReviewedCandidateAttributeEvidenceAsync(evidence);
        if (!result.IsSuccess)
        {
            ReplCommandSupport.WriteError(result.Error ?? "The reviewed candidate attribute evidence was rejected.");
            return true;
        }

        AnsiConsole.MarkupLine($"[bold green]Accepted[/] reviewed {Markup.Escape(evidence.AttributeName)} evidence for {Markup.Escape(result.Candidate ?? evidence.Candidate)}.");
        AnsiConsole.MarkupLine("[dim]The source URL, retrieval time, freshness deadline, and exact excerpt are retained in evidence provenance.[/]");
        AnsiConsole.WriteLine();
        return true;
    }

    private static bool TryParseAttributeRequest(
        string json,
        out (string Candidate, string AttributeName, JsonElement ValueJson, ObjectiveConditionValue Value, string Excerpt)? request,
        out string? error)
    {
        request = null;
        error = null;

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "Review arguments must be a JSON object.";
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in root.EnumerateObject())
            {
                if (!names.Add(property.Name) ||
                    property.Name is not ("candidate" or "attributeName" or "value" or "excerpt"))
                {
                    error = "Review arguments contain a duplicate or unsupported property.";
                    return false;
                }
            }

            if (!root.TryGetProperty("candidate", out var candidate) ||
                candidate.ValueKind != JsonValueKind.String ||
                !root.TryGetProperty("attributeName", out var attributeName) ||
                attributeName.ValueKind != JsonValueKind.String ||
                !root.TryGetProperty("value", out var valueElement) ||
                !root.TryGetProperty("excerpt", out var excerpt) ||
                excerpt.ValueKind != JsonValueKind.String)
            {
                error = "Review arguments require string candidate and attributeName values, a supported typed value object, and a string excerpt.";
                return false;
            }

            if (!KnowledgePackLoader.TryParseTypedAttributeValue(valueElement, out var value, out error) ||
                value is null)
            {
                error ??= "The review value is not a supported typed attribute.";
                return false;
            }

            request = (
                candidate.GetString() ?? string.Empty,
                attributeName.GetString() ?? string.Empty,
                valueElement.Clone(),
                value,
                excerpt.GetString() ?? string.Empty);
            return true;
        }
        catch (JsonException)
        {
            error = "Review arguments are not valid JSON.";
            return false;
        }
    }

    private static string FormatValue(ObjectiveConditionValue value) =>
        value switch
        {
            ObjectiveMoneyValue money =>
                $"{money.CurrencySymbol}{money.Amount.ToString(CultureInfo.InvariantCulture)}",
            ObjectiveTextValue text => text.Value,
            ObjectiveTextSetValue textSet => string.Join(", ", textSet.Values),
            ObjectiveTimeWindowValue window =>
                $"{window.Start.ToString("HH:mm", CultureInfo.InvariantCulture)}–{window.End.ToString("HH:mm", CultureInfo.InvariantCulture)}",
            ObjectiveTimeSetValue timeSet =>
                string.Join(", ", timeSet.Times.Select(time => time.ToString("HH:mm", CultureInfo.InvariantCulture))),
            ObjectiveDurationValue duration => $"{duration.Minutes.ToString(CultureInfo.InvariantCulture)} minutes",
            ObjectiveSumValue sum => $"sum of {string.Join(", ", sum.Attributes)}",
            ObjectiveTemporalPlanValue plan => $"ordered plan with {plan.Stages.Length.ToString(CultureInfo.InvariantCulture)} stages",
            ObjectiveTemporalSequenceValue sequence =>
                $"sequence {sequence.EarliestStart:HH:mm}–{sequence.LatestEnd:HH:mm} with {sequence.Stages.Length.ToString(CultureInfo.InvariantCulture)} stages",
            _ => value.GetType().Name
        };
}
