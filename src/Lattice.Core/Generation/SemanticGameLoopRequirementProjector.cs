using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Builds a bounded-by-domain loop condition from the semantic winning predicate and projected frame
/// function. Each frame's returned state is rebound before the next predicate check, so scores can end play.
/// Input sampling and rendering remain separate language/API concerns.
/// </summary>
public static class SemanticGameLoopRequirementProjector
{
    public static bool TryCreate(
        FunctionRequirement frameFunction,
        FunctionRequirement stateUpdater,
        FunctionRequirement gameActiveFunction,
        out FunctionRequirement? gameLoopFunction,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(frameFunction);
        ArgumentNullException.ThrowIfNull(stateUpdater);
        ArgumentNullException.ThrowIfNull(gameActiveFunction);
        gameLoopFunction = null;
        error = null;

        if (frameFunction.Name != "advance_game_frame" ||
            stateUpdater.Name != "advance_game_state" ||
            gameActiveFunction.Name != "is_game_active" ||
            gameActiveFunction.ReturnKind != SemanticValueKind.Boolean ||
            stateUpdater.Body.IsDefaultOrEmpty ||
            stateUpdater.Body[^1] is not ReturnRequirement returned ||
            returned.Value is not SemanticRecordLiteralExpression stateRecord)
        {
            error = "A game loop requires frame, state, and Boolean game-active functions.";
            return false;
        }

        var parameters = new Dictionary<string, FunctionParameter>(StringComparer.Ordinal);
        foreach (var parameter in frameFunction.Parameters.Concat(gameActiveFunction.Parameters))
        {
            if (parameters.TryGetValue(parameter.Name, out var existing) && existing.Kind != parameter.Kind)
            {
                error = $"Game-loop input '{parameter.Name}' has incompatible declared kinds.";
                return false;
            }

            parameters[parameter.Name] = parameter;
        }

        var activeArguments = gameActiveFunction.Parameters
            .Select(parameter => (SemanticExpression)new SemanticNameExpression(parameter.Name))
            .ToImmutableArray();
        var frameArguments = frameFunction.Parameters
            .Select(parameter => (SemanticExpression)new SemanticNameExpression(parameter.Name))
            .ToImmutableArray();
        var body = ImmutableArray.CreateBuilder<ProgramRequirement>();
        body.Add(new AssignmentRequirement(
            "next_game_state",
            new SemanticFunctionCallExpression(frameFunction.Name, frameArguments)));

        foreach (var field in stateRecord.Entries)
        {
            body.Add(new AssignmentRequirement(
                field.Name,
                new SemanticSubscriptExpression(
                    new SemanticNameExpression("next_game_state"),
                    new SemanticTextExpression(field.Name))));
        }

        var loop = new WhileRequirement(
            new SemanticFunctionCallExpression(gameActiveFunction.Name, activeArguments),
            body.ToImmutable());
        gameLoopFunction = new FunctionRequirement(
            "run_game_frames",
            parameters.Values.OrderBy(parameter => parameter.Name, StringComparer.Ordinal).ToImmutableArray(),
            ReturnKind: null,
            [loop]);
        return true;
    }
}
