using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans conditional requirements and conditional chains, and decides when a branch cannot fall through.
/// </summary>
internal static class ConditionalPlanner
{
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
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (depth >= PlanLimits.MaximumDepth)
        {
            error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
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

            if (!ExpressionAvailabilityValidator.TryRequireAvailable(branch.Condition, defined, out error))
            {
                return false;
            }

            if (!SemanticExpressionRenderer.TryRender(branch.Condition, pack, out var renderedCondition))
            {
                error = $"The '{pack.Language}' language pack cannot render a requested condition.";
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
            if (!StatementEmitter.TryEmit(
                    pack,
                    pipeline,
                    effect,
                    argumentKind: "condition",
                    argumentValue: renderedCondition,
                    conditionBindings,
                    depth,
                    defined,
                    planned,
                    out error))
            {
                return false;
            }

            var branchDefined = new HashSet<string>(defined, StringComparer.Ordinal);
            if (!RequirementPlanner.TryPlanRequirements(
                    branch.Body,
                    depth + 1,
                    branchDefined,
                    pack,
                    pipeline,
                    planned,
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

        if (ConditionalPlanner.BranchesLeaveBody(chain.Branches))
        {
            return RequirementPlanner.TryPlanRequirements(otherwise, depth, defined, pack, pipeline, planned, out error);
        }

        var elseEffect = depth switch
        {
            0 => "emit-else",
            1 => "emit-indented-else",
            _ => "emit-double-indented-else"
        };
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                elseEffect,
                argumentKind: "none",
                argumentValue: "else",
                ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        return RequirementPlanner.TryPlanRequirements(
            otherwise,
            depth + 1,
            new HashSet<string>(defined, StringComparer.Ordinal),
            pack,
            pipeline,
            planned,
            out error);
    }

    /// <summary>Returns true when every branch ends by leaving the enclosing body instead of falling through.</summary>
    internal static bool BranchesLeaveBody(ImmutableArray<ConditionalBranch> branches) =>
        !branches.IsDefaultOrEmpty && branches.All(branch => ConditionalPlanner.LeavesBody(branch.Body));

    /// <summary>
    /// Returns true when a requirement sequence cannot fall through to the requirement after it: it ends
    /// with a return or a raise, or with a branch whose every path does.
    /// </summary>
    internal static bool LeavesBody(ImmutableArray<ProgramRequirement> requirements) =>
        !requirements.IsDefaultOrEmpty &&
        requirements[^1] switch
        {
            ReturnRequirement => true,
            RaiseRequirement => true,
            ConditionalChainRequirement chain =>
                !chain.Otherwise.IsDefaultOrEmpty &&
                ConditionalPlanner.BranchesLeaveBody(chain.Branches) &&
                ConditionalPlanner.LeavesBody(chain.Otherwise),
            ConditionalRequirement conditional =>
                !conditional.ThenRequirements.IsDefaultOrEmpty &&
                !conditional.ElseRequirements.IsDefaultOrEmpty &&
                ConditionalPlanner.LeavesBody(conditional.ThenRequirements) &&
                ConditionalPlanner.LeavesBody(conditional.ElseRequirements),
            _ => false
        };

    internal static bool TryPlanConditional(
        ConditionalRequirement conditional,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (depth >= PlanLimits.MaximumDepth)
        {
            error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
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

        if (!ExpressionAvailabilityValidator.TryRequireAvailable(conditional.Condition, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(conditional.Condition, pack, out var renderedCondition))
        {
            error = $"The '{pack.Language}' language pack cannot render a requested condition.";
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
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect,
                argumentKind: "condition",
                argumentValue: renderedCondition,
                conditionBindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        var thenDefined = new HashSet<string>(defined, StringComparer.Ordinal);
        if (!RequirementPlanner.TryPlanRequirements(
                thenRequirements,
                depth + 1,
                thenDefined,
                pack,
                pipeline,
                planned,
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
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                elseEffect,
                argumentKind: "none",
                argumentValue: "else",
                ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        var elseDefined = new HashSet<string>(defined, StringComparer.Ordinal);
        if (!RequirementPlanner.TryPlanRequirements(
                elseRequirements,
                depth + 1,
                elseDefined,
                pack,
                pipeline,
                planned,
                out error))
        {
            return false;
        }

        defined.UnionWith(thenDefined.Intersect(elseDefined, StringComparer.Ordinal));
        return true;
    }
}
