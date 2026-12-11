using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Reasoning;

using static Lattice.Runtime.SemanticResponseFormatting;
namespace Lattice.Runtime;

internal static class CreativeIdeasResponder
{
    internal static bool TryCreativeIdeas(
        string requestedCategory,
        string? companyName,
        SemanticWorldModel model,
        SemanticWorldModelReasoner reasoner,
        out string message,
        out ImmutableArray<LatticeEvidence> evidence)
    {
        message = string.Empty;
        evidence = ImmutableArray<LatticeEvidence>.Empty;

        if (requestedCategory == "business-ideas")
        {
            return BusinessIdeasResponder.TryBusinessIdeas(companyName, model, reasoner, out message, out evidence);
        }

        var category = model.FindConcept(requestedCategory, SemanticConceptKind.Individual);
        if (category is null)
        {
            return false;
        }

        var ideaAssertions = reasoner.GetRelations(category.Id, "has-diy-idea");
        if (ideaAssertions.IsDefaultOrEmpty)
        {
            return false;
        }

        var ideas = new List<(string Label, string Materials, string Method, string Attachment)>();
        var sources = new List<SemanticWorldModelSource>();
        foreach (var assertion in ideaAssertions)
        {
            var idea = model.FindConcept(assertion.Object, SemanticConceptKind.Individual);
            if (idea is null)
            {
                continue;
            }

            var materials = reasoner.GetRelations(idea.Id, "uses-material")
                .Select(item => model.FindConcept(item.Object, SemanticConceptKind.Individual))
                .Where(item => item is not null)
                .Select(item => item!.Label)
                .ToArray();
            var methods = reasoner.GetRelations(idea.Id, "made-by-method")
                .Select(item => model.FindConcept(item.Object, SemanticConceptKind.Individual))
                .Where(item => item is not null)
                .Select(item => item!.Label)
                .ToArray();
            var attachments = reasoner.GetRelations(idea.Id, "attaches-with")
                .Select(item => model.FindConcept(item.Object, SemanticConceptKind.Individual))
                .Where(item => item is not null)
                .Select(item => item!.Label)
                .ToArray();
            if (materials.Length == 0 || methods.Length == 0 || attachments.Length == 0)
            {
                continue;
            }

            ideas.Add((
                idea.Label,
                JoinConditions(materials),
                JoinConditions(methods),
                JoinConditions(attachments)));
            sources.Add(assertion.Source);
            sources.AddRange(reasoner.GetRelations(idea.Id, "uses-material").Select(item => item.Source));
            sources.AddRange(reasoner.GetRelations(idea.Id, "made-by-method").Select(item => item.Source));
            sources.AddRange(reasoner.GetRelations(idea.Id, "attaches-with").Select(item => item.Source));
        }

        if (ideas.Count == 0)
        {
            return false;
        }

        var suggestions = ideas.Select((idea, index) =>
            $"{index + 1}. **{Capitalize(idea.Label)}** — Materials: {idea.Materials}. Make it by {idea.Method}; attach it with {IndefinitePhrase(idea.Attachment)}.");
        message = $"Here are some DIY ideas for {category.Label}:\n{string.Join("\n", suggestions)}";
        evidence = ImmutableArray.Create(ToEvidence(
            sources.Distinct().ToImmutableArray(),
            LatticeEvidenceKind.Derived));
        return true;
    }
}
