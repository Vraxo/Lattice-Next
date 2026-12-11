using System.Collections.Immutable;
using Lattice.Core.Generation;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>
/// Extends the projected game program with the runtime entry point: the import and initialisation, the
/// frame-paced and closable event loop, the window and clock setup, and the final planned source.
/// </summary>
internal static class GameRuntimeEntryPointBuilder
{
    internal static bool TryAddRuntimeEntryPoint(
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

    internal static bool TryGetNumericConfiguration(
        SemanticGameProfile profile,
        string subject,
        string property,
        out string variable)
    {
        var assertions = profile.Configuration
            .Where(assertion => assertion.Subject == subject && assertion.Property == property)
            .ToArray();
        variable = assertions.Length == 1
            ? RuntimeIdentifier.CreateIdentifier(subject + "_" + property)
            : string.Empty;
        return assertions.Length == 1;
    }

    private static CallRequirement ApiCall(string contract, params SemanticExpression[] arguments) =>
        new("invoke", arguments.ToImmutableArray()) { ApiContract = contract };
}
