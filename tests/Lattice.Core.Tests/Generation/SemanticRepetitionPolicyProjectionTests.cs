using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticRepetitionPolicyProjectionTests
{
    [Fact]
    public void Hook_adds_factory_before_loop_and_consumer_inside_it()
    {
        var hook = Fact("program.requirement.repetition-hook", ("factory", "factory"), ("contract", "consume"), ("resource", "handle")) with
        {
            Expressions = ImmutableDictionary<string, SemanticExpression>.Empty.Add("value", new SemanticNumberExpression("5"))
        };
        var loop = new IterationRequirement("item", new SemanticRangeExpression(new SemanticNumberExpression("0"), new SemanticNumberExpression("2")), []);
        var input = new SemanticProgram([loop]);

        Assert.True(SemanticRepetitionPolicyProjector.TryApplyRepetitionHook([hook], input, out var output, out var error), error);
        Assert.Collection(output.Requirements,
            requirement => Assert.Equal(new AssignmentRequirement("handle", new SemanticApiExpression("factory")), requirement),
            requirement =>
            {
                var repeated = Assert.IsType<IterationRequirement>(requirement);
                var call = Assert.IsType<CallRequirement>(Assert.Single(repeated.Body));
                Assert.Equal("consume", call.ApiContract);
            });
        Assert.Empty(loop.Body);
    }

    [Fact]
    public void Hook_rejects_ambiguous_repetition()
    {
        var hook = Fact("program.requirement.repetition-hook", ("factory", "factory"), ("contract", "consume"), ("resource", "handle")) with
        {
            Expressions = ImmutableDictionary<string, SemanticExpression>.Empty.Add("value", new SemanticNumberExpression("5"))
        };
        var input = new SemanticProgram([]);
        Assert.False(SemanticRepetitionPolicyProjector.TryApplyRepetitionHook([hook], input, out var output, out var error));
        Assert.Same(input, output);
        Assert.Equal("A repetition hook requires exactly one unambiguous top-level repetition.", error);
    }

    [Fact]
    public void Cancellation_requires_all_policy_fields()
    {
        var input = new SemanticProgram([]);
        Assert.False(SemanticRepetitionPolicyProjector.TryApplyRepetitionCancellation(
            [Fact("program.requirement.repetition-cancellation")], input, out var output, out var error));
        Assert.Same(input, output);
        Assert.Equal("A cancellation policy requires one source, member, signal, cleanup, item and flag.", error);
    }

    private static SequenceSemanticFact Fact(string id, params (string Key, string Value)[] values) =>
        new(id, values.ToImmutableDictionary(value => value.Key, value => value.Value));
}
