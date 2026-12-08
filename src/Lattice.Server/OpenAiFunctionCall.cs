namespace Lattice.Server;

internal sealed record OpenAiFunctionCall(
    string Name,
    string Arguments);
