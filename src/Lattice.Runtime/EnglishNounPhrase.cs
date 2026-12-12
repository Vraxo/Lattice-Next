using System.Collections.Immutable;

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
    EnglishNounPhrase? OfComplement = null,
    ImmutableArray<EnglishNounPhrase> Conjuncts = default,
    EnglishNounPhrase? Appositive = null,
    EnglishRelativeClause? RelativeClause = null)
{
    internal static EnglishNounPhrase Coordinate(IReadOnlyList<EnglishNounPhrase> conjuncts)
    {
        ArgumentNullException.ThrowIfNull(conjuncts);

        if (conjuncts.Count == 0)
        {
            throw new ArgumentException("At least one noun phrase is required.", nameof(conjuncts));
        }

        return conjuncts.Count == 1
            ? conjuncts[0]
            : new EnglishNounPhrase(
                string.Empty,
                EnglishDeterminer.None,
                EnglishGrammaticalNumber.Plural,
                Conjuncts: conjuncts.ToImmutableArray());
    }
}
