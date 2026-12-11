using Lattice.Client;
using Lattice.Core.Context;

namespace Lattice.Tui;

internal sealed class TuiCandidateEvidenceCommands(
    ILatticeSession session,
    ConversationContext conversationContext)
{
    private const string CommandName = ":review-price";
    private const string AttributeCommandName = ":review-attribute";

    private readonly TuiReviewPriceCommand price = new(session, conversationContext);
    private readonly TuiReviewAttributeCommand attribute = new(session, conversationContext);

    public async ValueTask<bool> TryHandleAsync(string input)
    {
        if (TuiCommandSupport.IsCommand(input, AttributeCommandName))
        {
            return await attribute.TryHandleAttributeAsync(input);
        }

        if (!TuiCommandSupport.IsCommand(input, CommandName))
        {
            return false;
        }

        return await price.TryHandleAsync(input);
    }
}
