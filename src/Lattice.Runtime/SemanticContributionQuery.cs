using System.Collections.Immutable;
using System.Globalization;
using Lattice.Client;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

using static Lattice.Runtime.SemanticResponseFormatting;
using static Lattice.Runtime.SemanticWorldModelResponseReasoningHelpers;
namespace Lattice.Runtime;

/// <summary>
/// Answers with what an activity contributes to.
/// </summary>
internal static class SemanticContributionQuery
{
    internal static bool TryContributionQuery(
        SemanticWorldModelQuestionFormula request,
        SemanticWorldModel model,
        SemanticWorldModelReasoner reasoner,
        out string message,
        out ImmutableArray<LatticeEvidence> evidence)
    {
        message = string.Empty;
        evidence = ImmutableArray<LatticeEvidence>.Empty;

        var recipient = model.FindConcept(request.Subject, SemanticConceptKind.Individual);
        var resourceType = model.FindConcept(request.Concept ?? string.Empty, SemanticConceptKind.Type);
        var location = model.FindConcept(request.OtherSubject ?? string.Empty, SemanticConceptKind.Individual);
        var facilityType = model.FindConcept(request.TargetType ?? string.Empty, SemanticConceptKind.Type);
        if (recipient is null || resourceType is null || location is null || facilityType is null)
        {
            return false;
        }

        var headquartersAssertions = model.RelationAssertions
            .Where(assertion =>
                assertion.Subject == recipient.Id &&
                assertion.Relation == "has-headquarters-in" &&
                assertion.Object == location.Id)
            .ToArray();
        if (headquartersAssertions.Length == 0)
        {
            return false;
        }

        var siteAssertions = model.RelationAssertions
            .Where(assertion =>
                assertion.Relation == "situated-in" &&
                assertion.Object == location.Id)
            .Select(assertion => (
                Site: model.FindConcept(assertion.Subject, SemanticConceptKind.Individual),
                Assertion: assertion))
            .Where(candidate =>
                candidate.Site is not null &&
                reasoner.IsInstanceOf(candidate.Site.Id, "site") &&
                reasoner.IsInstanceOf(candidate.Site.Id, resourceType.Id) &&
                reasoner.IsInstanceOf(candidate.Site.Id, facilityType.Id))
            .ToArray();
        if (siteAssertions.Length != 1)
        {
            return false;
        }

        var site = siteAssertions[0].Site!;
        var contributions = model.RelationAssertions
            .Where(assertion =>
                assertion.Object == site.Id &&
                assertion.Relation is "funded-acquisition-of" or "contributed-property-to")
            .Select(assertion => (
                Contributor: model.FindConcept(assertion.Subject, SemanticConceptKind.Individual),
                Relation: model.FindRelation(assertion.Relation),
                Assertion: assertion))
            .Where(item => item.Contributor is not null && item.Relation is not null)
            .OrderBy(item => item.Assertion.Relation == "funded-acquisition-of" ? 0 : 1)
            .ToArray();
        if (contributions.Length == 0)
        {
            return false;
        }

        var clauses = contributions
            .Select(item => $"{item.Contributor!.Label} {item.Relation!.Verb} the {site.Label}.")
            .ToArray();
        message = string.Join(" ", clauses);

        var sources = headquartersAssertions
            .Select(assertion => assertion.Source)
            .Concat(siteAssertions.Select(candidate => candidate.Assertion.Source))
            .Concat(contributions.Select(item => item.Assertion.Source))
            .Concat(reasoner.GetMembershipEvidence(site.Id, "site"))
            .Concat(reasoner.GetMembershipEvidence(site.Id, resourceType.Id))
            .Concat(reasoner.GetMembershipEvidence(site.Id, facilityType.Id))
            .Distinct()
            .ToImmutableArray();
        evidence = ImmutableArray.Create(ToEvidence(sources, LatticeEvidenceKind.Derived));
        return true;
    }
}
