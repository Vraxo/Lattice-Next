using Lattice.Client;
using Xunit;

namespace Lattice.Runtime.Tests;

public sealed class LatticeRuntimeResponseArbitrationTests
{
    [Fact]
    public async Task Preserves_foundational_support_and_conflicting_session_evidence()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync();

        var assertion = await session.SubmitAsync("Tope is not a fish.");
        Assert.Equal(
            LatticeUtteranceResultKind.StatementStored,
            Assert.Single(assertion.Utterances).Kind);

        var result = await session.SubmitAsync("Is Tope a fish?");
        var answer = Assert.Single(result.Utterances);

        Assert.Equal(LatticeUtteranceResultKind.QuestionAnswered, answer.Kind);
        Assert.Equal(LatticeTruthValue.Both, answer.TruthValue);
        Assert.Contains(
            answer.SupportingEvidence,
            evidence => evidence.Sources.Any(source =>
                source.SourceId == "core-world-model:relation:tope:instance-of:fish"));
        Assert.Contains(
            answer.OpposingEvidence,
            evidence => evidence.Polarity == LatticeEvidencePolarity.Negative &&
                evidence.Sources.Any(source =>
                    source.SourceText == "Tope is not a fish."));
    }

    [Fact]
    public async Task Combines_agreeing_foundational_and_session_evidence()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync();

        var assertion = await session.SubmitAsync("Tope is a fish.");
        Assert.Equal(
            LatticeUtteranceResultKind.StatementStored,
            Assert.Single(assertion.Utterances).Kind);

        var result = await session.SubmitAsync("Is Tope a fish?");
        var answer = Assert.Single(result.Utterances);

        Assert.Equal(LatticeTruthValue.True, answer.TruthValue);
        Assert.Contains(
            answer.SupportingEvidence,
            evidence => evidence.Sources.Any(source =>
                source.SourceId == "core-world-model:relation:tope:instance-of:fish"));
        Assert.Contains(
            answer.SupportingEvidence,
            evidence => evidence.Sources.Any(source =>
                source.SourceText == "Tope is a fish."));
        Assert.Empty(answer.OpposingEvidence);
    }
}
