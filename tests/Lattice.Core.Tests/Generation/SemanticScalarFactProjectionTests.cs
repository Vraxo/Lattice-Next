using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticScalarFactProjectionTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("eleven")]
    [InlineData("")]
    public void Rejects_invalid_number_quantities(string count)
    {
        var fact = Fact("program.declaration.numbers", ("count", count));
        Assert.False(SemanticProgramFactMapper.TryCreate([fact], out var program, out var error));
        Assert.Null(program);
        Assert.Equal("A number declaration requires a quantity.", error);
    }

    [Theory]
    [InlineData("two")]
    [InlineData("2")]
    public void Accepts_word_and_numeric_quantities_before_checking_sample_data(string count)
    {
        var fact = Fact("program.declaration.numbers", ("count", count));
        Assert.False(SemanticProgramFactMapper.TryCreate([fact], out _, out var error));
        Assert.Equal("A number declaration needs declared example values and ordinal names.", error);
    }

    [Fact]
    public void Sign_classification_requires_all_labels()
    {
        var fact = Fact("program.classification.sign", ("positive", "yes"), ("negative", "no"));
        Assert.False(SemanticProgramFactMapper.TryCreate([fact], out _, out var error));
        Assert.Equal("A sign classification requires one label per branch.", error);
    }

    private static SequenceSemanticFact Fact(string id, params (string Key, string Value)[] values) =>
        new(id, values.ToImmutableDictionary(value => value.Key, value => value.Value));
}
