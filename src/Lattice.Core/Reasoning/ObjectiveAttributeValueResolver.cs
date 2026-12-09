using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Reasoning;

/// <summary>Resolves knowledge-pack attributes for a candidate, including sum aggregation.</summary>
internal static class ObjectiveAttributeValueResolver
{
    internal static (
        ObjectiveConditionAssessmentStatus Status,
        ObjectiveConditionValue? Value,
        ImmutableArray<KnowledgeAttribute> Evidence) ResolveAttributeValue(
            SemanticIdentifier candidate,
            string attributeName,
            IReadOnlyList<KnowledgeAttribute> attributes,
            HashSet<string> resolving,
            int depth)
    {
        if (depth >= 16 || !resolving.Add(attributeName))
        {
            return (ObjectiveConditionAssessmentStatus.Unknown, null, []);
        }

        try
        {
            var evidence = attributes
                .Where(attribute =>
                    attribute.Subject == candidate &&
                    string.Equals(attribute.Name.Value, attributeName, StringComparison.OrdinalIgnoreCase))
                .ToImmutableArray();

            if (evidence.IsDefaultOrEmpty)
            {
                return (ObjectiveConditionAssessmentStatus.Unknown, null, evidence);
            }

            var now = DateTimeOffset.UtcNow;
            var usableEvidence = evidence
                .Where(attribute => attribute.Sources.Any(source =>
                    source.FreshUntil is { } freshUntil
                        ? freshUntil > now
                        : !source.RequiresFreshness))
                .ToImmutableArray();

            if (usableEvidence.IsDefaultOrEmpty)
            {
                var sources = evidence.SelectMany(attribute => attribute.Sources).ToArray();
                var hasUnverifiedSource = sources.Any(source =>
                    source.RequiresFreshness &&
                    source.FreshUntil is null);
                var hasStaleSource = sources.Any(source =>
                    source.FreshUntil is { } freshUntil &&
                    freshUntil <= now);
                var status = hasUnverifiedSource
                    ? ObjectiveConditionAssessmentStatus.Unverified
                    : hasStaleSource
                        ? ObjectiveConditionAssessmentStatus.Stale
                        : ObjectiveConditionAssessmentStatus.Unknown;
                return (status, null, evidence);
            }

            evidence = usableEvidence;
            var distinctValues = new List<ObjectiveConditionValue>();

            foreach (var attribute in evidence)
            {
                if (!distinctValues.Any(value => AreSameValue(value, attribute.Value)))
                {
                    distinctValues.Add(attribute.Value);
                }
            }

            if (distinctValues.Count > 1)
            {
                return (ObjectiveConditionAssessmentStatus.Conflicting, null, evidence);
            }

            if (distinctValues[0] is not ObjectiveSumValue sum)
            {
                return (ObjectiveConditionAssessmentStatus.Satisfied, distinctValues[0], evidence);
            }

            if (sum.Attributes.Length is < 2 or > 64 ||
                sum.Attributes.Any(string.IsNullOrWhiteSpace) ||
                sum.Attributes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != sum.Attributes.Length)
            {
                return (ObjectiveConditionAssessmentStatus.Unknown, null, evidence);
            }

            var allEvidence = ImmutableArray.CreateBuilder<KnowledgeAttribute>();
            allEvidence.AddRange(evidence);
            decimal moneyTotal = 0m;
            var durationTotal = 0;
            string? currencySymbol = null;
            var hasMoney = false;
            var hasDuration = false;

            foreach (var componentName in sum.Attributes)
            {
                var component = ResolveAttributeValue(
                    candidate,
                    componentName,
                    attributes,
                    resolving,
                    depth + 1);
                allEvidence.AddRange(component.Evidence);

                if (component.Status != ObjectiveConditionAssessmentStatus.Satisfied)
                {
                    return (component.Status, null, allEvidence.ToImmutable());
                }

                switch (component.Value)
                {
                    case ObjectiveMoneyValue money:
                        if (hasDuration ||
                            (currencySymbol is not null &&
                                !string.Equals(currencySymbol, money.CurrencySymbol, StringComparison.Ordinal)))
                        {
                            return (ObjectiveConditionAssessmentStatus.Unknown, null, allEvidence.ToImmutable());
                        }

                        hasMoney = true;
                        currencySymbol ??= money.CurrencySymbol;

                        try
                        {
                            moneyTotal = checked(moneyTotal + money.Amount);
                        }
                        catch (OverflowException)
                        {
                            return (ObjectiveConditionAssessmentStatus.Unknown, null, allEvidence.ToImmutable());
                        }

                        break;

                    case ObjectiveDurationValue duration:
                        if (hasMoney)
                        {
                            return (ObjectiveConditionAssessmentStatus.Unknown, null, allEvidence.ToImmutable());
                        }

                        hasDuration = true;

                        try
                        {
                            durationTotal = checked(durationTotal + duration.Minutes);
                        }
                        catch (OverflowException)
                        {
                            return (ObjectiveConditionAssessmentStatus.Unknown, null, allEvidence.ToImmutable());
                        }

                        break;

                    default:
                        return (ObjectiveConditionAssessmentStatus.Unknown, null, allEvidence.ToImmutable());
                }
            }

            ObjectiveConditionValue total = hasMoney
                ? new ObjectiveMoneyValue(moneyTotal, currencySymbol!)
                : new ObjectiveDurationValue(durationTotal);
            return (ObjectiveConditionAssessmentStatus.Satisfied, total, allEvidence.ToImmutable());
        }
        finally
        {
            resolving.Remove(attributeName);
        }
    }

    private static bool AreSameValue(ObjectiveConditionValue left, ObjectiveConditionValue right) =>
        (left, right) switch
        {
            (ObjectiveTextSetValue leftSet, ObjectiveTextSetValue rightSet) =>
                leftSet.Values.SequenceEqual(rightSet.Values, StringComparer.OrdinalIgnoreCase) &&
                leftSet.ExcludedValues.SequenceEqual(rightSet.ExcludedValues, StringComparer.OrdinalIgnoreCase),
            (ObjectiveTimeSetValue leftSet, ObjectiveTimeSetValue rightSet) =>
                leftSet.Times.SequenceEqual(rightSet.Times),
            (ObjectiveTemporalPlanValue leftPlan, ObjectiveTemporalPlanValue rightPlan) =>
                leftPlan.Stages.SequenceEqual(rightPlan.Stages),
            (ObjectiveSumValue leftSum, ObjectiveSumValue rightSum) =>
                leftSum.Attributes.SequenceEqual(rightSum.Attributes, StringComparer.OrdinalIgnoreCase),
            _ => Equals(left, right)
        };
}
