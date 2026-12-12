using System.Collections.Immutable;

namespace Lattice.Runtime;

internal enum EnglishConjunction
{
    And,
    Or
}

internal sealed record EnglishRelativeClause(
    ImmutableArray<EnglishVerbPredicate> Predicates,
    EnglishConjunction Conjunction = EnglishConjunction.And);
