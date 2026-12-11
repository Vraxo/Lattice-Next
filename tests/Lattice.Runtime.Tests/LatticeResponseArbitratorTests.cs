using System.Collections.Immutable;
using Lattice.Client;
using Xunit;

namespace Lattice.Runtime.Tests;

public sealed class LatticeResponseArbitratorTests
{
    private const string Meaning = "ask(is-a(tope, fish))";

    [Fact]
    public void Combines_independent_support_and_opposition_as_both()
    {
        var candidates = new[]
        {
            Candidate("semantic-world-model", LatticeTruthValue.True, supportingEvidence: Evidence(LatticeEvidencePolarity.Positive, "Foundational fish classification.")),
            Candidate("session-knowledge-base", LatticeTruthValue.False, opposingEvidence: Evidence(LatticeEvidencePolarity.Negative, "Tope is not a fish."))
        };

        var succeeded = LatticeResponseArbitrator.TryArbitrateTruthQuestion(
            Meaning,
            candidates,
            out var result,
            out var error);

        Assert.True(succeeded, error);
        Assert.NotNull(result);
        Assert.Equal(LatticeTruthValue.Both, result.TruthValue);
        Assert.Single(result.SupportingEvidence);
        Assert.Single(result.OpposingEvidence);
        Assert.Equal(
            "Foundational fish classification.",
            result.SupportingEvidence[0].Sources[0].SourceText);
        Assert.Equal(
            "Tope is not a fish.",
            result.OpposingEvidence[0].Sources[0].SourceText);
    }

    [Fact]
    public void Keeps_supported_evidence_when_another_responder_is_unknown()
    {
        var candidates = new[]
        {
            Candidate("semantic-world-model", LatticeTruthValue.True, Evidence(LatticeEvidencePolarity.Positive, "Foundational fish classification.")),
            Candidate("session-knowledge-base", LatticeTruthValue.Unknown)
        };

        var succeeded = LatticeResponseArbitrator.TryArbitrateTruthQuestion(
            Meaning,
            candidates,
            out var result,
            out var error);

        Assert.True(succeeded, error);
        Assert.Equal(LatticeTruthValue.True, result!.TruthValue);
        Assert.Single(result.SupportingEvidence);
        Assert.Empty(result.OpposingEvidence);
    }

    [Fact]
    public void Retains_all_supporting_evidence_from_agreeing_responders()
    {
        var candidates = new[]
        {
            Candidate("semantic-world-model", LatticeTruthValue.True, Evidence(LatticeEvidencePolarity.Positive, "Foundational fish classification.")),
            Candidate("session-knowledge-base", LatticeTruthValue.True, supportingEvidence: Evidence(LatticeEvidencePolarity.Positive, "Tope is a fish."))
        };

        var succeeded = LatticeResponseArbitrator.TryArbitrateTruthQuestion(
            Meaning,
            candidates,
            out var result,
            out var error);

        Assert.True(succeeded, error);
        Assert.Equal(LatticeTruthValue.True, result!.TruthValue);
        Assert.Equal(2, result.SupportingEvidence.Length);
        Assert.Empty(result.OpposingEvidence);
    }

    [Fact]
    public void Returns_unknown_when_no_candidate_has_evidence()
    {
        var candidates = new[]
        {
            Candidate("semantic-world-model", LatticeTruthValue.Unknown),
            Candidate("session-knowledge-base", LatticeTruthValue.Unknown)
        };

        var succeeded = LatticeResponseArbitrator.TryArbitrateTruthQuestion(
            Meaning,
            candidates,
            out var result,
            out var error);

        Assert.True(succeeded, error);
        Assert.Equal(LatticeTruthValue.Unknown, result!.TruthValue);
        Assert.Empty(result.SupportingEvidence);
        Assert.Empty(result.OpposingEvidence);
    }

    [Fact]
    public void Accepts_a_both_candidate_only_with_both_evidence_polarities()
    {
        var candidates = new[]
        {
            Candidate(
                "combined-reasoner",
                LatticeTruthValue.Both,
                supportingEvidence: Evidence(LatticeEvidencePolarity.Positive, "Tope is a fish."),
                opposingEvidence: Evidence(LatticeEvidencePolarity.Negative, "Tope is not a fish."))
        };

        var succeeded = LatticeResponseArbitrator.TryArbitrateTruthQuestion(
            Meaning,
            candidates,
            out var result,
            out var error);

        Assert.True(succeeded, error);
        Assert.Equal(LatticeTruthValue.Both, result!.TruthValue);
        Assert.Single(result.SupportingEvidence);
        Assert.Single(result.OpposingEvidence);
    }

