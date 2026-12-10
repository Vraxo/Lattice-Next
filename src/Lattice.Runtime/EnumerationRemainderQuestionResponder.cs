using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>
/// Answers "who is the missing member of this family/group" questions: it words the missing position,
/// singularizes the group name, checks the anchor against the modeled family role, and assembles the
/// evidence that supports the answer.
/// </summary>
internal static class EnumerationRemainderQuestionResponder
{
    internal static LatticeUtteranceResult Process(
        SemanticUtterance utterance,
        EnumerationRemainderQuestionFormula question,
        SemanticWorldModel semanticWorldModel,
        SemanticWorldModelReasoner semanticWorldModelReasoner)
    {
        var ordinal = question.MissingPosition switch
        {
            1 => "first",
            2 => "second",
            3 => "third",
            4 => "fourth",
            5 => "fifth",
            6 => "sixth",
            7 => "seventh",
            8 => "eighth",
            9 => "ninth",
            10 => "tenth",
            _ => $"{question.MissingPosition}{GetOrdinalSuffix(question.MissingPosition)}"
        };
        var group = SingularizeEnumerationGroup(question.Group);
        var member = char.ToUpperInvariant(question.Member[0]) + question.Member[1..];
        var requiredType = group switch
        {
            "daughter" => "female-person",
            "son" => "male-person",
            "child" => "person",
            _ => null
        };

        if (requiredType is not null)
        {
            var anchor = semanticWorldModel.FindConcept(question.Member, SemanticConceptKind.Individual);
            if (anchor is null ||
                question.ExpectedCount < 2 ||
                question.MissingPosition != question.ExpectedCount ||
                question.NamedMembers.IsDefault ||
                question.NamedMembers.Length != question.ExpectedCount - 1 ||
                question.NamedMembers.Distinct(StringComparer.Ordinal).Count() != question.NamedMembers.Length ||
                question.NamedMembers.Contains(question.Member, StringComparer.Ordinal) ||
                !semanticWorldModelReasoner.IsInstanceOf(anchor.Id, requiredType))
            {
                return new LatticeUtteranceResult(
                    LatticeUtteranceResultKind.InformationUnavailable,
                    "I cannot identify the missing family member from the stated relationships and available type knowledge.",
                    SemanticFormatter.Format(utterance),
                    SupportingEvidence: ImmutableArray<LatticeEvidence>.Empty);
            }

            var membershipPremise = new LatticeEvidence(
                LatticeEvidenceKind.Asserted,
                LatticeEvidencePolarity.Positive,
                semanticWorldModelReasoner.GetMembershipEvidence(anchor.Id, requiredType)
                    .Select(source => new LatticeEvidenceSource(
                        LatticeKnowledgeSourceKind.FoundationalKnowledge,
                        $"{anchor.Label} is modeled as a {group}.",
                        source.SourceId,
                        null))
                    .ToImmutableArray(),
                ImmutableArray<LatticeEvidence>.Empty);
            var userPremise = new LatticeEvidence(
                LatticeEvidenceKind.Asserted,
                LatticeEvidencePolarity.Positive,
                ImmutableArray.Create(new LatticeEvidenceSource(
                    LatticeKnowledgeSourceKind.UserAssertion,
                    utterance.SourceText,
                    "family-set-description",
                    null)),
                ImmutableArray<LatticeEvidence>.Empty);
            var derivedEvidence = new LatticeEvidence(
                LatticeEvidenceKind.Derived,
                LatticeEvidencePolarity.Positive,
                ImmutableArray<LatticeEvidenceSource>.Empty,
                ImmutableArray.Create(userPremise, membershipPremise));

            return new LatticeUtteranceResult(
                LatticeUtteranceResultKind.QuestionAnswered,
                $"The {ordinal} {group} is {member}.",
                SemanticFormatter.Format(utterance),
                SupportingEvidence: ImmutableArray.Create(derivedEvidence));
        }
        var source = new LatticeEvidenceSource(
            LatticeKnowledgeSourceKind.UserAssertion,
            utterance.SourceText,
            SourceId: null,
            ResolvedReferent: null);
        var evidence = new LatticeEvidence(
            LatticeEvidenceKind.Derived,
            LatticeEvidencePolarity.Positive,
            ImmutableArray.Create(source),
            ImmutableArray<LatticeEvidence>.Empty);

        return new LatticeUtteranceResult(
            LatticeUtteranceResultKind.QuestionAnswered,
            $"The {ordinal} {group} is {member}.",
            SemanticFormatter.Format(utterance),
            SupportingEvidence: ImmutableArray.Create(evidence));
    }

    private static string SingularizeEnumerationGroup(string group) =>
        group switch
        {
            "children" => "child",
            "people" => "person",
            "men" => "man",
            "women" => "woman",
            "mice" => "mouse",
            "geese" => "goose",
            "teeth" => "tooth",
            "feet" => "foot",
            _ when group.EndsWith("ies", StringComparison.Ordinal) => $"{group[..^3]}y",
            _ when group.EndsWith("sses", StringComparison.Ordinal) ||
                   group.EndsWith("shes", StringComparison.Ordinal) ||
                   group.EndsWith("ches", StringComparison.Ordinal) ||
                   group.EndsWith("xes", StringComparison.Ordinal) ||
                   group.EndsWith("zes", StringComparison.Ordinal) => group[..^2],
            _ when group.EndsWith("s", StringComparison.Ordinal) &&
                   !group.EndsWith("ss", StringComparison.Ordinal) => group[..^1],
            _ => group
        };

    private static string GetOrdinalSuffix(int value)
    {
        var lastTwoDigits = value % 100;
        if (lastTwoDigits is 11 or 12 or 13)
        {
            return "th";
        }

        return (value % 10) switch
        {
            1 => "st",
            2 => "nd",
            3 => "rd",
            _ => "th"
        };
    }
}
