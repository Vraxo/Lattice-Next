using Lattice.Client;
using Lattice.Core.Context;

namespace Lattice.Server;

internal sealed record OpenAiChatCompletionExecution(
    LatticeTurnResult? LastTurn,
    LatticeAcceptanceCriteriaEvaluation? AcceptanceCriteriaEvaluation,
    string? CompletedToolReasoning,
    string? CompletedToolContent,
    string? Error)
{
    public bool IsSuccess => Error is null;

    public static OpenAiChatCompletionExecution Failed(string error) =>
        new(null, null, null, null, error);
}
