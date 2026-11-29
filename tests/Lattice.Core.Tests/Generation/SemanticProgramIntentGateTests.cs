using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticProgramIntentGateTests
{
    [Fact]
    public void Rejects_deferred_loop_fact_when_requirements_do_not_iterate()
    {
        var facts = ImmutableArray.Create(Fact("program.loop"));
        var program = new SemanticProgram([
            new OutputRequirement(new SemanticNumberExpression("1"))
        ]);

        var valid = SemanticProgramIntentGate.TryValidateIntent(facts, program, out var error);

        Assert.False(valid);
        Assert.Equal("The request describes a capability that is not planned by the scalar program planner.", error);
    }

    [Fact]
    public void Accepts_loop_fact_when_requirements_already_carry_iteration()
    {
        var facts = ImmutableArray.Create(Fact("program.loop"));
        var program = new SemanticProgram([
            new IterationRequirement(
                "item",
                new SemanticNameExpression("items"),
                [new OutputRequirement(new SemanticNameExpression("item"))])
        ]);

        var valid = SemanticProgramIntentGate.TryValidateIntent(facts, program, out var error);

        Assert.True(valid, error);
        Assert.Null(error);
    }

    [Fact]
    public void Rejects_unmapped_arithmetic_intent_when_no_declared_intent_exists()
    {
        var facts = ImmutableArray.Create(Fact("program.arithmetic"));
        var program = new SemanticProgram([
            new AssignmentRequirement("total", new SemanticNumberExpression("1"))
        ]);

        var valid = SemanticProgramIntentGate.TryValidateIntent(facts, program, out var error);

        Assert.False(valid);
        Assert.Equal("The request expresses an output or arithmetic intent that its requirements do not carry.", error);
    }

    [Fact]
    public void Accepts_arithmetic_intent_when_nested_block_carries_output()
    {
        var facts = ImmutableArray.Create(Fact("program.arithmetic"));
        var program = new SemanticProgram([
            new ConditionalRequirement(
                new SemanticBooleanExpression(true),
                [new OutputRequirement(new SemanticNameExpression("total"))],
                [])
        ]);

        var valid = SemanticProgramIntentGate.TryValidateIntent(facts, program, out var error);

        Assert.True(valid, error);
        Assert.Null(error);
    }

    private static SequenceSemanticFact Fact(string id) =>
        new(id, ImmutableDictionary<string, string>.Empty);
}