    [Fact]
    public void Rejects_undefined_truth_values()
    {
        var candidates = new[]
        {
            Candidate("session-knowledge-base", (LatticeTruthValue)999)
        };

        var succeeded = LatticeResponseArbitrator.TryArbitrateTruthQuestion(
            Meaning,
            candidates,
            out var result,
            out var error);

        Assert.False(succeeded);
        Assert.Null(result);
        Assert.Contains("incompatible", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_candidates_for_a_different_question()
    {
        var candidates = new[]
        {
            Candidate("session-knowledge-base", LatticeTruthValue.Unknown, meaning: "ask(is-a(rope, fish))")
        };

        var succeeded = LatticeResponseArbitrator.TryArbitrateTruthQuestion(
            Meaning,
            candidates,
            out var result,
            out var error);

        Assert.False(succeeded);
        Assert.Null(result);
        Assert.Contains("incompatible", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_a_truth_value_without_matching_evidence()
    {
        var candidates = new[]
        {
            Candidate("session-knowledge-base", LatticeTruthValue.True)
        };

        var succeeded = LatticeResponseArbitrator.TryArbitrateTruthQuestion(
            Meaning,
            candidates,
            out var result,
            out var error);

        Assert.False(succeeded);
        Assert.Null(result);
        Assert.Contains("provenance", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_evidence_with_the_wrong_polarity()
    {
        var candidates = new[]
        {
            Candidate("session-knowledge-base", LatticeTruthValue.True, supportingEvidence: Evidence(LatticeEvidencePolarity.Negative, "Tope is not a fish."))
        };

        var succeeded = LatticeResponseArbitrator.TryArbitrateTruthQuestion(
            Meaning,
            candidates,
            out var result,
            out var error);

        Assert.False(succeeded);
        Assert.Null(result);
        Assert.Contains("provenance", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_evidence_without_a_source_or_sourced_premise()
    {
        var evidence = new LatticeEvidence(
            LatticeEvidenceKind.Derived,
            LatticeEvidencePolarity.Positive,
            ImmutableArray<LatticeEvidenceSource>.Empty,
            ImmutableArray<LatticeEvidence>.Empty);
        var candidates = new[]
        {
            Candidate("session-knowledge-base", LatticeTruthValue.True, supportingEvidence: evidence)
        };

        var succeeded = LatticeResponseArbitrator.TryArbitrateTruthQuestion(
            Meaning,
            candidates,
            out var result,
            out var error);

        Assert.False(succeeded);
        Assert.Null(result);
        Assert.Contains("provenance", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_duplicate_responder_identities()
    {
        var candidates = new[]
        {
            Candidate("session-knowledge-base", LatticeTruthValue.Unknown),
            Candidate("session-knowledge-base", LatticeTruthValue.Unknown)
        };

        var succeeded = LatticeResponseArbitrator.TryArbitrateTruthQuestion(
            Meaning,
            candidates,
            out var result,
            out var error);

        Assert.False(succeeded);
        Assert.Null(result);
        Assert.Contains("unique", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_non_answer_candidates()
    {
        var candidates = new[]
        {
            ("session-knowledge-base", new LatticeUtteranceResult(
                LatticeUtteranceResultKind.InformationUnavailable,
                "No information is available.",
                Meaning))
        };

        var succeeded = LatticeResponseArbitrator.TryArbitrateTruthQuestion(
            Meaning,
            candidates,
            out var result,
            out var error);

        Assert.False(succeeded);
        Assert.Null(result);
        Assert.Contains("incompatible", error, StringComparison.OrdinalIgnoreCase);
    }

    private static (string ResponderId, LatticeUtteranceResult Response) Candidate(
        string responderId,
        LatticeTruthValue truthValue,
        LatticeEvidence? supportingEvidence = null,
        LatticeEvidence? opposingEvidence = null,
        string? meaning = null)
    {
        var supporting = supportingEvidence is null
            ? ImmutableArray<LatticeEvidence>.Empty
            : ImmutableArray.Create(supportingEvidence!);
        var opposing = opposingEvidence is null
            ? ImmutableArray<LatticeEvidence>.Empty
            : ImmutableArray.Create(opposingEvidence!);

        return (
            responderId,
            new LatticeUtteranceResult(
                LatticeUtteranceResultKind.QuestionAnswered,
                Meaning: meaning ?? Meaning,
                TruthValue: truthValue,
                SupportingEvidence: supporting,
                OpposingEvidence: opposing));
    }

    private static LatticeEvidence Evidence(LatticeEvidencePolarity polarity, string sourceText) =>
        new(
            LatticeEvidenceKind.Asserted,
            polarity,
            ImmutableArray.Create(new LatticeEvidenceSource(
                LatticeKnowledgeSourceKind.UserAssertion,
                sourceText,
                null,
                null)),
            ImmutableArray<LatticeEvidence>.Empty);
}
