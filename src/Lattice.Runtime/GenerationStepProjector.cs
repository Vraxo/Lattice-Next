using System.Collections.Immutable;
using Lattice.Core.Generation;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>
/// Projects the ordered generation steps the knowledge declares into generation goals: depth from
/// nesting, bindings from slot values, capabilities from referenced APIs, and evidence for every
/// assertion the projection consumes.
/// </summary>
internal static class GenerationStepProjector
{
    /// <summary>The deepest block the language packs spell is the fourth level, so the root may nest four deep.</summary>
    private const int MaximumStepDepth = 4;

    /// <summary>
    /// Reads one ordered list of steps from a relation. The order is the order the assertions declare them in,
    /// so no stored sequence number has to agree with the declarations.
    /// </summary>
    internal static bool TryReadSteps(
        SemanticWorldModel model,
        SemanticWorldModelReasoner reasoner,
        string subject,
        string relation,
        out ImmutableArray<(SemanticRelationAssertion Assertion, SemanticConcept Step)> steps)
    {
        var assertions = reasoner.GetRelations(subject, relation);
        var builder = ImmutableArray.CreateBuilder<(SemanticRelationAssertion Assertion, SemanticConcept Step)>(
            assertions.Length);
        foreach (var assertion in assertions)
        {
            var step = model.FindConcept(assertion.Object, SemanticConceptKind.Individual);
            if (step is null)
            {
                steps = ImmutableArray<(SemanticRelationAssertion Assertion, SemanticConcept Step)>.Empty;
                return false;
            }

            builder.Add((assertion, step));
        }

        steps = builder.ToImmutable();
        return true;
    }

