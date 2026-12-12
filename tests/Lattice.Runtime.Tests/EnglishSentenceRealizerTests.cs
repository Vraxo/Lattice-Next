using Xunit;
using Lattice.Runtime;

namespace Lattice.Runtime.Tests;

public sealed class EnglishSentenceRealizerTests
{
    [Theory]
    [InlineData("physical component", "physical components")]
    [InlineData("city", "cities")]
    [InlineData("species", "species")]
    [InlineData("child", "children")]
    [InlineData("sound event", "sound events")]
    public void Pluralizes_type_labels_for_appositive_classification(
        string singular,
        string plural)
    {
        Assert.Equal(plural, SemanticResponseFormatting.PluralizeType(singular));
    }

    [Fact]
    public void Realizes_nested_relative_clauses_from_noun_phrase_structure()
    {
        var boundary = new EnglishNounPhrase(
            "closed boundary",
            EnglishDeterminer.Indefinite,
            RelativeClause: new EnglishRelativeClause(
            [
                new EnglishVerbPredicate(
                    "contains",
                    new EnglishNounPhrase("line segment", EnglishDeterminer.Indefinite)),
                new EnglishVerbPredicate(
                    "contains",
                    new EnglishNounPhrase(
                        "elements",
                        EnglishDeterminer.None,
                        EnglishGrammaticalNumber.Plural,
                        OfComplement: new EnglishNounPhrase("type line segment", EnglishDeterminer.None)),
                    Adverb: "only")
            ]));
        var clause = new EnglishCopularClause(
            new EnglishNounPhrase("polygon", EnglishDeterminer.Indefinite),
            new EnglishNounPhrase(
                "plane figure",
                EnglishDeterminer.Indefinite,
                RelativeClause: new EnglishRelativeClause(
                [
                    new EnglishVerbPredicate("has", boundary)
                ])));

        Assert.Equal(
            "A polygon is a plane figure that has a closed boundary that contains a line segment and contains only elements of type line segment.",
            EnglishSentenceRealizer.Realize(clause));
    }

    [Fact]
    public void Uses_or_for_alternative_relative_predicates()
    {
        var phrase = new EnglishNounPhrase(
            "shape",
            EnglishDeterminer.Indefinite,
            RelativeClause: new EnglishRelativeClause(
            [
                new EnglishVerbPredicate(
                    "has",
                    new EnglishNounPhrase("three sides", EnglishDeterminer.None)),
                new EnglishVerbPredicate(
                    "has",
                    new EnglishNounPhrase("four sides", EnglishDeterminer.None))
            ],
            EnglishConjunction.Or));
        var clause = new EnglishCopularClause(
            new EnglishNounPhrase("geometric object", EnglishDeterminer.Indefinite),
            phrase);

        Assert.Equal(
            "A geometric object is a shape that has three sides or has four sides.",
            EnglishSentenceRealizer.Realize(clause));
    }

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
    public void Realizes_a_copular_clause_with_coordinated_complements()
    {
        var complement = EnglishNounPhrase.Coordinate(
        [
            new EnglishNounPhrase("musical instrument", EnglishDeterminer.Indefinite),
            new EnglishNounPhrase("keyboard instrument", EnglishDeterminer.Indefinite)
        ]);
        var clause = new EnglishCopularClause(
            new EnglishNounPhrase("Piano", EnglishDeterminer.None),
            complement);

        Assert.Equal(
            "Piano is a musical instrument and a keyboard instrument.",
            EnglishSentenceRealizer.Realize(clause));
    }

    [Fact]
    public void Uses_serial_comma_when_realizing_three_coordinated_complements()
    {
        var complement = EnglishNounPhrase.Coordinate(
        [
            new EnglishNounPhrase("string instrument", EnglishDeterminer.Indefinite),
            new EnglishNounPhrase("keyboard instrument", EnglishDeterminer.Indefinite),
            new EnglishNounPhrase("percussion instrument", EnglishDeterminer.Indefinite)
        ]);
        var clause = new EnglishCopularClause(
            new EnglishNounPhrase("Piano", EnglishDeterminer.None),
            complement);

        Assert.Equal(
            "Piano is a string instrument, a keyboard instrument, and a percussion instrument.",
            EnglishSentenceRealizer.Realize(clause));
    }

    [Fact]
    public void Realizes_an_active_relation_from_subject_verb_and_object()
    {
        var clause = new EnglishVerbClause(
            new EnglishNounPhrase("Steve Urkel", EnglishDeterminer.None),
            "appears in",
            new EnglishNounPhrase("Family Matters", EnglishDeterminer.None));

        Assert.Equal(
            "Steve Urkel appears in Family Matters.",
            EnglishSentenceRealizer.Realize(clause));
    }

