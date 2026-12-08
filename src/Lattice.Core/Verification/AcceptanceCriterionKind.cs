namespace Lattice.Core.Verification;

/// <summary>Describes the specific behavior or property an acceptance criterion covers.</summary>
public enum AcceptanceCriterionKind
{
    Behavior,
    Sorting,
    Filtering,
    Movement,
    Collision,
    Scoring,
    WinningCondition,
    Syntax,
    Dependency,
    Process,
    TestSuite,
    ApplicationBehavior
}

/// <summary>Converts stable manifest/client values to criterion kinds.</summary>
public static class AcceptanceCriterionKindParser
{
    public static bool TryParse(string? value, out AcceptanceCriterionKind kind)
    {
        kind = value switch
        {
            "behavior" => AcceptanceCriterionKind.Behavior,
            "sorting" => AcceptanceCriterionKind.Sorting,
            "filtering" => AcceptanceCriterionKind.Filtering,
            "movement" => AcceptanceCriterionKind.Movement,
            "collision" => AcceptanceCriterionKind.Collision,
            "scoring" => AcceptanceCriterionKind.Scoring,
            "winning-condition" => AcceptanceCriterionKind.WinningCondition,
            "syntax" => AcceptanceCriterionKind.Syntax,
            "dependency" => AcceptanceCriterionKind.Dependency,
            "process" => AcceptanceCriterionKind.Process,
            "test-suite" => AcceptanceCriterionKind.TestSuite,
            "application-behavior" => AcceptanceCriterionKind.ApplicationBehavior,
            _ => (AcceptanceCriterionKind)(-1)
        };

        return Enum.IsDefined(kind);
    }

    public static string ToContractValue(AcceptanceCriterionKind kind) =>
        kind switch
        {
            AcceptanceCriterionKind.Behavior => "behavior",
            AcceptanceCriterionKind.Sorting => "sorting",
            AcceptanceCriterionKind.Filtering => "filtering",
            AcceptanceCriterionKind.Movement => "movement",
            AcceptanceCriterionKind.Collision => "collision",
            AcceptanceCriterionKind.Scoring => "scoring",
            AcceptanceCriterionKind.WinningCondition => "winning-condition",
            AcceptanceCriterionKind.Syntax => "syntax",
            AcceptanceCriterionKind.Dependency => "dependency",
            AcceptanceCriterionKind.Process => "process",
            AcceptanceCriterionKind.TestSuite => "test-suite",
            AcceptanceCriterionKind.ApplicationBehavior => "application-behavior",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
}
