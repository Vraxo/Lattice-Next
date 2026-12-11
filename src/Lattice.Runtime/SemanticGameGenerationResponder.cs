using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Lattice.Client;
using Lattice.Core.Generation;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;
using Lattice.Core.Verification;

namespace Lattice.Runtime;

/// <summary>
/// Bridges the semantic game profile to the ordinary language-pack planner. The profile supplies game state,
/// relationships, controls, and visuals; the selected Pygame adapter supplies its own contracts and syntax.
/// </summary>
internal static class SemanticGameGenerationResponder
{
    private static readonly Regex GameCreationIntent = new(
        @"\b(?:write|create|make|build|generate)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    internal static bool TryGenerate(
        string input,
        SemanticWorldModel model,
        SemanticWorldModelReasoner reasoner,
        out LatticeUtteranceResult? result,
        out ImmutableArray<AcceptanceCriterionCandidate> criterionCandidates)
    {
        result = null;
        criterionCandidates = ImmutableArray<AcceptanceCriterionCandidate>.Empty;
        if (string.IsNullOrWhiteSpace(input) || !GameCreationIntent.IsMatch(input) ||
            !SemanticGameProfileResolver.TryResolve(model, reasoner, input, out var profile) || profile is null)
        {
            return false;
        }

        if (!SemanticGameControlInputOverrideResolver.TryApply(profile, input,
                out var resolvedProfile, out _) || resolvedProfile is null)
        {
            return false;
        }

        // Pygame is the currently embedded interactive-game API adapter. The game profile remains language
        // neutral; a later adapter can be selected by the same language-pack capability boundary.
        var loader = new GenerationLanguagePackLoader();
        if (!loader.TryLoadEmbedded(out var packs, out _))
        {
            return false;
        }

        var pygamePacks = packs.Values
            .Where(candidate => candidate.ApiExpressionFormats.Any(format => format.Contract == "pygame-key-w"))
            .ToArray();
        var explicitlyRequestedPacks = packs.Values
            .Where(candidate => Regex.IsMatch(input,
                $@"(?<![\p{{L}}\p{{N}}_]){Regex.Escape(candidate.Language)}(?![\p{{L}}\p{{N}}_])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .ToArray();
        var namesGameArtifact = Regex.IsMatch(input,
            @"\b(?:game|program|script)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if ((!namesGameArtifact && explicitlyRequestedPacks.Length == 0) ||
            pygamePacks.Length != 1 || explicitlyRequestedPacks.Length > 1 ||
            (explicitlyRequestedPacks.Length == 1 && explicitlyRequestedPacks[0] != pygamePacks[0]))
        {
            return false;
        }

        var pack = pygamePacks[0];
        criterionCandidates = SemanticGameAcceptanceCriteriaFactory.Create(resolvedProfile);
        if (!PygameControlBindings.TryCreatePygameBindings(resolvedProfile, out var inputBindings, out var apiContracts, out var error) ||
            !SemanticGameProgramComposer.TryCreateFromRequest(resolvedProfile, input,
                inputBindings, new SemanticApiExpression("pygame-keys"), apiContracts,
                out var projected, out error) || projected is null ||
            !GameRuntimeEntryPointBuilder.TryAddRuntimeEntryPoint(resolvedProfile, projected, pack, out var source, out error))
        {
            return false;
        }

        var fence = new string((char)96, 3);
        result = new LatticeUtteranceResult(
            LatticeUtteranceResultKind.TaskCompleted,
            $"## {profile.Game.Label}\n### Script\n{fence}{pack.Language}\n{source}\n{fence}",
            "semantic-game-profile-and-requirements",
            SupportingEvidence: ImmutableArray<LatticeEvidence>.Empty,
            OpposingEvidence: ImmutableArray<LatticeEvidence>.Empty)
        {
            GeneratedArtifact = GeneratedArtifactFactory.TryCreate(
                profile.Game.Id,
                pack,
                source)
        };
        return true;
    }
}
