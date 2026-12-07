namespace Lattice.Client;

public sealed record LatticeAcceptanceCriteriaResult(
    bool IsSuccess,
    string? Error = null)
{
    public static LatticeAcceptanceCriteriaResult Accepted() => new(true);

    public static LatticeAcceptanceCriteriaResult Rejected(string error) => new(false, error);
}
