using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Intelligence;
using Lattice.Translators.LmStudio;

namespace Lattice.Tui;

internal sealed class TuiSessionCommands
{
    private readonly TuiPermissionCommands permissionCommands;
    private readonly TuiToolCommands toolCommands;
    private readonly TuiCandidateEvidenceCommands candidateEvidenceCommands;
    private readonly TuiStatusCommand statusCommand;
    private readonly TuiObjectiveExplanationCommand objectiveExplanationCommand;
    private readonly TuiToolIntentCommand toolIntentCommand;

    public TuiSessionCommands(
        TuiToolAccess toolAccess,
        ConversationContext conversationContext,
        ILatticeSession session,
        ToolIntentResolver toolIntentResolver,
        LmStudioConfigurationStore configurationStore,
        bool configurationLoaded,
        TuiTranslationCommands translationCommands)
    {
        permissionCommands = new TuiPermissionCommands(
            toolAccess,
            configurationStore,
            configurationLoaded,
            translationCommands);
        toolCommands = new TuiToolCommands(toolAccess, conversationContext, translationCommands);
        candidateEvidenceCommands = new TuiCandidateEvidenceCommands(session, conversationContext);
        statusCommand = new TuiStatusCommand(
            session,
            toolAccess,
            translationCommands);
        objectiveExplanationCommand = new TuiObjectiveExplanationCommand(session);
        toolIntentCommand = new TuiToolIntentCommand(
            toolAccess,
            conversationContext,
            toolIntentResolver,
            translationCommands);
    }

    public async ValueTask<bool> TryHandleAsync(string input)
    {
        if (await permissionCommands.TryHandleAsync(input))
        {
            return true;
        }

        if (await toolCommands.TryHandleAsync(input))
        {
            return true;
        }

        if (await candidateEvidenceCommands.TryHandleAsync(input))
        {
            return true;
        }

        if (await statusCommand.TryHandleAsync(input))
        {
            return true;
        }

        if (await objectiveExplanationCommand.TryHandleAsync(input))
        {
            return true;
        }

        return await toolIntentCommand.TryHandleAsync(input);
    }
}
