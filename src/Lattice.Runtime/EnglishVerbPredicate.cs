namespace Lattice.Runtime;

internal sealed record EnglishVerbPredicate(
    string VerbPhrase,
    EnglishNounPhrase Object,
    string? Adverb = null,
    string? ObjectRole = null);
