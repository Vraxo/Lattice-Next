using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Decides whether extracted request facts describe a scalar program this planner can realize, and refuses requests owned by other paths or later migration groups.
/// </summary>
internal static class ProgramPlanGate
{
    /// <summary>
    /// A request that mentions arithmetic without stating where the result goes ("prints total + 3" on its
    /// own) names no requirement the planner can realize, because its expression refers to a value nothing
    /// defines. Such a request stays unanswered instead of being planned with the arithmetic dropped.
    /// </summary>
    internal static readonly ImmutableArray<string> UnmappedScalarIntentFactIds =
    [
        "program.arithmetic"
    ];

    /// <summary>
    /// Request facts that describe capabilities planned by a later migration group. A request that carries
    /// one of them is left to its own path instead of being planned from its generic requirements. Every
    /// prefix here still matches a fact that extraction can produce; `SequenceKnowledgeGuardTests` fails when
    /// one stops doing so, so the list shrinks as each family moves onto generic requirements.
    /// </summary>
    internal static readonly ImmutableArray<string> DeferredProgramFactPrefixes =
    [
        // The word "loop" or "iterate" on its own says only that the request wants iteration. The projected
        // loop families now carry that structure as an IterationRequirement, so this marker defers a request
        // only when nothing else in the plan iterates (15.18).
        "program.loop"
    ];

    internal static bool HasDeferredProgramIntent(
        ImmutableArray<SequenceSemanticFact> facts,
        SemanticProgram program) =>
        facts.Any(fact => DeferredProgramFactPrefixes.Any(prefix =>
            fact.Id.StartsWith(prefix, StringComparison.Ordinal)) &&
            !ProgramPlanGate.IsCarriedByRequirements(fact.Id, program.Requirements));

    /// <summary>
    /// Whether the planned requirements already carry the structure a deferred fact names, so that a request
    /// which holds a collection of records, or which says "loop" while the plan already iterates, is planned
    /// rather than refused.
    /// </summary>
    internal static bool IsCarriedByRequirements(
        string factId,
        ImmutableArray<ProgramRequirement> requirements) =>
        factId.StartsWith("program.collection", StringComparison.Ordinal)
            ? ProgramPlanGate.CarriesCollection(requirements)
            : ProgramPlanGate.CarriesIteration(requirements);

    internal static bool CarriesIteration(ImmutableArray<ProgramRequirement> requirements) =>
        !requirements.IsDefaultOrEmpty &&
        requirements.Any(requirement =>
            requirement is IterationRequirement or DictionaryIterationRequirement);

    internal static bool CarriesCollection(ImmutableArray<ProgramRequirement> requirements) =>
        !requirements.IsDefaultOrEmpty &&
        requirements.Any(requirement => requirement switch
        {
            AssignmentRequirement assignment =>
                assignment.Value is SemanticListLiteralExpression or
                    SemanticRecordLiteralExpression or
                    SemanticMapLiteralExpression,
            IterationRequirement => true,
            DictionaryIterationRequirement => true,
            FilterRequirement => true,
            DictionaryMapRequirement => true,
            MapRequirement => true,
            SortRequirement => true,
            AccumulationRequirement => true,
            FunctionRequirement function => ProgramPlanGate.CarriesCollection(function.Body),
            ReturnRequirement returned =>
                returned.Value is SemanticSortExpression or SemanticFilterExpression or
                    SemanticListLiteralExpression or SemanticRecordLiteralExpression or
                    SemanticMapLiteralExpression,
            ConditionalRequirement conditional =>
                ProgramPlanGate.CarriesCollection(conditional.ThenRequirements) ||
                ProgramPlanGate.CarriesCollection(conditional.ElseRequirements),
            FileReadRequirement fileRead => ProgramPlanGate.CarriesCollection(fileRead.Body),
            FileWriteRequirement fileWrite => ProgramPlanGate.CarriesCollection(fileWrite.Body),
            DirectoryListingRequirement listing => ProgramPlanGate.CarriesCollection(listing.Body),
            TryRequirement attempt =>
                ProgramPlanGate.CarriesCollection(attempt.Body) ||
                attempt.Handlers.Any(handler => ProgramPlanGate.CarriesCollection(handler.Body)),
            _ => false
        });

    internal static bool HasUnmappedScalarIntent(ImmutableArray<SequenceSemanticFact> facts) =>
        facts.Any(fact => UnmappedScalarIntentFactIds.Contains(fact.Id, StringComparer.Ordinal));

    /// <summary>
    /// Whether the planned requirements already carry the intent the request expresses: either a scalar
    /// program that prints something, or a class declaration whose members and results carry it.
    /// </summary>
    internal static bool CarriesDeclaredIntent(ImmutableArray<ProgramRequirement> requirements) =>
        !requirements.IsDefaultOrEmpty &&
        requirements.Any(requirement => requirement switch
        {
            OutputRequirement => true,
            ClassRequirement => true,
            SignClassificationRequirement => true,
            ConditionalRequirement conditional =>
                ProgramPlanGate.CarriesDeclaredIntent(conditional.ThenRequirements) ||
                ProgramPlanGate.CarriesDeclaredIntent(conditional.ElseRequirements),
            WhileRequirement repetition => ProgramPlanGate.CarriesDeclaredIntent(repetition.Body),
            IterationRequirement iteration => ProgramPlanGate.CarriesDeclaredIntent(iteration.Body),
            DictionaryIterationRequirement dictionaryIteration =>
                ProgramPlanGate.CarriesDeclaredIntent(dictionaryIteration.Body),
            DirectoryListingRequirement listing => ProgramPlanGate.CarriesDeclaredIntent(listing.Body),
            FileReadRequirement fileRead => ProgramPlanGate.CarriesDeclaredIntent(fileRead.Body),
            TryRequirement attempt =>
                ProgramPlanGate.CarriesDeclaredIntent(attempt.Body) ||
                attempt.Handlers.Any(handler => ProgramPlanGate.CarriesDeclaredIntent(handler.Body)),
            _ => false
        });
}
