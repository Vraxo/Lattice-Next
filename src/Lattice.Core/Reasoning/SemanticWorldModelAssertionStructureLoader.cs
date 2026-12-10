using System.Collections.Immutable;

namespace Lattice.Core.Reasoning;

internal static class SemanticWorldModelAssertionStructureLoader
{
    internal static bool TryCreateAssertions(
        SemanticWorldModelLoader.SemanticWorldModelDocument document,
        IReadOnlyDictionary<string, SemanticConcept> concepts,
        IReadOnlyDictionary<string, SemanticRelationDefinition> relations,
        out ImmutableArray<SemanticRelationAssertion> relationAssertions,
        out string? error)
    {
        relationAssertions = ImmutableArray<SemanticRelationAssertion>.Empty;
        error = null;
        var legacyTypeAssertions = document.TypeAssertions ?? [];
        var relationBuilder = ImmutableArray.CreateBuilder<SemanticRelationAssertion>(
            document.RelationAssertions.Count +
            legacyTypeAssertions.Count +
            (document.FormatVersion < 3
                ? document.Definitions.Sum(definition => definition.Parents?.Count ?? 0)
                : 0));
        var relationKeys = new HashSet<string>(StringComparer.Ordinal);

        if (document.FormatVersion >= 3 && document.TypeAssertions is not null)
        {
            error = "Version 3+ models represent membership with instance-of relation assertions, not typeAssertions.";
            return false;
        }

        foreach (var item in document.RelationAssertions)
        {
            if (item is null ||
                !relations.TryGetValue(item.Relation, out var relation) ||
                !SemanticWorldModelValidation.IsRelationArgument(concepts, item.Subject, relation.SubjectKind) ||
                !SemanticWorldModelValidation.IsRelationArgument(concepts, item.Object, relation.ObjectKind) ||
                (document.FormatVersion >= 3 &&
                    (item.SourceText is not null || item.SourceUrl is not null)) ||
                !relationKeys.Add($"{item.Subject}:{item.Relation}:{item.Object}"))
            {
                error = "Every relation assertion requires arguments of the declared kinds and a unique declared relation.";
                return false;
            }

            var sourceId = $"{document.Id}:relation:{item.Subject}:{item.Relation}:{item.Object}";
            relationBuilder.Add(new SemanticRelationAssertion(
                item.Subject,
                item.Relation,
                item.Object,
                new SemanticWorldModelSource(sourceId)));
        }

        foreach (var item in legacyTypeAssertions)
        {
            if (document.FormatVersion >= 3 ||
                item is null ||
                !SemanticWorldModelValidation.IsIndividual(concepts, item.Individual) ||
                !SemanticWorldModelValidation.IsType(concepts, item.Type))
            {
                error = "Legacy type assertions must reference a declared individual and type.";
                return false;
            }

            var key = $"{item.Individual}:instance-of:{item.Type}";
            if (!relationKeys.Add(key))
            {
                error = "A legacy instance-of assertion is duplicated.";
                return false;
            }

            relationBuilder.Add(new SemanticRelationAssertion(
                item.Individual,
                "instance-of",
                item.Type,
                new SemanticWorldModelSource($"{document.Id}:instance-of:{item.Individual}:{item.Type}")));
        }

        if (document.FormatVersion < 3)
        {
            foreach (var definition in document.Definitions)
            {
                foreach (var parent in definition.Parents ?? [])
                {
                    var key = $"{definition.Concept}:is-a:{parent}";
                    if (!relationKeys.Add(key))
                    {
                        error = "A legacy type hierarchy contains duplicate parent relations.";
                        return false;
                    }

                    relationBuilder.Add(new SemanticRelationAssertion(
                        definition.Concept,
                        "is-a",
                        parent,
                        new SemanticWorldModelSource($"{document.Id}:is-a:{definition.Concept}:{parent}")));
                }
            }
        }

        relationAssertions = relationBuilder.ToImmutable();
        return true;
    }
}
