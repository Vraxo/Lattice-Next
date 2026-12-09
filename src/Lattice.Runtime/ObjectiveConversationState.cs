using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>
/// The objective state one workflow mutates through the session's accessors. Extracting it keeps the
/// processors independent of who actually stores the active objective, its source, and its pending condition.
/// </summary>
internal sealed class ObjectiveConversationState
{
    private readonly Func<ObjectiveFormula?> getActiveObjective;
    private readonly Action<ObjectiveFormula?> setActiveObjective;
    private readonly Func<string?> getActiveObjectiveSource;
    private readonly Action<string?> setActiveObjectiveSource;
    private readonly Func<ObjectiveCondition?> getPendingCondition;
    private readonly Action<ObjectiveCondition?> setPendingCondition;

    public ObjectiveConversationState(
        Func<ObjectiveFormula?> getActiveObjective,
        Action<ObjectiveFormula?> setActiveObjective,
        Func<string?> getActiveObjectiveSource,
        Action<string?> setActiveObjectiveSource,
        Func<ObjectiveCondition?> getPendingCondition,
        Action<ObjectiveCondition?> setPendingCondition)
    {
        this.getActiveObjective = getActiveObjective;
        this.setActiveObjective = setActiveObjective;
        this.getActiveObjectiveSource = getActiveObjectiveSource;
        this.setActiveObjectiveSource = setActiveObjectiveSource;
        this.getPendingCondition = getPendingCondition;
        this.setPendingCondition = setPendingCondition;
    }

    /// <summary>The objective the conversation is currently pursuing, if any.</summary>
    public ObjectiveFormula? ActiveObjective
    {
        get => getActiveObjective();
        set => setActiveObjective(value);
    }

    /// <summary>The request text the active objective came from, extended as the conversation adds to it.</summary>
    public string? ActiveObjectiveSource
    {
        get => getActiveObjectiveSource();
        set => setActiveObjectiveSource(value);
    }

    /// <summary>The condition the conversation is waiting on a value for, if any.</summary>
    public ObjectiveCondition? PendingCondition
    {
        get => getPendingCondition();
        set => setPendingCondition(value);
    }
}
