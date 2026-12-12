using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>
/// Lexicalizes communicative meaning as an English interjection.
/// It chooses a lexical form and applies sentence casing and punctuation; it stores no reply sentences.
/// </summary>
internal static class EnglishCommunicativeActRealizer
{
    internal static string Realize(CommunicativeActFormula act)
    {
        ArgumentNullException.ThrowIfNull(act);

        var lexeme = act.Kind switch
        {
            CommunicativeActKind.Greeting when act.Register == DialogueRegister.Casual => "hey",
            CommunicativeActKind.Greeting => "hello",
            _ => throw new ArgumentOutOfRangeException(nameof(act), act.Kind, "Unsupported communicative act.")
        };

        return RealizeInterjection(lexeme);
    }

    private static string RealizeInterjection(string lexeme) =>
        string.Concat(char.ToUpperInvariant(lexeme[0]), lexeme.AsSpan(1), ".");
}
