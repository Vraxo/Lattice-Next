namespace Lattice.Core.Semantics;

public enum CommunicativeActKind
{
    Greeting
}

public enum DialogueParticipant
{
    User,
    Assistant
}

public enum DialogueRegister
{
    Casual,
    Neutral
}

public sealed record CommunicativeActFormula(
    CommunicativeActKind Kind,
    DialogueParticipant Speaker,
    DialogueParticipant Addressee,
    DialogueRegister Register) : SemanticFormula;
