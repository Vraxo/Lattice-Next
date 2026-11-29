using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticSortFactProjectionTests
{
    [Fact]
    public void Multi_field_sort_takes_precedence_over_record_sort_even_when_it_fails()
    {
        var facts = ImmutableArray.Create(
            SortFact("program.sort.records", "records"),
            SortFact("program.sort.fields", "fields"));

        Assert.False(SemanticProgramFactMapper.TryCreate(facts, out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A several-key record sort requires the declared sample policy.", error);
    }

    [Theory]
    [InlineData("wrong")]
    [InlineData(null)]
    public void Incomplete_multi_field_sort_allows_record_sort_to_be_selected(string? kind)
    {
        var facts = ImmutableArray.Create(
            SortFact("program.sort.fields", kind),
            SortFact("program.sort.records", " records "));

        Assert.False(SemanticProgramFactMapper.TryCreate(facts, out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A record sort requires the declared sample sort policy.", error);
    }

    [Fact]
    public void Sort_kind_matching_is_case_sensitive()
    {
        var facts = ImmutableArray.Create(SortFact("program.sort.records", "Records"));

        Assert.False(SemanticProgramFactMapper.TryCreate(facts, out var program, out var error));
        Assert.Null(program);
        Assert.Equal("No supported generic scalar program requirements were found.", error);
    }

    private static SequenceSemanticFact SortFact(string id, string? kind) =>
        new(id, kind is null
            ? ImmutableDictionary<string, string>.Empty
            : ImmutableDictionary<string, string>.Empty.Add("kind", kind));
}
