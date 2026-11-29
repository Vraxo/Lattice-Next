using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class SemanticRepetitionPolicyProjector
{
    /// <summary>
    /// Places a declared resource factory before the sole top-level repetition and its consumer at
    /// the end of each iteration. Only ordinary assignment/call/loop requirements leave this boundary.
    /// </summary>
    internal static bool TryApplyRepetitionHook(
        ImmutableArray<SequenceSemanticFact> facts,
        SemanticProgram input,
        out SemanticProgram output,
        out string? error)
    {
        output = input;
        error = null;
        var hook = facts.FirstOrDefault(fact => fact.Id == "program.requirement.repetition-hook");
        if (hook is null)
        {
            return true;
        }

        if (!TryGetCollection(hook, "factory", out var factories) || factories.Length != 1 ||
            !TryGetCollection(hook, "contract", out var contracts) || contracts.Length != 1 ||
            !TryGetCollection(hook, "resource", out var resources) || resources.Length != 1 ||
            !TryGetExpressions(hook, "value", out var values) || values.Length != 1)
        {
            error = "A repetition hook requires one factory, consumer, resource name and typed value.";
            return false;
        }

        var candidates = input.Requirements.Select((requirement, index) => (requirement, index))
            .Where(item => item.requirement is WhileRequirement or IterationRequirement or DictionaryIterationRequirement)
            .ToArray();
        if (candidates.Length != 1)
        {
            error = "A repetition hook requires exactly one unambiguous top-level repetition.";
            return false;
        }

        var resource = resources[0];
        // A knowledge-supplied resource name must never silently shadow requested state or references.
        if (facts.Where(fact => fact.Id != hook.Id).Any(fact =>
                fact.Values.Values.Contains(resource, StringComparer.Ordinal) ||
                fact.Collections.Values.Any(items => items.Contains(resource, StringComparer.Ordinal)) ||
                fact.Expressions.Values.Concat(fact.ExpressionCollections.Values.SelectMany(items => items))
                    .Any(expression => SemanticExpressionAnalysis.GetReferencedNames(expression).Contains(resource, StringComparer.Ordinal))))
        {
            error = "The repetition hook resource name conflicts with a requested binding or reference.";
            return false;
        }

        var consumer = new CallRequirement("invoke", [new SemanticNameExpression(resource), values[0]])
        {
            ApiContract = contracts[0]
        };
        var (repetition, position) = candidates[0];
        ProgramRequirement repeated = repetition switch
        {
            WhileRequirement loop => loop with { Body = loop.Body.Add(consumer) },
            IterationRequirement loop => loop with { Body = loop.Body.Add(consumer) },
            DictionaryIterationRequirement loop => loop with { Body = loop.Body.Add(consumer) },
            _ => throw new InvalidOperationException("A repetition hook target must be a repetition.")
        };
        var requirements = input.Requirements.ToBuilder();
        requirements[position] = repeated;
        requirements.Insert(position, new AssignmentRequirement(resource, new SemanticApiExpression(factories[0])));
        output = input with { Requirements = requirements.ToImmutable() };
        return true;
    }

    /// <summary>Composes notification-driven cancellation and cleanup from declared API contracts.</summary>
    internal static bool TryApplyRepetitionCancellation(
        ImmutableArray<SequenceSemanticFact> facts,
        SemanticProgram input,
        out SemanticProgram output,
        out string? error)
    {
        output = input;
        error = null;
        var policy = facts.FirstOrDefault(fact => fact.Id == "program.requirement.repetition-cancellation");
        if (policy is null)
        {
            return true;
        }

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in new[] { "source", "member", "signal", "cleanup", "item", "flag" })
        {
            if (!TryGetCollection(policy, field, out var values) || values.Length != 1)
            {
                error = "A cancellation policy requires one source, member, signal, cleanup, item and flag.";
                return false;
            }
            fields.Add(field, values[0]);
        }

        var candidates = input.Requirements.Select((requirement, index) => (requirement, index))
            .Where(item => item.requirement is WhileRequirement or IterationRequirement or DictionaryIterationRequirement)
            .ToArray();
        if (candidates.Length != 1)
        {
            error = "Cancellation requires exactly one unambiguous top-level repetition.";
            return false;
        }

        var flag = fields["flag"];
        var itemName = fields["item"];
        if (flag == itemName || new[] { flag, itemName }.Any(name =>
                facts.Where(fact => fact.Id != policy.Id).Any(fact =>
                    fact.Values.Values.Contains(name, StringComparer.Ordinal) ||
                    fact.Collections.Values.Any(items => items.Contains(name, StringComparer.Ordinal)) ||
                    fact.Expressions.Values.Concat(fact.ExpressionCollections.Values.SelectMany(items => items))
                        .Any(expression => SemanticExpressionAnalysis.GetReferencedNames(expression).Contains(name, StringComparer.Ordinal)))))
        {
            error = "Cancellation names must not conflict with requested bindings or references.";
            return false;
        }

        var match = new SemanticBinaryExpression(SemanticExpressionOperator.Equal,
            new SemanticMemberAccessExpression(new SemanticNameExpression(itemName), fields["member"]),
            new SemanticApiExpression(fields["signal"]));
        var notifications = new IterationRequirement(itemName, new SemanticApiExpression(fields["source"]),
            [new ConditionalRequirement(match,
                [new AssignmentRequirement(flag, new SemanticBooleanExpression(true)), new BreakRequirement()], [])]);
        var stop = new ConditionalRequirement(new SemanticBinaryExpression(SemanticExpressionOperator.Equal,
            new SemanticNameExpression(flag), new SemanticBooleanExpression(true)), [new BreakRequirement()], []);
        ImmutableArray<ProgramRequirement> Prefix(ImmutableArray<ProgramRequirement> body) =>
            [notifications, stop, .. body];
        var (repetition, position) = candidates[0];
        ProgramRequirement repeated = repetition switch
        {
            WhileRequirement loop => loop with { Body = Prefix(loop.Body) },
            IterationRequirement loop => loop with { Body = Prefix(loop.Body) },
            DictionaryIterationRequirement loop => loop with { Body = Prefix(loop.Body) },
            _ => throw new InvalidOperationException("Cancellation target must be a repetition.")
        };
        var requirements = input.Requirements.ToBuilder();
        requirements[position] = repeated;
        requirements.Insert(position, new AssignmentRequirement(flag, new SemanticBooleanExpression(false)));
        requirements.Insert(position + 2, new CallRequirement("invoke", []) { ApiContract = fields["cleanup"] });
        output = input with { Requirements = requirements.ToImmutable() };
        return true;
    }
}
