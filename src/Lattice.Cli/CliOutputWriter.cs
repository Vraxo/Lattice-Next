using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lattice.Client;

namespace Lattice.Cli;

internal static class CliOutputWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    internal static void WriteOutput(
        CliOptions options,
        TextWriter standardOutput,
        TextWriter standardError,
        bool success,
        Guid? sessionId,
        IReadOnlyList<LatticeKnowledgePackResult> loadedPacks,
        LatticeTurnResult? turn,
        string? error)
    {
        if (options.Format == "json")
        {
            standardOutput.WriteLine(JsonSerializer.Serialize(
                new
                {
                    Success = success,
                    SessionId = sessionId,
                    LoadedPacks = loadedPacks,
                    Turn = NormalizeTurn(turn),
                    Error = error
                },
                JsonOptions));
            return;
        }

        foreach (var pack in loadedPacks)
        {
            standardOutput.WriteLine($"Loaded knowledge pack: {pack.Name} ({pack.ClaimCount} claims).");
        }

        if (turn is not null)
        {
            CliTextFormatter.WriteTurn(turn, standardOutput, standardError);
        }

        if (turn is null && !string.IsNullOrWhiteSpace(error))
        {
            standardError.WriteLine(error);
        }
    }

    private static LatticeTurnResult? NormalizeTurn(LatticeTurnResult? turn)
    {
        if (turn is null)
        {
            return null;
        }

        return turn with
        {
            Utterances = turn.Utterances.Select(utterance => utterance with
            {
                SupportingEvidence = NormalizeEvidence(utterance.SupportingEvidence),
                OpposingEvidence = NormalizeEvidence(utterance.OpposingEvidence)
            }).ToImmutableArray()
        };
    }

    private static ImmutableArray<LatticeEvidence> NormalizeEvidence(
        ImmutableArray<LatticeEvidence> evidence)
    {
        if (evidence.IsDefaultOrEmpty)
        {
            return ImmutableArray<LatticeEvidence>.Empty;
        }

        return evidence.Select(item => item with
        {
            Sources = item.Sources.IsDefault
                ? ImmutableArray<LatticeEvidenceSource>.Empty
                : item.Sources,
            Premises = NormalizeEvidence(item.Premises)
        }).ToImmutableArray();
    }
}
