using Lattice.Core.Tools;

namespace Lattice.Server;

internal sealed record PendingOpenAiToolIntent(
    int ClauseIndex,
    ToolIntent Intent,
    string FunctionName);
