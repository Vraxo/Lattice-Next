namespace Lattice.Core.Generation;

/// <summary>
/// Answers the lexical questions one pack's input syntax decides — is this an identifier, a number literal, a
/// string literal — and routes the heavier reads to <see cref="InputSyntaxLexicalReader"/>,
/// <see cref="InputSyntaxNumberSyntax"/>, and <see cref="InputSyntaxCallReader"/>.
/// </summary>
internal static class GenerationInputSyntaxParser
{
    public static bool IsIdentifier(string value, GenerationInputSyntax? syntax) =>
        InputSyntaxLexicalReader.IsIdentifier(value, syntax);

    public static bool IsNumberLiteral(string value, GenerationInputSyntax? syntax) =>
        InputSyntaxNumberSyntax.IsNumberLiteral(value, syntax);

    public static bool IsStringLiteral(string value, GenerationInputSyntax? syntax) =>
        InputSyntaxLexicalReader.IsStringLiteral(value, syntax);
}