    /// <summary>
    /// Adds one listed level of steps, then each step's body and its alternative branch one level deeper. A step
    /// names the family of the effect it wants; the block it sits in is what makes that effect indented, so the
    /// knowledge never spells a depth and the same family serves every depth that has one.
    /// </summary>
    internal static bool TryAddSteps(
        SemanticWorldModel model,
        SemanticWorldModelReasoner reasoner,
        ImmutableArray<(SemanticRelationAssertion Assertion, SemanticConcept Step)> steps,
        int depth,
        ImmutableDictionary<string, string> slotValues,
        ImmutableArray<GenerationGoal>.Builder goals,
        List<SemanticWorldModelSource> sources,
        HashSet<string> seen)
    {
        // A body that renders nothing cannot run out of depth: only a step that is actually emitted needs one.
        if (steps.IsDefaultOrEmpty)
        {
            return true;
        }

        const string familyPrefix = "emit-";
        var depthWord = depth switch
        {
            0 => string.Empty,
            1 => "indented-",
            2 => "double-indented-",
            3 => "triple-indented-",
            _ => null
        };

        if (depthWord is null || depth >= MaximumStepDepth)
        {
            return false;
        }

        foreach (var (assertion, step) in steps)
        {
            if (!seen.Add(step.Id))
            {
                return false;
            }

            var effectAssertions = reasoner.GetRelations(step.Id, "step-has-generation-effect");
            var argumentKindAssertions = reasoner.GetRelations(step.Id, "step-has-argument-kind");
            var effectAssertion = effectAssertions.Length == 1 ? effectAssertions[0] : null;
            var argumentKindAssertion = argumentKindAssertions.Length == 1 ? argumentKindAssertions[0] : null;
            var effect = effectAssertion is null
                ? null
                : model.FindConcept(effectAssertion.Object, SemanticConceptKind.Individual);
            var argumentKind = argumentKindAssertion is null
                ? null
                : model.FindConcept(argumentKindAssertion.Object, SemanticConceptKind.Individual);
            if (effect is null || argumentKind is null ||
                !reasoner.IsInstanceOf(effect.Id, "code-generation-effect") ||
                !reasoner.IsInstanceOf(argumentKind.Id, "code-generation-argument-kind"))
            {
                return false;
            }

            var family = SemanticWorldModel.Normalize(effect.Label);
            if (!family.StartsWith(familyPrefix, StringComparison.Ordinal) || family.Length == familyPrefix.Length)
            {
                return false;
            }

            var bindings = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
            foreach (var bindingAssertion in reasoner.GetRelations(step.Id, "step-has-binding"))
            {
                var binding = model.FindConcept(bindingAssertion.Object, SemanticConceptKind.Individual);
                var valueAssertions = binding is null
                    ? ImmutableArray<SemanticRelationAssertion>.Empty
                    : reasoner.GetRelations(binding.Id, "binding-has-value");
                var valueAssertion = valueAssertions.Length == 1 ? valueAssertions[0] : null;
                var value = valueAssertion is null
                    ? null
                    : model.FindConcept(valueAssertion.Object, SemanticConceptKind.Individual);
                if (binding is null || value is null ||
                    !reasoner.IsInstanceOf(binding.Id, "code-generation-binding") ||
                    !reasoner.IsInstanceOf(value.Id, "code-generation-binding-value") ||
                    bindings.ContainsKey(binding.Label))
                {
                    return false;
                }

                // A binding value the knowledge declares as carrying a slot takes the text the request phrase
                // captured for it, and the declared placeholder stands in when the request fills nothing.
                var label = value.Label;
                foreach (var slotAssertion in reasoner.GetRelations(value.Id, "binding-value-has-slot"))
                {
                    var slot = model.FindConcept(slotAssertion.Object, SemanticConceptKind.Individual);
                    if (slot is null)
                    {
                        return false;
                    }

                    if (slotValues.TryGetValue(slot.Id, out var filled))
                    {
                        label = label.Replace(slot.Label, filled, StringComparison.Ordinal);
                    }
                }

                bindings.Add(binding.Label, label);
                sources.Add(bindingAssertion.Source);
                sources.Add(valueAssertion!.Source);
                sources.AddRange(reasoner.GetMembershipEvidence(binding.Id, "code-generation-binding"));
                sources.AddRange(reasoner.GetMembershipEvidence(value.Id, "code-generation-binding-value"));
            }

            // The API contracts this step reaches become the goal's capabilities, so only a pack operation
            // that declares the same contract can realize the step.
            var capabilities = ImmutableArray.CreateBuilder<string>();
            foreach (var apiAssertion in reasoner.GetRelations(step.Id, "step-references-api"))
            {
                var api = model.FindConcept(apiAssertion.Object, SemanticConceptKind.Individual);
                if (api is null || !reasoner.IsInstanceOf(api.Id, "application-programming-interface"))
                {
                    return false;
                }

                capabilities.Add($"api:{api.Id}");
                sources.Add(apiAssertion.Source);
                sources.AddRange(reasoner.GetMembershipEvidence(api.Id, "application-programming-interface"));
            }

            goals.Add(new GenerationGoal(
                familyPrefix + depthWord + family[familyPrefix.Length..],
                SemanticWorldModel.Normalize(argumentKind.Label),
                step.Label,
                capabilities.ToImmutable())
            {
                Bindings = bindings.ToImmutable()
            });

            sources.Add(assertion.Source);
            sources.Add(effectAssertion!.Source);
            sources.Add(argumentKindAssertion!.Source);
            sources.AddRange(reasoner.GetMembershipEvidence(step.Id, "code-generation-step"));
            sources.AddRange(reasoner.GetMembershipEvidence(effect.Id, "code-generation-effect"));
            sources.AddRange(reasoner.GetMembershipEvidence(argumentKind.Id, "code-generation-argument-kind"));

            if (!TryReadSteps(model, reasoner, step.Id, "step-has-body", out var body) ||
                !TryAddSteps(model, reasoner, body, depth + 1, slotValues, goals, sources, seen))
            {
                return false;
            }

            // An alternative branch aligns with the step that owns it, the way an else keyword aligns with its
            // if, and the branch's own body is one level deeper than the branch keyword.
            if (!TryReadSteps(model, reasoner, step.Id, "step-has-alternative-branch", out var alternative) ||
                !TryAddSteps(model, reasoner, alternative, depth, slotValues, goals, sources, seen))
            {
                return false;
            }
        }

        return true;
    }
}
