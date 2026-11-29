using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticLoopFactProjectionTests
{
    [Fact]
    public void Projects_counted_range_and_its_output()
    {
        var fact = Fact("program.range-loop", ("item", "number"), ("start", "1"), ("end", "6"));
        Assert.True(SemanticProgramFactMapper.TryCreate([fact], out var program, out var error), error);
        var loop = Assert.IsType<IterationRequirement>(Assert.Single(program!.Requirements));
        Assert.Equal("number", loop.ItemName);
        Assert.Equal(new SemanticRangeExpression(new SemanticNumberExpression("1"), new SemanticNumberExpression("6")), loop.Source);
        Assert.Equal(new OutputRequirement(new SemanticNameExpression("number")), Assert.Single(loop.Body));
    }

    [Fact]
    public void Invalid_parity_takes_precedence_over_an_otherwise_valid_range()
    {
        var range = Fact("program.range-loop", ("item", "number"), ("start", "1"), ("end", "6"));
        var parity = Fact("program.parity-filter", ("parity", "unknown"));
        Assert.False(SemanticProgramFactMapper.TryCreate([range, parity], out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A parity filter requires the parity it selects for.", error);
    }

    [Fact]
    public void Rejects_range_without_all_bounds()
    {
        var fact = Fact("program.range-loop", ("item", "number"), ("start", "1"));
        Assert.False(SemanticProgramFactMapper.TryCreate([fact], out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A counted loop requires one item name, a start value, and an exclusive end value.", error);
    }

    private static SequenceSemanticFact Fact(string id, params (string Key, string Value)[] values) =>
        new(id, values.ToImmutableDictionary(value => value.Key, value => value.Value));
}
