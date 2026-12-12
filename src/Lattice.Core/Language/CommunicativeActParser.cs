using System.Text.RegularExpressions;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

/// <summary>
/// Parses short, conventional speech acts into meaning rather than assigning them response text.
/// </summary>
internal static class CommunicativeActParser
{
    private static readonly Regex WordPattern = new(@"[\p{L}\p{M}]+", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> CasualGreetings = new(StringComparer.OrdinalIgnoreCase)
    {
        "hi", "hey", "hiya", "heya", "howdy", "yo"
    };
    private static readonly HashSet<string> NeutralGreetings = new(StringComparer.OrdinalIgnoreCase)
    {
        "hello", "greetings"
    };
    private static readonly HashSet<string> Vocatives = new(StringComparer.OrdinalIgnoreCase)
    {
        "lattice", "there"
    };
    private static readonly HashSet<string> TimesOfDay = new(StringComparer.OrdinalIgnoreCase)
    {
        "morning", "afternoon", "evening", "day"
    };

    internal static bool TryParse(
        string normalizedSource,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;

        var words = WordPattern.Matches(normalizedSource)
            .Select(match => match.Value)
            .ToList();

        for (var count = 0; count < 2 && words.Count > 1 && Vocatives.Contains(words[^1]); count++)
        {
            words.RemoveAt(words.Count - 1);
        }

        DialogueRegister register;

        if (words.Count == 1 && CasualGreetings.Contains(words[0]))
        {
            register = DialogueRegister.Casual;
        }
        else if (words.Count == 1 && NeutralGreetings.Contains(words[0]))
        {
            register = DialogueRegister.Neutral;
        }
        else if (words.Count == 2 &&
                 words[0].Equals("good", StringComparison.OrdinalIgnoreCase) &&
                 TimesOfDay.Contains(words[1]))
        {
            register = DialogueRegister.Neutral;
        }
        else
        {
            return false;
        }

        utterance = new SemanticUtterance(
            UtteranceKind.CommunicativeAct,
            new CommunicativeActFormula(CommunicativeActKind.Greeting, DialogueParticipant.User, DialogueParticipant.Assistant, register),
            sourceText.Trim());
        return true;
    }
}
