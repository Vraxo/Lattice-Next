using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticClassFactProjectionTests
{
    [Fact]
    public void Projects_class_method_guards_updates_and_returns_in_order()
    {
        var facts = ImmutableArray.Create(
            Fact("program.requirement.class", ("name", "bank account"), ("instance", "account")),
            Fact("program.requirement.class.field", ("field", "balance")),
            Fact("program.requirement.class.method", ("method", "withdraw"), ("parameter", "amount"), ("result", "Boolean")),
            Fact("program.requirement.class.method.guard", ("method", "withdraw"), ("left", "amount"), ("right", "balance"), ("operator", "GreaterThan"), ("value", "false")),
            Fact("program.requirement.class.method.update", ("method", "withdraw"), ("field", "balance"), ("operator", "Subtract"), ("value", "amount")),
            Fact("program.requirement.class.method.result", ("method", "withdraw"), ("value", "true")));

        Assert.True(SemanticProgramFactMapper.TryCreate(facts, out var program, out var error), error);
        var declaration = Assert.IsType<ClassRequirement>(Assert.Single(program!.Requirements));
        Assert.Equal("BankAccount", declaration.Name);
        Assert.Equal("account", declaration.InstanceName);
        Assert.Equal(new ClassField("balance", new SemanticNameExpression("balance")), Assert.Single(declaration.Fields));
        var method = Assert.Single(declaration.Methods);
        Assert.Equal("withdraw", method.Name);
        Assert.Collection(method.Body,
            statement => Assert.IsType<ConditionalChainRequirement>(statement),
            statement => Assert.Equal(new AugmentedAssignmentRequirement(
                new SemanticMemberAccessExpression(new SemanticNameExpression("account"), "balance"),
                SemanticExpressionOperator.Subtract,
                new SemanticNameExpression("amount")), statement),
            statement => Assert.Equal(new ReturnRequirement(new SemanticBooleanExpression(true)), statement));
    }

    [Fact]
    public void Rejects_multiple_class_declarations_before_validating_their_contents()
    {
        var facts = ImmutableArray.Create(
            Fact("program.requirement.class"),
            Fact("program.requirement.class"));

        Assert.False(SemanticProgramFactMapper.TryCreate(facts, out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A generic program declares one class per request.", error);
    }

    [Fact]
    public void Rejects_unaligned_field_initializers()
    {
        var fields = Fact("program.requirement.class.field", ("initial", "0")) with
        {
            Collections = ImmutableDictionary<string, ImmutableArray<string>>.Empty.Add("field", ["first", "second"])
        };
        var facts = ImmutableArray.Create(Fact("program.requirement.class", ("name", "account")), fields);

        Assert.False(SemanticProgramFactMapper.TryCreate(facts, out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A generic class field requires one initial value per declared field.", error);
    }

    private static SequenceSemanticFact Fact(string id, params (string Key, string Value)[] values) =>
        new(id, values.ToImmutableDictionary(value => value.Key, value => value.Value));
}
