using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticPlanningValidationTests
{
    private static readonly GenerationLanguagePack Pack = LoadPack();

    [Theory]
    [InlineData("api-window-create")]
    [InlineData("api_clock_tick")]
    public void Accepts_valid_api_contract_identifiers(string contract)
    {
        var valid = SemanticPlanningValidation.TryRequireContract(contract, out var error);

        Assert.True(valid, error);
        Assert.Null(error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad.contract")]
    [InlineData("bad contract")]
    public void Rejects_invalid_api_contract_identifiers(string contract)
    {
        var valid = SemanticPlanningValidation.TryRequireContract(contract, out var error);

        Assert.False(valid);
        Assert.Contains("not a valid API contract identifier", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_api_contract_identifiers_exceeding_max_length()
    {
        var valid = SemanticPlanningValidation.TryRequireContract(new string('a', 129), out var error);

        Assert.False(valid);
        Assert.Contains("not a valid API contract identifier", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Checks_defined_and_expression_bound_names_for_availability()
    {
        var defined = new HashSet<string>(StringComparer.Ordinal) { "items" };
        var filter = new SemanticFilterExpression(
            "item",
            new SemanticNameExpression("items"),
            new SemanticBinaryExpression(
                SemanticExpressionOperator.GreaterThan,
                new SemanticNameExpression("item"),
                new SemanticNumberExpression("0")));

        Assert.True(SemanticPlanningValidation.TryRequireAvailable(filter, defined, out var filterError), filterError);

        var missing = new SemanticNameExpression("unknown_value");
        Assert.False(SemanticPlanningValidation.TryRequireAvailable(missing, defined, out var missingError));
        Assert.Contains("unknown_value", missingError, StringComparison.Ordinal);
        Assert.True(SemanticPlanningValidation.TryRequireAvailable(missing, defined, out var boundError, "unknown_value"), boundError);
    }

    [Fact]
    public void Validates_identifiers_and_qualified_names_against_pack_syntax()
    {
        Assert.True(SemanticPlanningValidation.TryRequireIdentifier("total_score", Pack, "variable", out var idError), idError);
        Assert.False(SemanticPlanningValidation.TryRequireIdentifier("1bad", Pack, "variable", out var badIdError));
        Assert.Contains("is not an identifier", badIdError, StringComparison.Ordinal);

        Assert.True(SemanticPlanningValidation.TryRequireQualifiedName("json.JSONDecodeError", Pack, "error type", out var qualified, out var qError), qError);
        Assert.Equal("json.JSONDecodeError", qualified);

        Assert.False(SemanticPlanningValidation.TryRequireQualifiedName("a.b.c.d.e", Pack, "error type", out _, out var tooDeepError));
        Assert.Contains("is not a name", tooDeepError, StringComparison.Ordinal);
    }

    private static GenerationLanguagePack LoadPack()
    {
        var loader = new GenerationLanguagePackLoader();
        Assert.True(loader.TryLoadEmbedded(out var packs, out var error), error);
        return packs["python"];
    }
}
