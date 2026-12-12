using Xunit;
using Lattice.Runtime;

namespace Lattice.Runtime.Tests;

public sealed class EnglishSentenceRealizerTests
{
    [Fact]
    public void Realizes_a_copular_clause_from_nested_noun_phrases()
    {
        var clause = new EnglishCopularClause(
            new EnglishNounPhrase("Tope", EnglishDeterminer.None),
            new EnglishNounPhrase(
                "species",
                EnglishDeterminer.Indefinite,
                OfComplement: new EnglishNounPhrase("fish", EnglishDeterminer.None)));

        var result = EnglishSentenceRealizer.Realize(clause);

        Assert.Equal("Tope is a species of fish.", result);
    }

    [Theory]
    [InlineData("animal", "Eagle is an animal.")]
    [InlineData("user", "Eagle is a user.")]
    [InlineData("honest person", "Eagle is an honest person.")]
    [InlineData("university student", "Eagle is a university student.")]
    public void Selects_an_indefinite_article_from_the_noun_phrase_head(
        string head,
        string expected)
    {
        var clause = new EnglishCopularClause(
            new EnglishNounPhrase("Eagle", EnglishDeterminer.None),
            new EnglishNounPhrase(head, EnglishDeterminer.Indefinite));

        Assert.Equal(expected, EnglishSentenceRealizer.Realize(clause));
    }

    [Fact]
    public void Selects_the_copula_from_subject_number()
    {
        var clause = new EnglishCopularClause(
            new EnglishNounPhrase(
                "Cats",
                EnglishDeterminer.None,
                EnglishGrammaticalNumber.Plural),
            new EnglishNounPhrase(
                "mammals",
                EnglishDeterminer.None,
                EnglishGrammaticalNumber.Plural));

        Assert.Equal("Cats are mammals.", EnglishSentenceRealizer.Realize(clause));
    }

    [Fact]
    public void Realizes_negation_as_a_grammatical_feature()
    {
        var clause = new EnglishCopularClause(
            new EnglishNounPhrase("animal", EnglishDeterminer.Definite),
            new EnglishNounPhrase(
                "species",
                EnglishDeterminer.Indefinite,
                OfComplement: new EnglishNounPhrase("fish", EnglishDeterminer.None)),
            IsNegative: true);

        Assert.Equal("The animal is not a species of fish.", EnglishSentenceRealizer.Realize(clause));
    }
}
