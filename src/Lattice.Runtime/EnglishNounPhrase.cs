namespace Lattice.Runtime;

internal enum EnglishDeterminer
{
    None,
    Indefinite,
    Definite
}

internal enum EnglishGrammaticalNumber
{
    Singular,
    Plural
}

internal sealed record EnglishNounPhrase(
    string Head,
    EnglishDeterminer Determiner,
    EnglishGrammaticalNumber Number = EnglishGrammaticalNumber.Singular,
    EnglishNounPhrase? OfComplement = null);