    [Fact]
    public void Realizes_a_relation_with_multiple_targets_from_coordinated_noun_phrases()
    {
        var targets = EnglishNounPhrase.Coordinate(
        [
            new EnglishNounPhrase("piano hammers", EnglishDeterminer.Definite),
            new EnglishNounPhrase("piano strings", EnglishDeterminer.Definite)
        ]);
        var clause = new EnglishVerbClause(
            new EnglishNounPhrase("piano action", EnglishDeterminer.Definite),
            "actuates",
            targets);

        Assert.Equal(
            "The piano action actuates the piano hammers and the piano strings.",
            EnglishSentenceRealizer.Realize(clause));
    }

    [Fact]
    public void Realizes_a_relation_source_answer_with_multiple_subjects()
    {
        var subjects = EnglishNounPhrase.Coordinate(
        [
            new EnglishNounPhrase("Johannes Vermeer", EnglishDeterminer.None),
            new EnglishNounPhrase("Rembrandt", EnglishDeterminer.None)
        ]);
        var clause = new EnglishVerbClause(
            subjects,
            "painted",
            new EnglishNounPhrase("portrait", EnglishDeterminer.Definite));

        Assert.Equal(
            "Johannes Vermeer and Rembrandt painted the portrait.",
            EnglishSentenceRealizer.Realize(clause));
    }

    [Fact]
    public void Inflects_the_verb_phrase_for_a_plural_subject()
    {
        var clause = new EnglishVerbClause(
            new EnglishNounPhrase(
                "players",
                EnglishDeterminer.Definite,
                EnglishGrammaticalNumber.Plural),
            "watches over",
            new EnglishNounPhrase("field", EnglishDeterminer.Definite));

        Assert.Equal(
            "The players watch over the field.",
            EnglishSentenceRealizer.Realize(clause));
    }

    [Fact]
    public void Realizes_relational_facts_with_structured_definite_phrases()
    {
        var clause = new EnglishVerbClause(
            new EnglishNounPhrase("piano action", EnglishDeterminer.Definite),
            "actuates",
            new EnglishNounPhrase("piano hammers", EnglishDeterminer.Definite));

        Assert.Equal(
            "The piano action actuates the piano hammers.",
            EnglishSentenceRealizer.Realize(clause));
    }

    [Fact]
    public void Realizes_an_appositive_type_phrase_after_a_relation_object()
    {
        var target = new EnglishNounPhrase(
            "piano hammers",
            EnglishDeterminer.Definite,
            Appositive: new EnglishNounPhrase(
                "physical component",
                EnglishDeterminer.Indefinite));
        var clause = new EnglishVerbClause(
            new EnglishNounPhrase("piano action", EnglishDeterminer.Definite),
            "actuates",
            target);

        Assert.Equal(
            "The piano action actuates the piano hammers, a physical component.",
            EnglishSentenceRealizer.Realize(clause));
    }

    [Fact]
    public void Places_a_relation_object_role_before_its_appositive()
    {
        var target = new EnglishNounPhrase(
            "piano keyboard",
            EnglishDeterminer.Definite,
            Appositive: new EnglishNounPhrase(
                "playing interface",
                EnglishDeterminer.Indefinite));
        var clause = new EnglishVerbClause(
            new EnglishNounPhrase("piano", EnglishDeterminer.Definite),
            "has",
            target,
            "as its playing interface");

        Assert.Equal(
            "The piano has the piano keyboard as its playing interface, a playing interface.",
            EnglishSentenceRealizer.Realize(clause));
    }

    [Fact]
    public void Realizes_a_plural_appositive_for_multiple_relation_targets()
    {
        var targets = EnglishNounPhrase.Coordinate(
        [
            new EnglishNounPhrase("piano hammers", EnglishDeterminer.Definite),
            new EnglishNounPhrase("piano strings", EnglishDeterminer.Definite)
        ]) with
        {
            Appositive = new EnglishNounPhrase(
                "physical components",
                EnglishDeterminer.None,
                EnglishGrammaticalNumber.Plural)
        };
        var clause = new EnglishVerbClause(
            new EnglishNounPhrase("piano action", EnglishDeterminer.Definite),
            "actuates",
            targets);

        Assert.Equal(
            "The piano action actuates the piano hammers and the piano strings, physical components.",
            EnglishSentenceRealizer.Realize(clause));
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
