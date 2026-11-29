using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticFileFactProjectionTests
{
    [Fact]
    public void Projects_file_line_count_from_scalar_values_in_order()
    {
        var fact = Fact("program.requirement.file-lines",
            ("path", "input.txt"), ("stream", "input_file"), ("item", "line"), ("counter", "count"));

        Assert.True(SemanticProgramFactMapper.TryCreate([fact], out var program, out var error), error);
        Assert.NotNull(program);
        Assert.Collection(program.Requirements,
            requirement => Assert.Equal(new AssignmentRequirement("count", new SemanticNumberExpression("0")), requirement),
            requirement =>
            {
                var read = Assert.IsType<FileReadRequirement>(requirement);
                var loop = Assert.IsType<IterationRequirement>(Assert.Single(read.Body));
                var condition = Assert.IsType<ConditionalRequirement>(Assert.Single(loop.Body));
                Assert.IsType<AugmentedAssignmentRequirement>(Assert.Single(condition.ThenRequirements));
            },
            requirement => Assert.Equal(new OutputRequirement(new SemanticNameExpression("count")), requirement));
    }

    [Fact]
    public void Serialization_is_validated_before_directory_and_file_line_facts()
    {
        var facts = ImmutableArray.Create(
            Fact("program.requirement.file-lines"),
            Fact("program.requirement.directory-listing"),
            Fact("program.requirement.serialization-round-trip"));

        Assert.False(SemanticProgramFactMapper.TryCreate(facts, out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A serialization round trip requires exactly one 'records' value.", error);
    }

    [Fact]
    public void Directory_is_validated_before_file_lines()
    {
        var facts = ImmutableArray.Create(
            Fact("program.requirement.file-lines"),
            Fact("program.requirement.directory-listing"));

        Assert.False(SemanticProgramFactMapper.TryCreate(facts, out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A directory listing requires a 'directory' value.", error);
    }

    [Fact]
    public void Captured_collection_takes_precedence_over_scalar_value()
    {
        var fact = Fact("program.requirement.file-lines",
            ("path", "input.txt"), ("stream", "input_file"), ("item", "line"), ("counter", "count")) with
        {
            Collections = ImmutableDictionary<string, ImmutableArray<string>>.Empty.Add("path", [])
        };

        Assert.False(SemanticProgramFactMapper.TryCreate([fact], out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A file line count requires one path, stream name, line name, and counter name.", error);
    }

    private static SequenceSemanticFact Fact(string id, params (string Key, string Value)[] values) =>
        new(id, values.ToImmutableDictionary(value => value.Key, value => value.Value));
}
