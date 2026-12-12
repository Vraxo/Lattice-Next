using System.Collections.Immutable;

namespace Lattice.Core.Verification;

/// <summary>
/// Declares which criterion kinds each verifier result category is capable of establishing.
/// A manifest may narrow this matrix, but it cannot broaden it.
/// </summary>
public static class VerificationResultCompatibility
{
    private static readonly ImmutableDictionary<VerificationResultKind, ImmutableHashSet<AcceptanceCriterionKind>>
        CompatibleCriterionKinds = new Dictionary<VerificationResultKind, ImmutableHashSet<AcceptanceCriterionKind>>
        {
            [VerificationResultKind.Syntax] = ImmutableHashSet.Create(
                AcceptanceCriterionKind.Syntax),
            [VerificationResultKind.Dependency] = ImmutableHashSet.Create(
                AcceptanceCriterionKind.Dependency),
            [VerificationResultKind.Process] = ImmutableHashSet.Create(
                AcceptanceCriterionKind.Process),
            [VerificationResultKind.TestSuite] = ImmutableHashSet.Create(
                AcceptanceCriterionKind.TestSuite),
            [VerificationResultKind.ApplicationBehavior] = ImmutableHashSet.Create(
                AcceptanceCriterionKind.Behavior,
                AcceptanceCriterionKind.Sorting,
                AcceptanceCriterionKind.Filtering,
                AcceptanceCriterionKind.Movement,
                AcceptanceCriterionKind.Collision,
                AcceptanceCriterionKind.Scoring,
                AcceptanceCriterionKind.WinningCondition,
                AcceptanceCriterionKind.ApplicationBehavior)
        }.ToImmutableDictionary();

    public static bool IsCompatible(
        VerificationResultKind resultKind,
        AcceptanceCriterionKind criterionKind) =>
        CompatibleCriterionKinds.TryGetValue(resultKind, out var kinds) && kinds.Contains(criterionKind);

    public static ImmutableArray<AcceptanceCriterionKind> GetCompatibleCriterionKinds(
        VerificationResultKind resultKind) =>
        CompatibleCriterionKinds.TryGetValue(resultKind, out var kinds)
            ? kinds.OrderBy(kind => kind).ToImmutableArray()
            : ImmutableArray<AcceptanceCriterionKind>.Empty;
}
