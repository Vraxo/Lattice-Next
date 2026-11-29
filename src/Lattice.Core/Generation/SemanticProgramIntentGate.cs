using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Validates whether extracted semantic facts and their projected requirements represent a complete,
/// currently supported program before requirement planning runs, preventing partial output.
/// </summary>
internal static class SemanticProgramIntentGate
{
    /// <summary>
    /// A request that mentions arithmetic without stating where the result goes ("prints total + 3" on its
    /// own) names no requirement the planner can realize, because its expression refers to a value nothing
    /// defines. Such a request stays unanswered instead of being planned with the arithmetic dropped.
    /// </summary>
    private static readonly ImmutableArray<string> UnmappedScalarIntentFactIds =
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

    internal static bool TryValidateIntent(
        ImmutableArray<SequenceSemanticFact> facts,
        SemanticProgram program,
        out string? error)
    {
        if (HasDeferredProgramIntent(facts, program))
        {
            error = "The request describes a capability that is not planned by the scalar program planner.";
            return false;
        }

        if (!CarriesDeclaredIntent(program.Requirements) && HasUnmappedScalarIntent(facts))
        {
            error = "The request expresses an output or arithmetic intent that its requirements do not carry.";
            return false;
        }

        error = null;
        return true;
    }

    private static bool HasDeferredProgramIntent(
        ImmutableArray<SequenceSemanticFact> facts,
        SemanticProgram program) =>
        facts.Any(fact => DeferredProgramFactPrefixes.Any(prefix =>
            fact.Id.StartsWith(prefix, StringComparison.Ordinal)) &&
            !IsCarriedByRequirements(fact.Id, program.Requirements));

    /// <summary>
    /// Whether the planned requirements already carry the structure a deferred fact names, so that a request
    /// which holds a collection of records, or which says "loop" while the plan already iterates, is planned
    /// rather than refused.
    /// </summary>
    private static bool IsCarriedByRequirements(
        string factId,
        ImmutableArray<ProgramRequirement> requirements) =>
        factId.StartsWith("program.collection", StringComparison.Ordinal)
            ? CarriesCollection(requirements)
            : CarriesIteration(requirements);

    private static bool CarriesIteration(ImmutableArray<ProgramRequirement> requirements) =>
        !requirements.IsDefaultOrEmpty &&
        requirements.Any(requirement =>
            requirement is IterationRequirement or DictionaryIterationRequirement);

    private static bool CarriesCollection(ImmutableArray<ProgramRequirement> requirements) =>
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
            FunctionRequirement function => CarriesCollection(function.Body),
            ReturnRequirement returned =>
                returned.Value is SemanticSortExpression or SemanticFilterExpression or
                    SemanticListLiteralExpression or SemanticRecordLiteralExpression or
                    SemanticMapLiteralExpression,
            ConditionalRequirement conditional =>
                CarriesCollection(conditional.ThenRequirements) ||
                CarriesCollection(conditional.ElseRequirements),
            FileReadRequirement fileRead => CarriesCollection(fileRead.Body),
            FileWriteRequirement fileWrite => CarriesCollection(fileWrite.Body),
            DirectoryListingRequirement listing => CarriesCollection(listing.Body),
            TryRequirement attempt =>
                CarriesCollection(attempt.Body) ||
                attempt.Handlers.Any(handler => CarriesCollection(handler.Body)),
            _ => false
        });

    private static bool HasUnmappedScalarIntent(ImmutableArray<SequenceSemanticFact> facts) =>
        facts.Any(fact => UnmappedScalarIntentFactIds.Contains(fact.Id, StringComparer.Ordinal));

    /// <summary>
    /// Whether the planned requirements already carry the intent the request expresses: either a scalar
    /// program that prints something, or a class declaration whose members and results carry it.
    /// </summary>
    private static bool CarriesDeclaredIntent(ImmutableArray<ProgramRequirement> requirements) =>
        !requirements.IsDefaultOrEmpty &&
        requirements.Any(requirement => requirement switch
        {
            OutputRequirement => true,
            ClassRequirement => true,
            SignClassificationRequirement => true,
            ConditionalRequirement conditional =>
                CarriesDeclaredIntent(conditional.ThenRequirements) ||
                CarriesDeclaredIntent(conditional.ElseRequirements),
            WhileRequirement repetition => CarriesDeclaredIntent(repetition.Body),
            IterationRequirement iteration => CarriesDeclaredIntent(iteration.Body),
            DictionaryIterationRequirement dictionaryIteration =>
                CarriesDeclaredIntent(dictionaryIteration.Body),
            DirectoryListingRequirement listing => CarriesDeclaredIntent(listing.Body),
            FileReadRequirement fileRead => CarriesDeclaredIntent(fileRead.Body),
            TryRequirement attempt =>
                CarriesDeclaredIntent(attempt.Body) ||
                attempt.Handlers.Any(handler => CarriesDeclaredIntent(handler.Body)),
            _ => false
        });
}
