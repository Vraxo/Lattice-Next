namespace Lattice.Core.Semantics;

public enum CommunicativeActKind
{
    Greeting
}

public enum DialogueRegister
{
    Casual,
    Neutral
}

public sealed record CommunicativeActFormula(
    CommunicativeActKind Kind,
    DialogueRegister Register) : SemanticFormula;
