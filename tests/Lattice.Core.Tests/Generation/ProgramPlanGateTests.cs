using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class ProgramPlanGateTests
{
    [Fact]
    public void Defers_loop_fact_when_requirements_do_not_iterate()
    {
        var facts = ImmutableArray.Create(Fact("program.loop"));
        var program = new SemanticProgram([
            new OutputRequirement(new SemanticNumberExpression("1"))
        ]);

        Assert.True(ProgramPlanGate.HasDeferredProgramIntent(facts, program));
    }

    [Fact]
    public void Allows_loop_fact_when_requirements_already_carry_iteration()
    {
        var facts = ImmutableArray.Create(Fact("program.loop"));
        var program = new SemanticProgram([
            new IterationRequirement(
                "item",
                new SemanticNameExpression("items"),
                [new OutputRequirement(new SemanticNameExpression("item"))])
        ]);

        Assert.False(ProgramPlanGate.HasDeferredProgramIntent(facts, program));
    }

    [Fact]
    public void Detects_unmapped_arithmetic_intent_when_no_declared_intent_exists()
    {
        var facts = ImmutableArray.Create(Fact("program.arithmetic"));
        var program = new SemanticProgram([
            new AssignmentRequirement("total", new SemanticNumberExpression("1"))
        ]);

        Assert.True(ProgramPlanGate.HasUnmappedScalarIntent(facts));
        Assert.False(ProgramPlanGate.CarriesDeclaredIntent(program.Requirements));
    }

    [Fact]
    public void Recognizes_declared_intent_inside_nested_conditional_blocks()
    {
        var program = new SemanticProgram([
            new ConditionalRequirement(
                new SemanticBooleanExpression(true),
                [new OutputRequirement(new SemanticNameExpression("total"))],
                [])
        ]);

        Assert.True(ProgramPlanGate.CarriesDeclaredIntent(program.Requirements));
    }

    private static SequenceSemanticFact Fact(string id) =>
        new(id, ImmutableDictionary<string, string>.Empty);
}
