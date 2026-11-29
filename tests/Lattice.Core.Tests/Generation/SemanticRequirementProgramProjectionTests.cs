using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticRequirementProgramProjectionTests
{
    [Fact]
    public void Orders_assignments_and_outputs_by_request_position()
    {
        var target = Fact("program.assignment.target") with
        {
            Collections = ImmutableDictionary<string, ImmutableArray<string>>.Empty.Add("name", ["first", "second"]),
            CollectionPositions = ImmutableDictionary<string, ImmutableArray<int>>.Empty.Add("name", [1, 5])
        };
        var values = Fact("program.assignment.value") with
        {
            ExpressionCollections = ImmutableDictionary<string, ImmutableArray<SemanticExpression>>.Empty.Add("value", [new SemanticNumberExpression("1"), new SemanticNumberExpression("2")]),
            CollectionPositions = ImmutableDictionary<string, ImmutableArray<int>>.Empty.Add("value", [2, 6])
        };
        var output = Fact("program.requirement.output") with
        {
            Expressions = ImmutableDictionary<string, SemanticExpression>.Empty.Add("value", new SemanticNameExpression("first")),
            CollectionPositions = ImmutableDictionary<string, ImmutableArray<int>>.Empty.Add("value", [3])
        };

        Assert.True(SemanticProgramFactMapper.TryCreate([target, values, output], out var program, out var error), error);
        Assert.Collection(program!.Requirements,
            requirement => Assert.Equal(new AssignmentRequirement("first", new SemanticNumberExpression("1")), requirement),
            requirement => Assert.Equal(new OutputRequirement(new SemanticNameExpression("first")), requirement),
            requirement => Assert.Equal(new AssignmentRequirement("second", new SemanticNumberExpression("2")), requirement));
    }

    [Fact]
    public void Rejects_closing_a_repetition_without_an_open_loop()
    {
        var fact = new SequenceSemanticFact("program.requirement.repetition-end", ImmutableDictionary<string, string>.Empty.Add("end", "end"));
        Assert.False(SemanticProgramFactMapper.TryCreate([fact], out var program, out var error));
        Assert.Null(program);
        Assert.Equal("An end-repetition marker requires an open repetition.", error);
    }

    [Fact]
    public void Rejects_uninitialized_fact_array_at_public_boundary()
    {
        Assert.False(SemanticProgramFactMapper.TryCreate(default, out var program, out var error));
        Assert.Null(program);
        Assert.Equal("Semantic program facts must be initialized.", error);
    }

    private static SequenceSemanticFact Fact(string id) => new(id, ImmutableDictionary<string, string>.Empty);
}
