using System.Collections.Immutable;
using Lattice.Core.Reasoning;

namespace Lattice.Runtime;

/// <summary>
/// Finds the unique shortest relation path between two concepts when one exists.
/// </summary>
internal static class RelationPathFinder
{
    internal static bool TryFindUniqueShortestRelationPath(
        string start,
        string target,
        SemanticWorldModel model,
        out ImmutableArray<SemanticRelationAssertion> path)
    {
        const int maximumDepth = 3;
        path = [];
        var pending = new Queue<(
            string Node,
            ImmutableArray<SemanticRelationAssertion> Path,
            HashSet<string> Visited)>();
        pending.Enqueue((start, [], new HashSet<string>(StringComparer.Ordinal) { start }));
        int? shortestDepth = null;
        var shortestPaths = new List<ImmutableArray<SemanticRelationAssertion>>();

        while (pending.TryDequeue(out var current))
        {
            if (current.Path.Length >= maximumDepth ||
                (shortestDepth.HasValue && current.Path.Length >= shortestDepth.Value))
            {
                continue;
            }

            foreach (var assertion in model.RelationAssertions.Where(assertion =>
                assertion.Subject == current.Node || assertion.Object == current.Node))
            {
                var relation = model.FindRelation(assertion.Relation);
                if (relation is null ||
                    relation.SubjectKind != SemanticRelationArgumentKind.Individual ||
                    relation.ObjectKind != SemanticRelationArgumentKind.Individual)
                {
                    continue;
                }

                var nextNode = assertion.Subject == current.Node
                    ? assertion.Object
                    : assertion.Subject;
                if (current.Visited.Contains(nextNode))
                {
                    continue;
                }

                var nextPath = current.Path.Add(assertion);
                if (nextNode == target)
                {
                    shortestDepth ??= nextPath.Length;
                    if (nextPath.Length == shortestDepth.Value)
                    {
                        shortestPaths.Add(nextPath);
                    }

                    continue;
                }

                if (!shortestDepth.HasValue || nextPath.Length < shortestDepth.Value)
                {
                    var visited = new HashSet<string>(current.Visited, StringComparer.Ordinal)
                    {
                        nextNode
                    };
                    pending.Enqueue((nextNode, nextPath, visited));
                }
            }
        }

        if (shortestPaths.Count != 1)
        {
            return false;
        }

        path = shortestPaths[0];
        return true;
    }
}
