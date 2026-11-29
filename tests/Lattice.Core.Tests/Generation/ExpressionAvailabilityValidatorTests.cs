using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class ExpressionAvailabilityValidatorTests
{
    [Fact]
    public void Allows_defined_and_expression_bound_names()
    {
        var defined = new HashSet<string>(StringComparer.Ordinal) { "items" };
        var filter = new SemanticFilterExpression(
            "item",
            new SemanticNameExpression("items"),
            new SemanticBinaryExpression(
                SemanticExpressionOperator.GreaterThan,
                new SemanticNameExpression("item"),
                new SemanticNumberExpression("0")));

        var valid = ExpressionAvailabilityValidator.TryRequireAvailable(filter, defined, out var error);

        Assert.True(valid, error);
        Assert.Null(error);
    }

    [Fact]
    public void Rejects_undefined_names_unless_bound_by_the_enclosing_requirement()
    {
        var defined = new HashSet<string>(StringComparer.Ordinal) { "items" };
        var missing = new SemanticNameExpression("unknown_value");

        Assert.False(ExpressionAvailabilityValidator.TryRequireAvailable(missing, defined, out var error));
        Assert.Contains("unknown_value", error, StringComparison.Ordinal);

        Assert.True(
            ExpressionAvailabilityValidator.TryRequireAvailable(missing, defined, out var boundError, "unknown_value"),
            boundError);
    }
}
