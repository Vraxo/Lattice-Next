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

        if (act.Speaker != DialogueParticipant.Assistant ||
            act.Addressee != DialogueParticipant.User)
        {
            throw new ArgumentException("The response act must be spoken by the assistant to the user.", nameof(act));
        }

        var lexeme = act.Kind switch
        {
            CommunicativeActKind.Greeting when act.Register == DialogueRegister.Casual => "hey",
            CommunicativeActKind.Greeting => "hello",
            _ => throw new ArgumentOutOfRangeException(nameof(act), act.Kind, "Unsupported communicative act.")
        };

        return RealizeInterjection(lexeme);
    }

    private static string RealizeInterjection(string lexeme)
    {
        var normalized = lexeme.Trim().ToLowerInvariant();
        return $"{char.ToUpperInvariant(normalized[0])}{normalized[1..]}.";
    }
}
