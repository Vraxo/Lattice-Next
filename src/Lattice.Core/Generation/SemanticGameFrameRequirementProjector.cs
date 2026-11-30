using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Connects the geometry detector to the state-update function for one game frame. Geometry inputs and
/// control/state inputs remain ordinary parameters; interaction flags flow from the detector's returned
/// record into the matching update parameters.
/// </summary>
public static class SemanticGameFrameRequirementProjector
{
    public static bool TryCreate(
        FunctionRequirement interactionDetector,
        FunctionRequirement stateUpdater,
        out FunctionRequirement? frameFunction,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(interactionDetector);
        ArgumentNullException.ThrowIfNull(stateUpdater);
        frameFunction = null;
        error = null;

        if (interactionDetector.Name != "detect_game_interactions" ||
            stateUpdater.Name != "advance_game_state" ||
            interactionDetector.Body.IsDefaultOrEmpty ||
            interactionDetector.Body[^1] is not ReturnRequirement detectorReturn ||
            detectorReturn.Value is not SemanticRecordLiteralExpression eventRecord)
        {
            error = "A game frame requires the projected interaction detector and state updater functions.";
            return false;
        }

        if (!eventRecord.Entries.All(entry => SemanticExpressionAnalysis.IsBoolean(entry.Value)))
        {
            error = "The interaction detector must return only Boolean event predicates.";
            return false;
        }

        var eventNames = eventRecord.Entries.Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal);
        var frameParameters = new Dictionary<string, FunctionParameter>(StringComparer.Ordinal);
        foreach (var parameter in interactionDetector.Parameters.Concat(
                     stateUpdater.Parameters.Where(parameter => !eventNames.Contains(parameter.Name))))
        {
            if (frameParameters.TryGetValue(parameter.Name, out var existing) && existing.Kind != parameter.Kind)
            {
                error = $"The frame input '{parameter.Name}' has incompatible declared kinds.";
                return false;
            }

            frameParameters[parameter.Name] = parameter;
        }

        var detectorArguments = interactionDetector.Parameters
            .Select(parameter => (SemanticExpression)new SemanticNameExpression(parameter.Name))
            .ToImmutableArray();
        var body = ImmutableArray.CreateBuilder<ProgramRequirement>();
        body.Add(new AssignmentRequirement(
            "frame_interactions",
            new SemanticFunctionCallExpression(interactionDetector.Name, detectorArguments)));

        var updaterArguments = ImmutableArray.CreateBuilder<SemanticExpression>(stateUpdater.Parameters.Length);
        foreach (var parameter in stateUpdater.Parameters)
        {
            if (eventNames.Contains(parameter.Name))
            {
                if (parameter.Kind != SemanticValueKind.Boolean)
                {
                    error = $"Interaction input '{parameter.Name}' must be Boolean in both frame functions.";
                    return false;
                }

                updaterArguments.Add(new SemanticSubscriptExpression(
                    new SemanticNameExpression("frame_interactions"),
                    new SemanticTextExpression(parameter.Name)));
            }
            else
            {
                updaterArguments.Add(new SemanticNameExpression(parameter.Name));
            }
        }

        body.Add(new ReturnRequirement(
            new SemanticFunctionCallExpression(stateUpdater.Name, updaterArguments.ToImmutable())));
        frameFunction = new FunctionRequirement(
            "advance_game_frame",
            frameParameters.Values.OrderBy(parameter => parameter.Name, StringComparer.Ordinal).ToImmutableArray(),
            ReturnKind: null,
            body.ToImmutable());
        return true;
    }
}
