using Lattice.Client;
using Lattice.Core.Context;

namespace Lattice.Repl;

internal sealed class ReplCandidateEvidenceCommands(
    ILatticeSession session,
    ConversationContext conversationContext)
{
    private const string CommandName = ":review-price";
    private const string AttributeCommandName = ":review-attribute";

    private readonly ReplReviewPriceCommand price = new(session, conversationContext);
    private readonly ReplReviewAttributeCommand attribute = new(session, conversationContext);

    public async ValueTask<bool> TryHandleAsync(string input)
    {
        if (ReplCommandSupport.IsCommand(input, AttributeCommandName))
        {
            return await attribute.TryHandleAttributeAsync(input);
        }

        if (!ReplCommandSupport.IsCommand(input, CommandName))
        {
            return false;
        }

        return await price.TryHandleAsync(input);
    }
}
