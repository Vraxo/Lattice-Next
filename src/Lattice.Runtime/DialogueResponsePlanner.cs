using Lattice.Core.Semantics;

namespace Lattice.Runtime;

internal static class DialogueResponsePlanner
{
    internal static CommunicativeActFormula CreateResponse(CommunicativeActFormula incoming)
    {
        ArgumentNullException.ThrowIfNull(incoming);

        if (incoming.Speaker != DialogueParticipant.User ||
            incoming.Addressee != DialogueParticipant.Assistant)
        {
            throw new ArgumentException("The incoming dialogue act must be addressed to the assistant.", nameof(incoming));
        }

        return incoming with
        {
            Speaker = DialogueParticipant.Assistant,
            Addressee = DialogueParticipant.User
        };
    }
}
