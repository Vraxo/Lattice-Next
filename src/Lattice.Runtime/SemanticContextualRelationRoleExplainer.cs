using System.Collections.Immutable;
using System.Globalization;
using Lattice.Client;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

using static Lattice.Runtime.SemanticResponseFormatting;
namespace Lattice.Runtime;

/// <summary>
/// Answers what role a subject plays for another subject in context.
/// </summary>
internal static class SemanticContextualRelationRoleExplainer
{
    internal static bool TryContextualRelationRoleQuery(
        string subjectId,
        string rolePhrase,
        string contextId,
        SemanticWorldModel model,
        SemanticWorldModelReasoner reasoner,
        out string message,
        out ImmutableArray<LatticeEvidence> evidence)
    {
        message = string.Empty;
        evidence = ImmutableArray<LatticeEvidence>.Empty;

        var subject = model.FindConcept(subjectId, SemanticConceptKind.Individual);
        var context = model.FindConcept(contextId, SemanticConceptKind.Individual);
        if (subject is null || context is null)
        {
            return false;
        }

        var normalizedRole = rolePhrase.Replace(' ', '-');
        var roleRelations = model.Relations
            .Where(relation =>
                relation.SubjectKind == SemanticRelationArgumentKind.Individual &&
                relation.ObjectKind == SemanticRelationArgumentKind.Individual &&
                relation.Verb.StartsWith("is ", StringComparison.OrdinalIgnoreCase) &&
                relation.Verb.EndsWith(" of", StringComparison.OrdinalIgnoreCase))
            .Select(relation => new
            {
                Relation = relation,
                Domain = relation.DomainType is null
                    ? null
                    : model.FindConcept(relation.DomainType, SemanticConceptKind.Type),
                Range = relation.RangeType is null
                    ? null
                    : model.FindConcept(relation.RangeType, SemanticConceptKind.Type),
                Role = relation.Verb[3..^3].Replace(' ', '-')
            })
            .Where(candidate =>
                candidate.Domain is not null &&
                candidate.Range is not null &&
                normalizedRole.EndsWith(candidate.Role, StringComparison.OrdinalIgnoreCase) &&
                reasoner.IsInstanceOf(subject.Id, candidate.Range.Id))
            .ToArray();

        if (roleRelations.Length != 1)
        {
            return false;
        }

        var roleRelation = roleRelations[0];
        var candidates = model.RelationAssertions
            .Where(assertion =>
                assertion.Relation == roleRelation.Relation.Id &&
                assertion.Object == subject.Id)
            .Select(assertion => new
            {
                Assertion = assertion,
                Candidate = model.FindConcept(assertion.Subject, SemanticConceptKind.Individual)
            })
            .Where(candidate =>
                candidate.Candidate is not null &&
                reasoner.IsInstanceOf(candidate.Candidate.Id, roleRelation.Domain!.Id))
            .ToArray();

        var contextRelations = model.Relations
            .Where(relation =>
                relation.SubjectKind == SemanticRelationArgumentKind.Individual &&
                relation.ObjectKind == SemanticRelationArgumentKind.Individual)
            .Select(relation => new
            {
                Relation = relation,
                Domain = relation.DomainType is null
                    ? null
                    : model.FindConcept(relation.DomainType, SemanticConceptKind.Type),
                Range = relation.RangeType is null
                    ? null
                    : model.FindConcept(relation.RangeType, SemanticConceptKind.Type)
            })
            .Where(candidate =>
                candidate.Domain is not null &&
                candidate.Range is not null &&
                reasoner.IsInstanceOf(context.Id, candidate.Range.Id))
            .ToArray();

        var matches = candidates
            .Select(candidate => new
            {
                candidate.Assertion,
                Candidate = candidate.Candidate!,
                ContextMatches = contextRelations
                    .Where(contextRelation =>
                        reasoner.IsInstanceOf(candidate.Candidate!.Id, contextRelation.Domain!.Id))
                    .SelectMany(contextRelation => model.RelationAssertions
                        .Where(assertion =>
                            assertion.Subject == candidate.Candidate!.Id &&
                            assertion.Relation == contextRelation.Relation.Id &&
                            assertion.Object == context.Id)
                        .Select(assertion => new
                        {
                            Assertion = assertion,
                            Relation = contextRelation
                        }))
                    .ToArray()
            })
            .Where(candidate => candidate.ContextMatches.Length == 1)
            .ToArray();

        if (matches.Length != 1)
        {
            return false;
        }

        var match = matches[0];
        var contextMatch = match.ContextMatches[0];
        var roleText = $"is the {roleRelation.Relation.Verb[3..]}";
        message = $"{match.Candidate.Label} {roleText} the {subject.Label} in {context.Label}.";

        var sources = new List<SemanticWorldModelSource>
        {
            match.Assertion.Source,
            contextMatch.Assertion.Source
        };
        sources.AddRange(reasoner.GetMembershipEvidence(match.Candidate.Id, roleRelation.Domain!.Id));
        sources.AddRange(reasoner.GetMembershipEvidence(subject.Id, roleRelation.Range!.Id));
        sources.AddRange(reasoner.GetMembershipEvidence(match.Candidate.Id, contextMatch.Relation.Domain!.Id));
        sources.AddRange(reasoner.GetMembershipEvidence(context.Id, contextMatch.Relation.Range!.Id));
        evidence = ImmutableArray.Create(ToEvidence(
            sources.Distinct().ToImmutableArray(),
            LatticeEvidenceKind.Derived));
        return true;
    }
}
