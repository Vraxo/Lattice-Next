using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Reasoning;
using Lattice.Core.Generation;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

using static Lattice.Runtime.TaskRequestResponderHelpers;

/// <summary>
/// The one entry point for every request that asks for a program or a script, whichever application it names.
/// Nothing here knows an application, a task, or an API: the request supplies the task and the application,
/// the domain knowledge supplies the steps, their effects, their argument kinds, their bindings, the APIs they
/// reach, and the safety notes, and the selected language pack supplies the syntax. A request whose task or
/// application the knowledge does not model is refused so that the caller reports it as unavailable instead of
/// inventing a program.
/// </summary>
internal static class TaskProgramGenerationResponder
{
    internal static bool TryGenerateProgram(
        TaskRequestFormula request,
        SemanticWorldModel model,
        SemanticWorldModelReasoner reasoner,
        out string message,
        out ImmutableArray<LatticeEvidence> evidence,
        out LatticeGeneratedArtifact? generatedArtifact)
    {
        message = string.Empty;
        evidence = ImmutableArray<LatticeEvidence>.Empty;
        generatedArtifact = null;

        if (request.Scope != "program-generation")
        {
            return false;
        }

        var task = model.FindConcept(request.Subject, SemanticConceptKind.Individual);
        var slotValues = ImmutableDictionary.Create<string, string>(StringComparer.Ordinal);
        if (task is null &&
            model.TryMatchLexeme(request.Phrase, out var matchedTask, out var matchedLexeme, out var captures))
        {
            if (!TryResolveSlots(model, reasoner, matchedLexeme!, captures, out slotValues))
            {
                return false;
            }

            task = matchedTask;
        }

        var application = model.FindConcept(request.Context, SemanticConceptKind.Individual);
        if (task is null ||
            application is null ||
            !reasoner.IsInstanceOf(task.Id, "code-generation-task") ||
            !reasoner.IsInstanceOf(application.Id, "software-application"))
        {
            return false;
        }

        var languageAssertions = reasoner.GetRelations(application.Id, "application-uses-language");
        var languageAssertion = languageAssertions.Length == 1 ? languageAssertions[0] : null;
        var language = languageAssertion is null
            ? null
            : model.FindConcept(languageAssertion.Object, SemanticConceptKind.Individual);
        if (language is null || !reasoner.IsInstanceOf(language.Id, "programming-language"))
        {
            return false;
        }

        // The knowledge decides the shape and the order: a step's body is rendered one level deeper, and an
        // alternative branch follows the body it belongs to, so the depth is derived from where a step sits
        // rather than spelled into the effect it names.
        if (!GenerationStepProjector.TryReadSteps(model, reasoner, task.Id, "has-generation-step", out var steps) || steps.Length == 0)
        {
            return false;
        }

        var goals = ImmutableArray.CreateBuilder<GenerationGoal>(steps.Length);
        var sources = new List<SemanticWorldModelSource>();
        sources.AddRange(reasoner.GetMembershipEvidence(task.Id, "code-generation-task"));
        sources.AddRange(reasoner.GetMembershipEvidence(application.Id, "software-application"));
        sources.AddRange(reasoner.GetMembershipEvidence(language.Id, "programming-language"));
        sources.Add(languageAssertion!.Source);

        var seenSteps = new HashSet<string>(StringComparer.Ordinal);
        if (!GenerationStepProjector.TryAddSteps(model, reasoner, steps, 0, slotValues, goals, sources, seenSteps))
        {
            return false;
        }

        var loader = new GenerationLanguagePackLoader();
        if (!loader.TryLoadEmbedded(out var packs, out var loadError))
        {
            return false;
        }
        if (!packs.TryGetValue(language.Id, out var pack))
        {
            return false;
        }
        if (!new SequenceGenerationPipeline().TryGenerateProgram(
                pack,
                goals.ToImmutable(),
                out var program,
                out var generationError))
        {
            return false;
        }

        var safetyNotes = reasoner.GetRelations(task.Id, "code-generation-task-has-safety-note")
            .Select(assertion => new
            {
                Assertion = assertion,
                Note = model.FindConcept(assertion.Object, SemanticConceptKind.Individual)
            })
            .Where(item => item.Note is not null)
            .ToArray();
        if (safetyNotes.Any(item => !reasoner.IsInstanceOf(item.Note!.Id, "code-generation-safety-note")))
        {
            return false;
        }

        var fence = new string((char)96, 3);
        var messageLines = new List<string>
        {
            $"## {task.Label}",
            "### Script",
            fence + language.Id,
            program!.Text,
            fence,
            "### Steps"
        };
        // Every realized goal names the step it came from, so the list follows the knowledge's order and depth.
        messageLines.AddRange(goals.Select(goal => $"- {goal.ArgumentValue}"));
        if (safetyNotes.Length > 0)
        {
            messageLines.Add("### Safety");
            messageLines.AddRange(safetyNotes.Select(item => $"- {item.Note!.Label}"));
            sources.AddRange(safetyNotes.Select(item => item.Assertion.Source));
            sources.AddRange(safetyNotes.SelectMany(item =>
                reasoner.GetMembershipEvidence(item.Note!.Id, "code-generation-safety-note")));
        }

        message = string.Join(Environment.NewLine, messageLines);
        generatedArtifact = GeneratedArtifactFactory.TryCreate(
            task.Id,
            pack,
            program!.Text);
        evidence = ImmutableArray.Create(new LatticeEvidence(
            LatticeEvidenceKind.Derived,
            LatticeEvidencePolarity.Positive,
            sources
                .DistinctBy(source => source.SourceId)
                .Select(ToEvidenceSource)
                .ToImmutableArray(),
            ImmutableArray<LatticeEvidence>.Empty));
        return true;
    }

    /// <summary>
    /// Turns what a slot-bearing form captured into the text each slot stands for. A `text` slot keeps the
    /// phrase as written; any other kind must resolve to a declared individual of that kind, so an unknown
    /// light kind is a miss rather than invented data.
    /// </summary>
    private static bool TryResolveSlots(
        SemanticWorldModel model,
        SemanticWorldModelReasoner reasoner,
        SemanticLexeme lexeme,
        ImmutableDictionary<string, string> captures,
        out ImmutableDictionary<string, string> values)
    {
        var builder = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        foreach (var slot in lexeme.Slots)
        {
            if (!captures.TryGetValue(slot.Name, out var text) || string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (slot.Kind == "text")
            {
                builder[slot.Concept] = text;
                continue;
            }

            var concept = model.FindConcept(text, SemanticConceptKind.Individual);
            if (concept is null || !reasoner.IsInstanceOf(concept.Id, slot.Kind))
            {
                values = builder.ToImmutable();
                return false;
            }

            builder[slot.Concept] = concept.Label;
        }

        values = builder.ToImmutable();
        return true;
    }
}
