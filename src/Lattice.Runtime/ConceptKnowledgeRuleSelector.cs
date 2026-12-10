using Lattice.Core.Reasoning;

namespace Lattice.Runtime;

internal static class ConceptKnowledgeRuleSelector
{
    internal static UniversalRule[] GetApplicableRules(
        string concept,
        IReadOnlyList<UniversalRule> rules) =>
        rules
            .Where(rule =>
                rule.Premises.Length == 1 &&
                rule.NegativePremises.IsDefaultOrEmpty &&
                rule.RelationalPremises.IsDefaultOrEmpty &&
                rule.NegativeRelationalPremises.IsDefaultOrEmpty &&
                rule.Premises[0].Arguments.Length == 1 &&
                string.Equals(
                    rule.Premises[0].Predicate.Value,
                    concept,
                    StringComparison.OrdinalIgnoreCase))
            .OrderBy(rule => rule.SourceText, StringComparer.Ordinal)
            .ToArray();
}
