using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticCollectionFactProjectionTests
{
    [Fact]
    public void Filter_precedes_grouped_aggregation_and_reports_missing_signature()
    {
        var facts = ImmutableArray.Create(Fact("program.record-aggregation"), Fact("program.collection-filter"));
        Assert.False(SemanticProgramFactMapper.TryCreate(facts, out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A collection filter requires the names and the comparison its function uses.", error);
    }

    [Fact]
    public void Filter_validates_comparison_before_sample_policy()
    {
        var signature = new SequenceSemanticFact("program.collection-filter.signature", ImmutableDictionary<string, string>.Empty
            .Add("name", "filter_values").Add("parameter", "values").Add("item", "item"));
        var facts = ImmutableArray.Create(Fact("program.collection-filter"), signature, Fact("program.collection-filter.comparison"));
        Assert.False(SemanticProgramFactMapper.TryCreate(facts, out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A collection filter requires the comparison its predicate makes.", error);
    }

    [Fact]
    public void Grouped_aggregation_requires_sample_policy()
    {
        Assert.False(SemanticProgramFactMapper.TryCreate([Fact("program.record-aggregation")], out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A grouped record total requires the declared sample policy.", error);
    }

    private static SequenceSemanticFact Fact(string id) => new(id, ImmutableDictionary<string, string>.Empty);
}
