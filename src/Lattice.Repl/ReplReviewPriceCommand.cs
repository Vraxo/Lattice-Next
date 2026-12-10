using System.Globalization;
using System.Text.Json;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;
using Spectre.Console;

namespace Lattice.Repl;

internal sealed class ReplReviewPriceCommand(
    ILatticeSession session,
    ConversationContext conversationContext)
{
    private const string CommandName = ":review-price";

    internal async ValueTask<bool> TryHandleAsync(string input)
    {
        if (!ReplCommandSupport.IsCommand(input, CommandName))
        {
            return false;
        }

        var arguments = ReplCommandSupport.GetArguments(input, CommandName);
        if (string.IsNullOrWhiteSpace(arguments))
        {
            ReplCommandSupport.WriteError($"Usage: {CommandName} {{\"candidate\":\"Aster 14\",\"amount\":900,\"currencySymbol\":\"$\",\"excerpt\":\"Aster 14 is listed at $900.\"}}");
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

        if (!TryParseRequest(arguments, out var request, out var requestError))
        {
            ReplCommandSupport.WriteError(requestError ?? "The review request is invalid.");
            return true;
        }

        if (!LatticeReviewedCandidateMoneyEvidenceFactory.TryCreate(
                page!,
                request!.Value.Candidate,
                request.Value.Amount,
                request.Value.CurrencySymbol,
                request.Value.Excerpt,
                out var evidence,
                out var evidenceError))
        {
            ReplCommandSupport.WriteError(evidenceError ?? "The reviewed evidence could not be created.");
            return true;
        }

        AnsiConsole.MarkupLine("[bold yellow]Review this external price observation[/]");
        AnsiConsole.WriteLine($"Candidate: {evidence!.Candidate}");
        AnsiConsole.WriteLine($"Price: {evidence.CurrencySymbol}{evidence.Amount.ToString(CultureInfo.InvariantCulture)}");
        AnsiConsole.WriteLine($"Source: {evidence.SourceUrl}");
        AnsiConsole.WriteLine($"Retrieved: {evidence.RetrievedAt:O}");
        AnsiConsole.WriteLine(evidence.FreshUntil is { } freshUntil
            ? $"Fresh until: {freshUntil:O}"
            : "Freshness: the source supplied no cache expiry; currentness is unverified.");
        AnsiConsole.WriteLine($"Supporting excerpt: {evidence.SourceText}");
        AnsiConsole.WriteLine("Fetched text is untrusted. Check the page and excerpt before accepting this claim.");
        AnsiConsole.Markup("[yellow]Type accept to add this evidence, or anything else to cancel: [/]" );

        if (!string.Equals(Console.ReadLine()?.Trim(), "accept", StringComparison.OrdinalIgnoreCase))
        {
            AnsiConsole.MarkupLine("[dim]Review cancelled; no candidate evidence was changed.[/]");
            AnsiConsole.WriteLine();
            return true;
        }

        var result = await session.AddReviewedCandidateMoneyEvidenceAsync(evidence);
        if (!result.IsSuccess)
        {
            ReplCommandSupport.WriteError(result.Error ?? "The reviewed candidate evidence was rejected.");
            return true;
        }

        AnsiConsole.MarkupLine($"[bold green]Accepted[/] reviewed total-cost evidence for {Markup.Escape(result.Candidate ?? evidence.Candidate)}.");
        AnsiConsole.MarkupLine("[dim]The source URL, retrieval time, and exact excerpt are retained in evidence provenance.[/]");
        AnsiConsole.WriteLine();
        return true;
    }

    private static bool TryParseRequest(
        string json,
        out (string Candidate, decimal Amount, string CurrencySymbol, string Excerpt)? request,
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
                    property.Name is not ("candidate" or "amount" or "currencySymbol" or "excerpt"))
                {
                    error = "Review arguments contain a duplicate or unsupported property.";
                    return false;
                }
            }

            if (!root.TryGetProperty("candidate", out var candidate) ||
                candidate.ValueKind != JsonValueKind.String ||
                !root.TryGetProperty("amount", out var amount) ||
                amount.ValueKind != JsonValueKind.Number ||
                !amount.TryGetDecimal(out var amountValue) ||
                !root.TryGetProperty("currencySymbol", out var currency) ||
                currency.ValueKind != JsonValueKind.String ||
                !root.TryGetProperty("excerpt", out var excerpt) ||
                excerpt.ValueKind != JsonValueKind.String)
            {
                error = "Review arguments require string candidate, numeric amount, string currencySymbol, and string excerpt values.";
                return false;
            }

            request = (
                candidate.GetString() ?? string.Empty,
                amountValue,
                currency.GetString() ?? string.Empty,
                excerpt.GetString() ?? string.Empty);
            return true;
        }
        catch (JsonException)
        {
            error = "Review arguments are not valid JSON.";
            return false;
        }
    }
}
