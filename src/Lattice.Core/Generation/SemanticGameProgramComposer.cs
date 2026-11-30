using System.Collections.Immutable;
using Lattice.Core.Reasoning;

namespace Lattice.Core.Generation;

/// <summary>
/// Composes independently projected, language-neutral game mechanics into one ordinary semantic program.
/// The resulting functions remain generic helpers; this does not encode a game loop, renderer, or library API.
/// </summary>
public static class SemanticGameProgramComposer
{
    public static bool TryCreateFromRequest(
        SemanticGameProfile profile,
        string? request,
        out SemanticProgram? program,
        out string? error) =>
        TryCreateFromRequest(profile, request, null, null, out program, out error);

    /// <summary>
    /// Creates game requirements with optional selected-language expressions for sampling each declared input.
    /// API-specific state retrieval and imports are supplied by the caller's language/API knowledge.
    /// </summary>
    public static bool TryCreateFromRequest(
        SemanticGameProfile profile,
        string? request,
        IReadOnlyDictionary<string, SemanticExpression>? inputBindings,
        SemanticExpression? inputStateExpression,
        out SemanticProgram? program,
        out string? error) =>
        TryCreateFromRequest(profile, request, inputBindings, inputStateExpression, null, out program, out error);

    /// <summary>
    /// Creates mechanics, input, and optional graphics requirements. Drawing contracts and input expressions
    /// are supplied by the selected language/API knowledge, never inferred from game names.
    /// </summary>
    public static bool TryCreateFromRequest(
        SemanticGameProfile profile,
        string? request,
        IReadOnlyDictionary<string, SemanticExpression>? inputBindings,
        SemanticExpression? inputStateExpression,
        SemanticGameGraphicsApiContracts? graphicsApiContracts,
        out SemanticProgram? program,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        program = null;
        if (!SemanticGameConfigurationOverrideResolver.TryExtract(profile, request,
                out var overrides, out error))
        {
            return false;
        }

        if (!SemanticGameRequirementProjector.TryCreate(profile, overrides,
                out var configurationProgram, out error) || configurationProgram is null)
        {
            return false;
        }

        if (!SemanticGameMovementRequirementProjector.TryCreate(profile, overrides,
                out var initialValues, out var movementFunction, out error) || movementFunction is null)
        {
            return false;
        }

        if (!SemanticGameInteractionRequirementProjector.TryCreate(profile,
                out var interactionFunction, out error) || interactionFunction is null)
        {
            return false;
        }

        if (!SemanticGameCollisionRequirementProjector.TryAddToUpdateFunction(profile, movementFunction,
                out var collisionFunction, out error) || collisionFunction is null)
        {
            return false;
        }

        if (!SemanticGameScoringRequirementProjector.TryAddToUpdateFunction(profile, collisionFunction, overrides,
                out var scoringFunction, out error) || scoringFunction is null)
        {
            return false;
        }

        if (!SemanticGameWinningRequirementProjector.TryCreateGameActiveFunction(profile, overrides,
                out var activeFunction, out error) || activeFunction is null)
        {
            return false;
        }

        if (!SemanticGameFrameRequirementProjector.TryCreate(interactionFunction, scoringFunction,
                out var frameFunction, out error) || frameFunction is null)
        {
            return false;
        }

        FunctionRequirement? controlReader = null;
        if ((inputBindings is null) != (inputStateExpression is null))
        {
            error = "Game input bindings and the selected-language input-state expression must be supplied together.";
            return false;
        }

        if (inputBindings is not null &&
            !SemanticGameControlInputRequirementProjector.TryCreate(profile, inputBindings,
                out controlReader, out error))
        {
            return false;
        }

        FunctionRequirement? renderFunction = null;
        if (graphicsApiContracts is not null &&
            !SemanticGameRenderRequirementProjector.TryCreate(profile,
                graphicsApiContracts.RectangleDraw,
                graphicsApiContracts.CircleDraw,
                graphicsApiContracts.ClearSurface,
                graphicsApiContracts.PresentSurface,
                out renderFunction, out error))
        {
            return false;
        }

        if (!SemanticGameLoopRequirementProjector.TryCreate(frameFunction, scoringFunction, activeFunction,
                controlReader, inputStateExpression, renderFunction, out var gameLoopFunction, out error) || gameLoopFunction is null)
        {
            return false;
        }

        var requirements = configurationProgram.Requirements.ToBuilder();
        requirements.AddRange(initialValues);
        requirements.Add(interactionFunction);
        requirements.Add(scoringFunction);
        requirements.Add(activeFunction);
        if (controlReader is not null)
        {
            requirements.Add(controlReader);
        }
        requirements.Add(frameFunction);
        if (renderFunction is not null)
        {
            requirements.Add(renderFunction);
        }
        requirements.Add(gameLoopFunction);
        program = new SemanticProgram(requirements.ToImmutable());
        error = null;
        return true;
    }
}
