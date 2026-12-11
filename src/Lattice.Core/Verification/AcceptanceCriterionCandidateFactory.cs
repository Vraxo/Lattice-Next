using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Lattice.Core.Generation;

namespace Lattice.Core.Verification;

internal static class AcceptanceCriterionCandidateFactory
{
    internal static void AddSort(
        string resultName,
        bool descending,
        string sourcePath,
        string sourceType,
        string? functionName,
        ImmutableArray<AcceptanceCriterionCandidate>.Builder candidates)
    {
        var direction = descending ? "descending" : "ascending";
        var description = sourceType == nameof(SortRequirement)
            ? $"The result collection '{resultName}' is ordered in {direction} order by its declared key."
            : functionName is null
                ? $"The program sorts its values in {direction} order by the declared key."
                : $"The function '{functionName}' returns values sorted in {direction} order by the declared key.";
        candidates.Add(new AcceptanceCriterionCandidate(
            new AcceptanceCriterion(CreateId("sort", sourcePath), description, Kind: AcceptanceCriterionKind.Sorting),
            SourceRequirementPath: sourcePath,
            SourceRequirementType: sourceType));
    }

    internal static void AddFilter(
        string resultName,
        string sourcePath,
        string sourceType,
        string? functionName,
        ImmutableArray<AcceptanceCriterionCandidate>.Builder candidates)
    {
        var description = sourceType == nameof(FilterRequirement)
            ? $"The result collection '{resultName}' contains only source items that satisfy its declared predicate."
            : functionName is null
                ? "The program filters its source to items that satisfy the declared predicate."
                : $"The function '{functionName}' returns only items that satisfy its declared predicate.";
        candidates.Add(new AcceptanceCriterionCandidate(
            new AcceptanceCriterion(CreateId("filter", sourcePath), description, Kind: AcceptanceCriterionKind.Filtering),
            SourceRequirementPath: sourcePath,
            SourceRequirementType: sourceType));
    }

    private static string CreateId(string kind, string sourcePath)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sourcePath)))
            .ToLowerInvariant()[..10];
        return $"program-{kind}-{hash}";
    }
}
