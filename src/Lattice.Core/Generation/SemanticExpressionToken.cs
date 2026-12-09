namespace Lattice.Core.Generation;

/// <summary>The token kinds and the token record one expression source is broken into.</summary>
internal enum TokenKind
{
    Identifier,
    Number,
    Text,
    Operator,
    OpenDelimiter,
    CloseDelimiter,
    ArgumentSeparator,
    MemberSeparator,
    End
}

internal sealed record Token(
    TokenKind Kind,
    string Value,
    string? MatchingDelimiter = null);
