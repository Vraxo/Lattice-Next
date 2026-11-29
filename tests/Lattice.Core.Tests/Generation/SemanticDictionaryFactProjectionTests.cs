using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticDictionaryFactProjectionTests
{
    [Fact]
    public void Projects_declared_entries_before_dictionary_iteration()
    {
        var literal = Fact("program.declaration.dictionary", ("name", "inventory"), ("key", "item"), ("value", "quantity")) with
        {
            Collections = ImmutableDictionary<string, ImmutableArray<string>>.Empty
                .Add("keys", ["apples", "pears"])
                .Add("values", ["-2", "fresh"])
        };

        Assert.True(SemanticProgramFactMapper.TryCreate([literal], out var program, out var error), error);
        Assert.Collection(program!.Requirements,
            requirement =>
            {
                var assignment = Assert.IsType<AssignmentRequirement>(requirement);
                var map = Assert.IsType<SemanticMapLiteralExpression>(assignment.Value);
                Assert.Equal(new SemanticUnaryExpression(SemanticExpressionOperator.Negative, new SemanticNumberExpression("2")), map.Entries[0].Value);
                Assert.Equal(new SemanticTextExpression("fresh"), map.Entries[1].Value);
            },
            requirement => Assert.IsType<DictionaryIterationRequirement>(requirement));
    }

    [Fact]
    public void Complete_mapping_precedes_literal_even_when_policy_is_missing()
    {
        var mapping = Fact("program.mapping.dictionary", ("kind", "square"), ("item", "n"), ("parameter", "numbers"));
        var literal = Fact("program.declaration.dictionary");

        Assert.False(SemanticProgramFactMapper.TryCreate([literal, mapping], out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A dictionary mapping requires the declared sample-call policy.", error);
    }

    [Fact]
    public void Incomplete_mapping_falls_through_to_literal_validation()
    {
        var mapping = Fact("program.mapping.dictionary", ("kind", "square"));
        var literal = Fact("program.declaration.dictionary");

        Assert.False(SemanticProgramFactMapper.TryCreate([mapping, literal], out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A declared dictionary requires a name.", error);
    }

    [Fact]
    public void Rejects_misaligned_dictionary_entries()
    {
        var literal = Fact("program.declaration.dictionary", ("name", "inventory")) with
        {
            Collections = ImmutableDictionary<string, ImmutableArray<string>>.Empty
                .Add("keys", ["apples", "pears"])
                .Add("values", ["2"])
        };

        Assert.False(SemanticProgramFactMapper.TryCreate([literal], out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A declared dictionary needs one value per key.", error);
    }

    private static SequenceSemanticFact Fact(string id, params (string Key, string Value)[] values) =>
        new(id, values.ToImmutableDictionary(value => value.Key, value => value.Value));
}
