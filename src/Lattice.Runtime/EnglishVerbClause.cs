namespace Lattice.Runtime;

internal sealed record EnglishVerbClause(
    EnglishNounPhrase Subject,
    string VerbPhrase,
    EnglishNounPhrase Object,
    string? ObjectRole = null);
