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
        if (!TryCreatePygameBindings(resolvedProfile, out var inputBindings, out var apiContracts, out var error) ||
            !SemanticGameProgramComposer.TryCreateFromRequest(resolvedProfile, input,
                inputBindings, new SemanticApiExpression("pygame-keys"), apiContracts,
                out var projected, out error) || projected is null ||
            !TryAddRuntimeEntryPoint(resolvedProfile, projected, pack, out var source, out error))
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

    private static bool TryCreatePygameBindings(
        SemanticGameProfile profile,
        out IReadOnlyDictionary<string, SemanticExpression> inputBindings,
        out SemanticGameGraphicsApiContracts graphics,
        out string? error)
    {
        var resolvedBindings = new Dictionary<string, SemanticExpression>(StringComparer.Ordinal);
        inputBindings = resolvedBindings;
        graphics = new SemanticGameGraphicsApiContracts(
            "pygame-draw-rectangle", "pygame-draw-circle", "pygame-surface-fill", "pygame-present");
        error = null;

        foreach (var input in profile.Relations
                     .Where(assertion => assertion.Relation == "control-activated-by")
                     .Select(assertion => assertion.Object)
                     .Distinct(StringComparer.Ordinal))
        {
            var keyToken = input.EndsWith("-key", StringComparison.Ordinal)
                ? input[..^"-key".Length]
                : string.Empty;
            keyToken = keyToken switch
            {
                "up-arrow" => "up",
                "down-arrow" => "down",
                "left-arrow" => "left",
                "right-arrow" => "right",
                _ => keyToken
            };
            var keyContract = "pygame-key-" + keyToken;
            if (keyToken.Length == 0)
            {
                error = $"The Pygame adapter cannot bind the declared control input '{input}'.";
                return false;
            }

            resolvedBindings[input] = new SemanticApiExpression(keyContract);
        }

        if (resolvedBindings.Count == 0)
        {
            error = "The game profile does not declare any input controls.";
            return false;
        }

        return true;
    }

    private static bool TryAddRuntimeEntryPoint(
        SemanticGameProfile profile,
        SemanticProgram projected,
        GenerationLanguagePack pack,
        out string source,
        out string? error)
    {
        source = string.Empty;
        error = null;
        var fieldIds = profile.Relations
            .Where(assertion => assertion.Subject == profile.Game.Id && assertion.Relation == "game-has-field")
            .Select(assertion => assertion.Object)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (fieldIds.Length != 1 ||
            !TryGetNumericConfiguration(profile, fieldIds[0], "field-width-pixels", out var widthName) ||
            !TryGetNumericConfiguration(profile, fieldIds[0], "field-height-pixels", out var heightName))
        {
            error = "A generated game requires exactly one field with numeric width and height.";
            return false;
        }

        if (!TryGetNumericConfiguration(profile, profile.Game.Id, "game-frame-rate-per-second", out var frameRateName))
        {
            error = "A generated game requires a declared frame rate.";
            return false;
        }

        var gameWindowClosed = new FunctionRequirement(
            "game_window_closed",
            ImmutableArray<FunctionParameter>.Empty,
            SemanticValueKind.Boolean,
            [
                new IterationRequirement("game_event", new SemanticApiExpression("pygame-events"),
                [
                    new ConditionalRequirement(
                        new SemanticBinaryExpression(SemanticExpressionOperator.Equal,
                            new SemanticApiExpression("pygame-event-type")
                            {
                                Arguments = [new SemanticNameExpression("game_event")]
                            },
                            new SemanticApiExpression("pygame-quit-event")),
                        [new ReturnRequirement(new SemanticBooleanExpression(true))],
                        ImmutableArray<ProgramRequirement>.Empty)
                ]),
                new ReturnRequirement(new SemanticBooleanExpression(false))
            ]);
        var requirements = ImmutableArray.CreateBuilder<ProgramRequirement>();
        requirements.Add(new ImportRequirement("pygame"));
        requirements.Add(ApiCall("pygame-init"));
        foreach (var requirement in projected.Requirements)
        {
            if (requirement is FunctionRequirement function && function.Name == "run_game_frames")
            {
                if (function.Body.Length != 2 || function.Body[0] is not WhileRequirement gameLoop)
                {
                    error = "The projected game loop has an unsupported structure.";
                    return false;
                }

                var pacedAndClosableLoop = gameLoop with
                {
                    Condition = new SemanticBinaryExpression(SemanticExpressionOperator.And,
                        gameLoop.Condition,
                        new SemanticUnaryExpression(SemanticExpressionOperator.Not,
                            new SemanticFunctionCallExpression(gameWindowClosed.Name, ImmutableArray<SemanticExpression>.Empty))),
                    Body = gameLoop.Body.Add(ApiCall("pygame-tick", new SemanticNameExpression("game_clock"),
                        new SemanticNameExpression(frameRateName)))
                };
                var extendedLoop = function with
                {
                    Parameters = function.Parameters
                        .Add(new FunctionParameter("game_clock", null))
                        .Add(new FunctionParameter(frameRateName, SemanticValueKind.Number)),
                    Body = function.Body.SetItem(0, pacedAndClosableLoop)
                };
                requirements.Add(gameWindowClosed);
                requirements.Add(extendedLoop);
            }
            else
            {
                requirements.Add(requirement);
            }
        }
        requirements.Add(new AssignmentRequirement("screen", new SemanticApiExpression("pygame-window-dimensions")
        {
            Arguments = [new SemanticNameExpression(widthName), new SemanticNameExpression(heightName)]
        }));
        requirements.Add(new AssignmentRequirement("game_clock", new SemanticApiExpression("pygame-clock")));

        var loop = requirements.OfType<FunctionRequirement>()
            .SingleOrDefault(function => function.Name == "run_game_frames");
        if (loop is null)
        {
            error = "The projected game program has no reusable frame loop.";
            return false;
        }

        var initializedNames = requirements.OfType<AssignmentRequirement>()
            .Select(assignment => assignment.VariableName)
            .Append("screen")
            .ToHashSet(StringComparer.Ordinal);
        if (loop.Parameters.Any(parameter => !initializedNames.Contains(parameter.Name)))
        {
            error = "The generated game loop requires state that has no declared initial value.";
            return false;
        }

        requirements.Add(new AssignmentRequirement("final_game_state",
            new SemanticFunctionCallExpression(loop.Name, loop.Parameters
                .Select(parameter => (SemanticExpression)new SemanticNameExpression(parameter.Name))
                .ToImmutableArray())));
        requirements.Add(ApiCall("pygame-quit"));
        if (!SemanticProgramPlanner.TryPlan(new SemanticProgram(requirements.ToImmutable()), pack,
                out var statements, out error))
        {
            return false;
        }

        source = SemanticProgramPlanner.Render(statements);
        return !string.IsNullOrWhiteSpace(source);
    }

    private static bool TryGetNumericConfiguration(
        SemanticGameProfile profile,
        string subject,
        string property,
        out string variable)
    {
        var assertions = profile.Configuration
            .Where(assertion => assertion.Subject == subject && assertion.Property == property)
            .ToArray();
        variable = assertions.Length == 1
            ? CreateIdentifier(subject + "_" + property)
            : string.Empty;
        return assertions.Length == 1;
    }

    private static string CreateIdentifier(string value)
    {
        var characters = value.Select(character => char.IsAsciiLetterOrDigit(character)
            ? char.ToLowerInvariant(character)
            : '_').ToArray();
        var builder = new System.Text.StringBuilder(characters.Length);
        var previousUnderscore = false;
        foreach (var character in characters)
        {
            if (character == '_')
            {
                if (!previousUnderscore && builder.Length > 0)
                {
                    builder.Append('_');
                }

                previousUnderscore = true;
                continue;
            }

            builder.Append(character);
            previousUnderscore = false;
        }

        if (builder.Length == 0 || char.IsAsciiDigit(builder[0]))
        {
            builder.Insert(0, "value_");
        }

        return builder.ToString();
    }

    private static CallRequirement ApiCall(string contract, params SemanticExpression[] arguments) =>
        new("invoke", arguments.ToImmutableArray()) { ApiContract = contract };
}
