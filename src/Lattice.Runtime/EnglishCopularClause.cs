namespace Lattice.Runtime;

internal sealed record EnglishCopularClause(
    EnglishNounPhrase Subject,
    EnglishNounPhrase Complement,
    bool IsNegative = false);
