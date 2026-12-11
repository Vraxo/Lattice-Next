using System.Text.RegularExpressions;
using Lattice.Client;

namespace Lattice.Runtime;

internal static class ConversationalIntentResponder
{
    private static readonly Regex Greeting = new(
        @"^(?:hi|hello|hey|hiya|good morning|good afternoon|good evening|how are you)(?: lattice)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Gratitude = new(
        @"^(?:thanks|thank you|thx)(?: lattice)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Farewell = new(
        @"^(?:bye|goodbye|see you|see ya)(?: lattice)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool TryRespond(string input, out LatticeUtteranceResult? response)
    {
        var normalized = Normalize(input);

        if (normalized.Equals("how are you", StringComparison.OrdinalIgnoreCase))
        {
            response = Create(
                "I'm here and ready to help. What would you like to work on?",
                "conversation.greeting");
            return true;
        }

        if (Greeting.IsMatch(normalized))
        {
            response = Create(
                "Hello! What would you like to work on?",
                "conversation.greeting");
            return true;
        }

        if (Gratitude.IsMatch(normalized))
        {
            response = Create("You're welcome!", "conversation.gratitude");
            return true;
        }

        if (Farewell.IsMatch(normalized))
        {
            response = Create(
                "Goodbye! I'll be here when you need me.",
                "conversation.farewell");
            return true;
        }

        response = null;
        return false;
    }

    private static string Normalize(string input)
    {
        var words = input.Trim().TrimEnd('.', '!', '?').Replace(',', ' ').Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries);

        return string.Join(' ', words);
    }

    private static LatticeUtteranceResult Create(string message, string meaning) =>
        new(LatticeUtteranceResultKind.TaskCompleted, message, meaning);
}
