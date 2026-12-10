using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Reasoning;

/// <summary>
/// Structural identity and validation rules for what the knowledge base stores: typed attribute
/// value validity and equality, and structural equality of premises, relations, and conclusions
/// used to deduplicate facts and universal rules.
/// </summary>
internal static class KnowledgeStructureRules
{
    internal static bool IsValidAttributeValue(ObjectiveConditionValue value) =>
        value switch
        {
            ObjectiveMoneyValue money =>
                money.Amount >= 0m && !string.IsNullOrWhiteSpace(money.CurrencySymbol),
            ObjectiveBooleanValue => true,
            ObjectiveNumberValue number =>
                number.Amount >= 0m && !string.IsNullOrWhiteSpace(number.Unit) && number.Unit.Length <= 32,
            ObjectiveTextValue text =>
                !string.IsNullOrWhiteSpace(text.Value),
            ObjectiveTextSetValue set =>
                (!set.Values.IsDefaultOrEmpty || !set.ExcludedValues.IsDefaultOrEmpty) &&
                set.Values.All(item => !string.IsNullOrWhiteSpace(item)) &&
                set.ExcludedValues.All(item => !string.IsNullOrWhiteSpace(item)),
            ObjectiveTimeWindowValue time =>
                time.Start < time.End,
            ObjectiveDurationValue duration =>
                duration.Minutes >= 0,
            ObjectiveTimeSetValue times =>
                !times.Times.IsDefaultOrEmpty &&
                times.Times.Distinct().Count() == times.Times.Length,
            ObjectiveTemporalPlanValue plan =>
                !plan.Stages.IsDefaultOrEmpty &&
                plan.Stages.Length <= 64 &&
                plan.Stages.All(stage =>
                    stage is not null &&
                    !string.IsNullOrWhiteSpace(stage.DurationAttribute) &&
                    (stage.StartTimesAttribute is null || !string.IsNullOrWhiteSpace(stage.StartTimesAttribute)) &&
                    (stage.AvailabilityWindowAttribute is null || !string.IsNullOrWhiteSpace(stage.AvailabilityWindowAttribute))),
            ObjectiveSumValue sum =>
                sum.Attributes.Length is >= 2 and <= 64 &&
                sum.Attributes.All(name => !string.IsNullOrWhiteSpace(name)) &&
                sum.Attributes.Distinct(StringComparer.OrdinalIgnoreCase).Count() == sum.Attributes.Length,
            _ => false
        };

    internal static bool AreSameAttributeValue(
        ObjectiveConditionValue left,
        ObjectiveConditionValue right) =>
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

    internal static bool AreSameExistentialPremises(
        ImmutableArray<ExistentialRulePremise> left,
        ImmutableArray<ExistentialRulePremise> right)
    {
        if (left.IsDefault || right.IsDefault || left.Length != right.Length)
        {
            return false;
        }

        return left.Zip(right).All(pair =>
            pair.First.Witness.Identifier == pair.Second.Witness.Identifier &&
            AreSamePremises(pair.First.Conditions, pair.Second.Conditions) &&
            AreSamePremises(pair.First.NegativeConditions, pair.Second.NegativeConditions) &&
            AreSamePremises(pair.First.Relations, pair.Second.Relations) &&
            AreSamePremises(pair.First.FixedObjectRelations, pair.Second.FixedObjectRelations) &&
            AreSameExistentialPremises(pair.First.NestedPremises, pair.Second.NestedPremises));
    }

    internal static bool AreSameExistentialConclusion(
        ExistentialRuleConclusion? left,
        ExistentialRuleConclusion? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        return left.Witness.Identifier == right.Witness.Identifier &&
            AreSamePremises(left.Conditions, right.Conditions) &&
            IsSamePredicate(left.Relation, right.Relation);
    }

    internal static bool AreSamePremises(
        ImmutableArray<PredicateApplication> left,
        ImmutableArray<PredicateApplication> right) =>
        !left.IsDefault &&
        !right.IsDefault &&
        left.Length == right.Length &&
        left.Zip(right).All(pair => IsSamePredicate(pair.First, pair.Second));


    internal static bool AreSameRelationalPremises(
        ImmutableArray<PredicateApplication> left,
        ImmutableArray<PredicateApplication> right)
    {
        if (left.IsDefault || right.IsDefault || left.Length != right.Length)
        {
            return false;
        }

        for (var index = 0; index < left.Length; index++)
        {
            var leftPremise = left[index];
            var rightPremise = right[index];

            if (leftPremise.Predicate != rightPremise.Predicate ||
                leftPremise.Arguments.IsDefault ||
                rightPremise.Arguments.IsDefault ||
                leftPremise.Arguments.Length != 2 ||
                rightPremise.Arguments.Length != 2 ||
                leftPremise.Arguments[0] is not VariableTerm leftSubject ||
                rightPremise.Arguments[0] is not VariableTerm rightSubject ||
                !string.Equals(
                    leftSubject.Identifier.Value,
                    rightSubject.Identifier.Value,
                    StringComparison.Ordinal) ||
                leftPremise.Arguments[1] is not IndividualTerm leftObject ||
                rightPremise.Arguments[1] is not IndividualTerm rightObject ||
                !string.Equals(
                    leftObject.Identifier.Value,
                    rightObject.Identifier.Value,
                    StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool IsSamePredicate(
        PredicateApplication left,
        PredicateApplication right) =>
        left.Predicate == right.Predicate &&
        !left.Arguments.IsDefault &&
        !right.Arguments.IsDefault &&
        left.Arguments.SequenceEqual(right.Arguments);
}
