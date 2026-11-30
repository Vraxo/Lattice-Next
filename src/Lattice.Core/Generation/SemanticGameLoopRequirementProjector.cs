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
        out string? error) =>
        TryCreate(frameFunction, stateUpdater, gameActiveFunction, null, null, null,
            out gameLoopFunction, out error);

    public static bool TryCreate(
        FunctionRequirement frameFunction,
        FunctionRequirement stateUpdater,
        FunctionRequirement gameActiveFunction,
        FunctionRequirement? controlReader,
        SemanticExpression? inputStateExpression,
        out FunctionRequirement? gameLoopFunction,
        out string? error) =>
        TryCreate(frameFunction, stateUpdater, gameActiveFunction, controlReader, inputStateExpression, null,
            out gameLoopFunction, out error);

    public static bool TryCreate(
        FunctionRequirement frameFunction,
        FunctionRequirement stateUpdater,
        FunctionRequirement gameActiveFunction,
        FunctionRequirement? controlReader,
        SemanticExpression? inputStateExpression,
        FunctionRequirement? renderFunction,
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
            (renderFunction is not null && renderFunction.Name != "render_game_state") ||
            stateUpdater.Body.IsDefaultOrEmpty ||
            stateUpdater.Body[^1] is not ReturnRequirement returned ||
            returned.Value is not SemanticRecordLiteralExpression stateRecord)
        {
            error = "A game loop requires frame, state, and Boolean game-active functions.";
            return false;
        }

        ImmutableArray<SemanticRecordEntry> controlEntries = ImmutableArray<SemanticRecordEntry>.Empty;
        if ((controlReader is null) != (inputStateExpression is null))
        {
            error = "Game-control reading requires both a control reader and an input-state expression.";
            return false;
        }

        if (controlReader is not null &&
            (controlReader.Name != "read_game_controls" ||
             controlReader.Parameters.Length != 1 ||
             controlReader.Parameters[0].Name != "game_input_state" ||
             controlReader.Body.IsDefaultOrEmpty ||
             controlReader.Body[^1] is not ReturnRequirement controlsReturned ||
             controlsReturned.Value is not SemanticRecordLiteralExpression controlsRecord ||
             inputStateExpression is null || !SemanticExpressionAnalysis.IsValid(inputStateExpression)))
        {
            error = "The control reader must accept one input state and return a control record.";
            return false;
        }

        if (controlReader is not null)
        {
            controlEntries = ((SemanticRecordLiteralExpression)((ReturnRequirement)controlReader.Body[^1]).Value).Entries;
            var frameNames = frameFunction.Parameters.Select(parameter => parameter.Name)
                .ToHashSet(StringComparer.Ordinal);
            if (controlEntries.IsDefaultOrEmpty || controlEntries.Any(entry =>
                    !frameNames.Contains(entry.Name) || !SemanticExpressionAnalysis.IsValid(entry.Value)))
            {
                error = "The control reader returns an input that the frame function does not consume.";
                return false;
            }
        }

        var controlNames = controlEntries.Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal);
        var parameters = new Dictionary<string, FunctionParameter>(StringComparer.Ordinal);
        foreach (var parameter in frameFunction.Parameters.Where(parameter => !controlNames.Contains(parameter.Name))
                     .Concat(gameActiveFunction.Parameters)
                     .Concat(renderFunction?.Parameters ?? ImmutableArray<FunctionParameter>.Empty))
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
            .Select(parameter => controlNames.Contains(parameter.Name)
                ? (SemanticExpression)new SemanticSubscriptExpression(
                    new SemanticNameExpression("current_game_controls"),
                    new SemanticTextExpression(parameter.Name))
                : new SemanticNameExpression(parameter.Name))
            .ToImmutableArray();
        var body = ImmutableArray.CreateBuilder<ProgramRequirement>();
        if (controlReader is not null)
        {
            body.Add(new AssignmentRequirement(
                "current_game_controls",
                new SemanticFunctionCallExpression(controlReader.Name, [inputStateExpression!])));
        }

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

        if (renderFunction is not null)
        {
            body.Add(new CallRequirement(renderFunction.Name, renderFunction.Parameters
                .Select(parameter => (SemanticExpression)new SemanticNameExpression(parameter.Name))
                .ToImmutableArray()));
        }

        var loop = new WhileRequirement(
            new SemanticFunctionCallExpression(gameActiveFunction.Name, activeArguments),
            body.ToImmutable());
        var finalState = new SemanticRecordLiteralExpression(stateRecord.Entries
            .Select(field => new SemanticRecordEntry(field.Name, new SemanticNameExpression(field.Name)))
            .ToImmutableArray());
        gameLoopFunction = new FunctionRequirement(
            "run_game_frames",
            parameters.Values.OrderBy(parameter => parameter.Name, StringComparer.Ordinal).ToImmutableArray(),
            ReturnKind: null,
            [loop, new ReturnRequirement(finalState)]);
        return true;
    }
}
