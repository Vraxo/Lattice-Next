using Lattice.Core.Intelligence;

namespace Lattice.Server;

internal sealed record PendingOpenAiToolIntent(
    int ClauseIndex,
    ToolIntent Intent,
    string FunctionName);
