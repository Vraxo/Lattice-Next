using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticFunctionFactProjectionTests
{
    [Fact]
    public void Declares_function_before_its_captured_call()
    {
        var declaration = Fact("program.requirement.function", ("name", "identity"), ("parameters", "value"));
        var result = Fact("program.requirement.function.result") with
        {
            Expressions = ImmutableDictionary<string, SemanticExpression>.Empty.Add("value", new SemanticNameExpression("value"))
        };
        var call = new SemanticFunctionCallExpression("identity", [new SemanticNumberExpression("3")]);
        var calls = Fact("program.requirement.function.call") with
        {
            Expressions = ImmutableDictionary<string, SemanticExpression>.Empty.Add("call", call)
        };

        Assert.True(SemanticProgramFactMapper.TryCreate([declaration, result, calls], out var program, out var error), error);
        Assert.Collection(program!.Requirements,
            requirement =>
            {
                var function = Assert.IsType<FunctionRequirement>(requirement);
                Assert.Equal("identity", function.Name);
                Assert.Equal(new ReturnRequirement(new SemanticNameExpression("value")), Assert.Single(function.Body));
            },
            requirement => Assert.Equal(new OutputRequirement(call), requirement));
    }

    [Fact]
    public void Rejects_calls_to_undeclared_functions()
    {
        var declaration = Fact("program.requirement.function", ("name", "identity"), ("parameters", "value"));
        var result = Fact("program.requirement.function.result") with
        {
            Expressions = ImmutableDictionary<string, SemanticExpression>.Empty.Add("value", new SemanticNameExpression("value"))
        };
        var calls = Fact("program.requirement.function.call") with
        {
            Expressions = ImmutableDictionary<string, SemanticExpression>.Empty.Add("call", new SemanticFunctionCallExpression("other", []))
        };

        Assert.False(SemanticProgramFactMapper.TryCreate([declaration, result, calls], out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A generic function call must call one of the declared functions.", error);
    }

    [Fact]
    public void Rejects_function_keyword_without_a_declaration()
    {
        Assert.False(SemanticProgramFactMapper.TryCreate([Fact("program.function")], out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A request that declares a function is planned only when its declaration is captured.", error);
    }

    private static SequenceSemanticFact Fact(string id, params (string Key, string Value)[] values) =>
        new(id, values.ToImmutableDictionary(value => value.Key, value => value.Value));
}
