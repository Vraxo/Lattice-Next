using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticPlanningValidation;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans conditional branches, multi-way branch chains with fall-through tracking, and sign
/// classifications onto language-pack operations.
/// </summary>
internal static class SemanticBranchPlanner
{
    internal static bool TryPlanSignClassification(
        SignClassificationRequirement classification,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error) =>
        SemanticRequirementPlanner.TryPlanRequirements(
            ExpandSignClassification(classification),
            depth,
            defined,
            context,
            out error);

    /// <summary>
    /// Plans a multi-way branch: the first condition becomes the opening block header and every later
    /// one continues the same block as an alternative. When every branch leaves the enclosing body the
    /// otherwise statements follow the block at the same level; otherwise they form the final block so
    /// they run only when no condition matched.
    /// </summary>
    internal static bool TryPlanChain(
        ConditionalChainRequirement chain,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (depth >= SemanticPlanningContext.MaximumDepth)
        {
            error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
            return false;
        }

        if (chain.Branches.IsDefaultOrEmpty)
        {
            error = "A branch chain needs at least one condition.";
            return false;
        }

        for (var index = 0; index < chain.Branches.Length; index++)
        {
            var branch = chain.Branches[index];
            if (branch is null || branch.Body.IsDefaultOrEmpty)
            {
                error = "A branch chain needs a statement under every condition.";
                return false;
            }

            if (!TryRequireAvailable(branch.Condition, defined, out error))
            {
                return false;
            }

            if (!SemanticExpressionRenderer.TryRender(branch.Condition, context.Pack, out var renderedCondition))
            {
                error = $"The '{context.Pack.Language}' language pack cannot render a requested condition.";
                return false;
            }

            var effect = index == 0
                ? (depth switch
                {
                    0 => "emit-conditional-header",
                    1 => "emit-indented-conditional-header",
                    _ => "emit-double-indented-conditional-header"
                })
                : (depth switch
                {
                    0 => "begin-alternative-branch",
                    1 => "begin-alternative-branch-indented",
                    _ => "begin-alternative-branch-double-indented"
                });

            var conditionBindings = ImmutableDictionary<string, string>.Empty
                .WithComparers(StringComparer.Ordinal)
                .Add("condition", renderedCondition);
            if (!context.TryEmit(
                    effect,
                    argumentKind: "condition",
                    argumentValue: renderedCondition,
                    conditionBindings,
                    depth,
                    defined,
                    out error))
            {
                return false;
            }

            var branchDefined = new HashSet<string>(defined, StringComparer.Ordinal);
            if (!SemanticRequirementPlanner.TryPlanRequirements(
                    branch.Body,
                    depth + 1,
                    branchDefined,
                    context,
                    out error))
            {
                return false;
            }
        }

        var otherwise = chain.Otherwise.IsDefault
            ? ImmutableArray<ProgramRequirement>.Empty
            : chain.Otherwise;
        if (otherwise.IsEmpty)
        {
            return true;
        }

        if (BranchesLeaveBody(chain.Branches))
        {
            return SemanticRequirementPlanner.TryPlanRequirements(otherwise, depth, defined, context, out error);
        }

        var elseEffect = depth switch
        {
            0 => "emit-else",
            1 => "emit-indented-else",
            _ => "emit-double-indented-else"
        };
        if (!context.TryEmit(
                elseEffect,
                argumentKind: "none",
                argumentValue: "else",
                ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
                depth,
                defined,
                out error))
        {
            return false;
        }

        return SemanticRequirementPlanner.TryPlanRequirements(
            otherwise,
            depth + 1,
            new HashSet<string>(defined, StringComparer.Ordinal),
            context,
            out error);
    }

