using System.Collections.Immutable;
using Lattice.Client;
using Xunit;

namespace Lattice.Runtime.Tests;

public sealed class LatticeResponseValidatorTests
{
    private const string Meaning = "ask(is-a(tope, fish))";

    [Fact]
    public void Accepts_a_true_answer_with_positive_sourced_evidence()
    {
        var response = Response(
            LatticeTruthValue.True,
            supportingEvidence: Evidence(LatticeEvidencePolarity.Positive, "Tope is a fish."));

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.True(succeeded, error);
    }

    [Fact]
    public void Accepts_a_false_answer_with_negative_sourced_evidence()
    {
        var response = Response(
            LatticeTruthValue.False,
            opposingEvidence: Evidence(LatticeEvidencePolarity.Negative, "Tope is not a fish."));

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.True(succeeded, error);
    }

    [Fact]
    public void Accepts_both_when_both_evidence_polarities_are_present()
    {
        var response = Response(
            LatticeTruthValue.Both,
            supportingEvidence: Evidence(LatticeEvidencePolarity.Positive, "Tope is a fish."),
            opposingEvidence: Evidence(LatticeEvidencePolarity.Negative, "Tope is not a fish."));

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.True(succeeded, error);
    }

    [Fact]
    public void Accepts_unknown_without_message_or_evidence()
    {
        var response = Response(LatticeTruthValue.Unknown);

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.True(succeeded, error);
    }

    [Fact]
    public void Accepts_a_narrative_answer_with_sourced_evidence()
    {
        var response = new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            "A fish is an aquatic vertebrate.",
            Meaning,
            SupportingEvidence: ImmutableArray.Create(Evidence(LatticeEvidencePolarity.Positive, "Fish are aquatic vertebrates.")));

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.True(succeeded, error);
    }

    [Fact]
    public void Accepts_evidence_whose_provenance_is_carried_by_its_premises()
    {
        var evidence = new LatticeEvidence(
            LatticeEvidenceKind.Derived,
            LatticeEvidencePolarity.Positive,
            ImmutableArray<LatticeEvidenceSource>.Empty,
            ImmutableArray.Create(Evidence(LatticeEvidencePolarity.Positive, "Tope is an animal.")));

        var response = new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            "Tope is a fish.",
            Meaning,
            SupportingEvidence: ImmutableArray.Create(evidence));

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.True(succeeded, error);
    }

    [Fact]
    public void Rejects_a_response_for_a_different_question()
    {
        var response = Response(
            LatticeTruthValue.True,
            supportingEvidence: Evidence(LatticeEvidencePolarity.Positive, "Tope is a fish."),
            meaning: "ask(is-a(rope, fish))");

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.False(succeeded);
        Assert.Contains("expected question", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_a_non_question_result()
    {
        var response = new LatticeUtteranceResult(
            LatticeUtteranceResultKind.InformationUnavailable,
            "No information is available.",
            Meaning);

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.False(succeeded);
        Assert.Contains("expected question", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_a_truth_value_without_its_required_evidence()
    {
        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            Response(LatticeTruthValue.True),
            out var error);

        Assert.False(succeeded);
        Assert.Contains("sourced evidence", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_evidence_with_the_wrong_polarity()
    {
        var response = Response(
            LatticeTruthValue.True,
            supportingEvidence: Evidence(LatticeEvidencePolarity.Negative, "Tope is not a fish."));

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.False(succeeded);
        Assert.Contains("sourced evidence", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_evidence_without_a_source_or_sourced_premise()
    {
        var evidence = new LatticeEvidence(
            LatticeEvidenceKind.Derived,
            LatticeEvidencePolarity.Positive,
            ImmutableArray<LatticeEvidenceSource>.Empty,
            ImmutableArray<LatticeEvidence>.Empty);
        var response = Response(
            LatticeTruthValue.True,
            supportingEvidence: evidence);

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.False(succeeded);
        Assert.Contains("sourced evidence", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_a_narrative_answer_without_evidence()
    {
        var response = new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            "Tope is a fish.",
            Meaning);

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.False(succeeded);
        Assert.Contains("sourced evidence", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_a_narrative_answer_without_a_message()
    {
        var response = new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            Meaning: Meaning,
            SupportingEvidence: ImmutableArray.Create(Evidence(LatticeEvidencePolarity.Positive, "Tope is a fish.")));

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.False(succeeded);
        Assert.Contains("message", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_an_unknown_truth_value_with_a_substantive_message()
    {
        var response = new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            "Tope is a fish.",
            Meaning,
            TruthValue: LatticeTruthValue.Unknown);

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.False(succeeded);
        Assert.Contains("unknown truth value", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_an_answer_that_contains_a_generated_artifact()
    {
        var response = new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            "Tope is a fish.",
            Meaning,
            SupportingEvidence: ImmutableArray.Create(Evidence(LatticeEvidencePolarity.Positive, "Tope is a fish.")))
        {
            GeneratedArtifact = new LatticeGeneratedArtifact("answer.py", "python", "print('fish')")
        };

        var succeeded = LatticeResponseValidator.TryValidateQuestionAnswer(
            Meaning,
            response,
            out var error);

        Assert.False(succeeded);
        Assert.Contains("expected question", error!, StringComparison.OrdinalIgnoreCase);
    }

    private static LatticeUtteranceResult Response(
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

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            Meaning: meaning ?? Meaning,
            TruthValue: truthValue,
            SupportingEvidence: supporting,
            OpposingEvidence: opposing);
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
