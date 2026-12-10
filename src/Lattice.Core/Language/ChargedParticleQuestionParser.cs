using System.Globalization;
using System.Text.RegularExpressions;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class ChargedParticleQuestionParser
{
    internal static bool TryParse(string source, string text, out SemanticUtterance? utterance)
    {
        utterance = null;

        var chargedParticleAcceleration = SemanticWorldModelQuestionPatterns.ChargedParticleAccelerationPattern.Match(text);
        if (chargedParticleAcceleration.Success &&
            TryParseScientificNumber(chargedParticleAcceleration.Groups["speed"].Value, out var initialSpeed) &&
            decimal.TryParse(
                chargedParticleAcceleration.Groups["potential"].Value.Replace('−', '-').Replace('‐', '-').Replace('‑', '-').Replace('–', '-').Replace('—', '-'),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var potentialDifference))
        {
            utterance = new SemanticUtterance(
                UtteranceKind.Question,
                new ChargedParticleAccelerationFormula(
                    SemanticWorldModelQuestionNormalization.Normalize(chargedParticleAcceleration.Groups["particle"].Value),
                    initialSpeed,
                    potentialDifference),
                source);
            return true;
        }

        return false;
    }

    private static bool TryParseScientificNumber(string value, out decimal number)
    {
        var normalized = Regex.Replace(
            value,
            @"\s*[×x]\s*10\^",
            "e",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return decimal.TryParse(
            normalized,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out number);
    }
}