    internal static bool TryPlanConditional(
        ConditionalRequirement conditional,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (depth >= SemanticPlanningContext.MaximumDepth)
        {
            error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
            return false;
        }

        var thenRequirements = conditional.ThenRequirements.IsDefault
            ? ImmutableArray<ProgramRequirement>.Empty
            : conditional.ThenRequirements;
        var elseRequirements = conditional.ElseRequirements.IsDefault
            ? ImmutableArray<ProgramRequirement>.Empty
            : conditional.ElseRequirements;
        if (thenRequirements.IsEmpty && elseRequirements.IsEmpty)
        {
            error = "A conditional requirement needs at least one statement in a branch.";
            return false;
        }

        if (thenRequirements.IsEmpty)
        {
            error = "A conditional requirement with an else branch needs a true-branch statement.";
            return false;
        }

        if (!TryRequireAvailable(conditional.Condition, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(conditional.Condition, context.Pack, out var renderedCondition))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render a requested condition.";
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-conditional-header";
                break;
            case 1:
                effect = "emit-indented-conditional-header";
                break;
            default:
                effect = "emit-double-indented-conditional-header";
                break;
        }

        var conditionBindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("condition", renderedCondition);
        if (!context.TryEmit(
                effect,
                argumentKind: "condition",
                argumentValue: renderedCondition,
                conditionBindings,
                depth,
                defined,
                out error))
        {
            return false;
        }

        var thenDefined = new HashSet<string>(defined, StringComparer.Ordinal);
        if (!SemanticRequirementPlanner.TryPlanRequirements(
                thenRequirements,
                depth + 1,
                thenDefined,
                context,
                out error))
        {
            return false;
        }

        if (elseRequirements.IsEmpty)
        {
            // The branch may not execute. Only names bound before the conditional remain definite.
            return true;
        }

        var elseEffect = depth switch
        {
            0 => "emit-else",
            1 => "emit-indented-else",
            _ => "emit-double-indented-else"
        };
        if (!context.TryEmit(
                elseEffect,
                argumentKind: "none",
                argumentValue: "else",
                ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
                depth,
                defined,
                out error))
        {
            return false;
        }

        var elseDefined = new HashSet<string>(defined, StringComparer.Ordinal);
        if (!SemanticRequirementPlanner.TryPlanRequirements(
                elseRequirements,
                depth + 1,
                elseDefined,
                context,
                out error))
        {
            return false;
        }

        defined.UnionWith(thenDefined.Intersect(elseDefined, StringComparer.Ordinal));
        return true;
    }

    /// <summary>Returns true when every branch ends by leaving the enclosing body instead of falling through.</summary>
    private static bool BranchesLeaveBody(ImmutableArray<ConditionalBranch> branches) =>
        !branches.IsDefaultOrEmpty && branches.All(branch => LeavesBody(branch.Body));

    /// <summary>
    /// Returns true when a requirement sequence cannot fall through to the requirement after it: it ends
    /// with a return or a raise, or with a branch whose every path does.
    /// </summary>
    private static bool LeavesBody(ImmutableArray<ProgramRequirement> requirements) =>
        !requirements.IsDefaultOrEmpty &&
        requirements[^1] switch
        {
            ReturnRequirement => true,
            RaiseRequirement => true,
            ConditionalChainRequirement chain =>
                !chain.Otherwise.IsDefaultOrEmpty &&
                BranchesLeaveBody(chain.Branches) &&
                LeavesBody(chain.Otherwise),
            ConditionalRequirement conditional =>
                !conditional.ThenRequirements.IsDefaultOrEmpty &&
                !conditional.ElseRequirements.IsDefaultOrEmpty &&
                LeavesBody(conditional.ThenRequirements) &&
                LeavesBody(conditional.ElseRequirements),
            _ => false
        };

    /// <summary>
    /// Expands a sign classification into the statements that carry it: one assignment of the value, then one
    /// independent branch per label, comparing the value against the definitional boundary of zero. A label is
    /// reported as a capitalised word, which is how these single-word labels read as output.
    /// </summary>
    private static ImmutableArray<ProgramRequirement> ExpandSignClassification(
        SignClassificationRequirement classification)
    {
        var value = new SemanticNameExpression(classification.VariableName);
        var zero = new SemanticNumberExpression("0");

        return ImmutableArray.Create<ProgramRequirement>(
            new AssignmentRequirement(classification.VariableName, classification.Value),
            Branch(SemanticExpressionOperator.GreaterThan, classification.PositiveLabel),
            Branch(SemanticExpressionOperator.LessThan, classification.NegativeLabel),
            Branch(SemanticExpressionOperator.Equal, classification.ZeroLabel));

        ConditionalRequirement Branch(SemanticExpressionOperator comparison, string label) =>
            new(
                new SemanticBinaryExpression(comparison, value, zero),
                ImmutableArray.Create<ProgramRequirement>(
                    new OutputRequirement(new SemanticTextExpression(AsReportedLabel(label)))),
                ImmutableArray<ProgramRequirement>.Empty);
    }

    private static string AsReportedLabel(string label)
    {
        var trimmed = label.Trim();
        return trimmed.Length == 0
            ? trimmed
            : char.ToUpperInvariant(trimmed[0]) + trimmed[1..];
    }
}
