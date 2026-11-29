namespace Lattice.Core.Generation;

/// <summary>
/// Limits the size of one planning run so a pathological requirement tree cannot exhaust
/// the generator's search budget.
/// </summary>
internal static class PlanLimits
{
    internal const int MaximumDepth = 4;
    internal const int MaximumRequirements = 64;
    internal const int MaximumStatements = 256;
}
