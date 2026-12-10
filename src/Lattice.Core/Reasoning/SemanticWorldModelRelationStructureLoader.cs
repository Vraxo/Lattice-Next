using System.Collections.Immutable;

namespace Lattice.Core.Reasoning;

internal static class SemanticWorldModelRelationStructureLoader
{
    internal static bool TryCreateRelations(
        SemanticWorldModelLoader.SemanticWorldModelDocument document,
        IReadOnlyDictionary<string, SemanticConcept> concepts,
        out ImmutableArray<SemanticRelationDefinition> relations,
        out string? error)
    {
        relations = ImmutableArray<SemanticRelationDefinition>.Empty;
        error = null;
        var builder = ImmutableArray.CreateBuilder<SemanticRelationDefinition>(document.Relations.Count + 2);
        var identifiers = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in document.Relations)
        {
            if (item is null ||
                !SemanticWorldModelValidation.IsValidId(item.Id) ||
                !Enum.TryParse<SemanticRelationArgumentKind>(item.SubjectKind, true, out var subjectKind) ||
                !Enum.IsDefined(subjectKind) ||
                !Enum.TryParse<SemanticRelationArgumentKind>(item.ObjectKind, true, out var objectKind) ||
                !Enum.IsDefined(objectKind) ||
                string.IsNullOrWhiteSpace(item.Verb) ||
                item.Verb.Length > 80 ||
                (item.ObjectRole is not null && item.ObjectRole.Length > 80) ||
                item.Order is < 0 or > 1000 ||
                item.ComparisonPriority is < 0 or > 1000 ||
                (item.Domain is not null && !SemanticWorldModelValidation.IsType(concepts, item.Domain)) ||
                (item.Range is not null && !SemanticWorldModelValidation.IsType(concepts, item.Range)) ||
                (subjectKind == SemanticRelationArgumentKind.Type && item.Domain is not null) ||
                (objectKind == SemanticRelationArgumentKind.Type && item.Range is not null) ||
                !identifiers.Add(item.Id))
            {
                error = "Every relation requires a unique id, valid argument kinds, optional valid domain/range types, and valid language metadata.";
                return false;
            }

            var validDomain = item.Id == "instance-of"
                ? subjectKind == SemanticRelationArgumentKind.Individual && item.Domain is null
                : subjectKind switch
                {
                    SemanticRelationArgumentKind.Individual => SemanticWorldModelValidation.IsType(concepts, item.Domain),
                    SemanticRelationArgumentKind.Type => item.Domain is null,
                    _ => false
                };
            var validRange = objectKind switch
            {
                SemanticRelationArgumentKind.Individual => SemanticWorldModelValidation.IsType(concepts, item.Range),
                SemanticRelationArgumentKind.Type => item.Range is null,
                _ => false
            };

            if (!validDomain || !validRange ||
                (item.Id == "is-a" &&
                    (subjectKind != SemanticRelationArgumentKind.Type ||
                     objectKind != SemanticRelationArgumentKind.Type)) ||
                (item.Id == "instance-of" &&
                    (subjectKind != SemanticRelationArgumentKind.Individual ||
                     objectKind != SemanticRelationArgumentKind.Type ||
                     item.Domain is not null ||
                     item.Range is not null)))
            {
                error = $"Relation '{item.Id}' has an invalid argument-kind declaration.";
                return false;
            }

            builder.Add(new SemanticRelationDefinition(
                item.Id,
                item.Domain,
                item.Range,
                item.Verb,
                item.ObjectRole,
                item.Order,
                item.ComparisonPriority,
                subjectKind,
                objectKind));
        }

        if (document.FormatVersion < 3)
        {
            if (!identifiers.Contains("is-a"))
            {
                builder.Add(new SemanticRelationDefinition(
                    "is-a", null, null, "is a", null, 0, 0,
                    SemanticRelationArgumentKind.Type,
                    SemanticRelationArgumentKind.Type));
            }

            if (!identifiers.Contains("instance-of"))
            {
                builder.Add(new SemanticRelationDefinition(
                    "instance-of", null, null, "is an instance of", null, 0, 0,
                    SemanticRelationArgumentKind.Individual,
                    SemanticRelationArgumentKind.Type));
            }
        }

        if (document.FormatVersion >= 3 &&
            (!builder.Any(relation =>
                relation.Id == "is-a" &&
                relation.SubjectKind == SemanticRelationArgumentKind.Type &&
                relation.ObjectKind == SemanticRelationArgumentKind.Type) ||
             !builder.Any(relation =>
                relation.Id == "instance-of" &&
                relation.SubjectKind == SemanticRelationArgumentKind.Individual &&
                relation.ObjectKind == SemanticRelationArgumentKind.Type)))
        {
            error = "Version 3+ semantic world models require both is-a (type-to-type) and instance-of (individual-to-type) relations.";
            return false;
        }

        relations = builder.ToImmutable();
        return true;
    }
}
