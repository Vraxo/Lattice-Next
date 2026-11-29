using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticStatementFactProjectionTests
{
    [Fact]
    public void Captured_output_fills_only_an_otherwise_empty_output_path()
    {
        var facts = ImmutableArray.Create(new SequenceSemanticFact("value.output", ImmutableDictionary<string, string>.Empty.Add("content", "Hello")));
        Assert.True(SemanticProgramFactMapper.TryCreate(facts, out var program, out var error), error);
        Assert.Equal(new OutputRequirement(new SemanticTextExpression("Hello")), Assert.Single(program!.Requirements));
    }

    [Fact]
    public void Rejects_untyped_output()
    {
        var fact = new SequenceSemanticFact("program.requirement.output", ImmutableDictionary<string, string>.Empty.Add("value", "hello"));
        Assert.False(SemanticProgramFactMapper.TryCreate([fact], out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A generic output requirement requires typed value expressions.", error);
    }

    [Fact]
    public void Rejects_unpaired_assignment()
    {
        var fact = new SequenceSemanticFact("program.assignment.target", ImmutableDictionary<string, string>.Empty.Add("name", "result"));
        Assert.False(SemanticProgramFactMapper.TryCreate([fact], out _, out var error));
        Assert.Equal("A generic assignment requires aligned variable names and typed value expressions.", error);
    }

    [Fact]
    public void Rejects_api_arguments_without_an_invocation()
    {
        var fact = new SequenceSemanticFact("program.requirement.api-arguments", ImmutableDictionary<string, string>.Empty);
        Assert.False(SemanticProgramFactMapper.TryCreate([fact], out _, out var error));
        Assert.Equal("API arguments and result names need a declared API invocation.", error);
    }
}
