using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class NameValidatorTests
{
    private static readonly GenerationLanguagePack Pack = LoadPack();

    [Theory]
    [InlineData("api-window-create")]
    [InlineData("api_clock_tick")]
    public void Accepts_valid_api_contract_identifiers(string contract)
    {
        var valid = NameValidator.TryRequireContract(contract, out var error);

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
        var valid = NameValidator.TryRequireContract(contract, out var error);

        Assert.False(valid);
        Assert.Contains("not a valid API contract identifier", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_api_contract_identifiers_exceeding_max_length()
    {
        var valid = NameValidator.TryRequireContract(new string('a', 129), out var error);

        Assert.False(valid);
        Assert.Contains("not a valid API contract identifier", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validates_identifiers_and_qualified_names_against_pack_syntax()
    {
        Assert.True(NameValidator.TryRequireIdentifier("total_score", Pack, "variable", out var idError), idError);
        Assert.False(NameValidator.TryRequireIdentifier("1bad", Pack, "variable", out var badIdError));
        Assert.Contains("is not an identifier", badIdError, StringComparison.Ordinal);

        Assert.True(NameValidator.TryRequireQualifiedName("json.JSONDecodeError", Pack, "error type", out var qualified, out var qError), qError);
        Assert.Equal("json.JSONDecodeError", qualified);

        Assert.False(NameValidator.TryRequireQualifiedName("a.b.c.d.e", Pack, "error type", out _, out var tooDeepError));
        Assert.Contains("is not a name", tooDeepError, StringComparison.Ordinal);
    }

    private static GenerationLanguagePack LoadPack()
    {
        var loader = new GenerationLanguagePackLoader();
        Assert.True(loader.TryLoadEmbedded(out var packs, out var error), error);
        return packs["python"];
    }
}
