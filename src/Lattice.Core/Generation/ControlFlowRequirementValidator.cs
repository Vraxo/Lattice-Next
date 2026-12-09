using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Validates conditional chains and the iteration placement of break and continue.</summary>
internal static class ControlFlowRequirementValidator
{
    internal static bool HasValidBreakContext(
        ImmutableArray<ProgramRequirement> requirements, bool insideIteration = false, int depth = 0)
    {
        if (requirements.IsDefault)
        {
            return true; // Structural validation/planning reports missing bodies separately.
        }

        if (depth > SemanticProgramValidator.MaximumRequirements)
        {
            return false;
        }

        bool Check(ImmutableArray<ProgramRequirement> body, bool loop) =>
            HasValidBreakContext(body, loop, depth + 1);

        return requirements.All(requirement => requirement switch
        {
            BreakRequirement => insideIteration,
            WhileRequirement loop => Check(loop.Body, true),
            IterationRequirement loop => Check(loop.Body, true),
            DictionaryIterationRequirement loop => Check(loop.Body, true),
            ConditionalRequirement branch => Check(branch.ThenRequirements, insideIteration) &&
                Check(branch.ElseRequirements, insideIteration),
            ConditionalChainRequirement chain => chain.Branches.All(branch => Check(branch.Body, insideIteration)) &&
                Check(chain.Otherwise, insideIteration),
            FunctionRequirement function => Check(function.Body, false),
            ClassRequirement declaration => declaration.Methods.All(method => Check(method.Body, false)),
            FileReadRequirement file => Check(file.Body, insideIteration),
            FileWriteRequirement file => Check(file.Body, insideIteration),
            DirectoryListingRequirement listing => Check(listing.Body, insideIteration),
            TryRequirement attempt => Check(attempt.Body, insideIteration) &&
                attempt.Handlers.All(handler => Check(handler.Body, insideIteration)),
            _ => true
        });
    }

    internal static bool IsValidChain(
        ConditionalChainRequirement chain,
        int depth,
        RequirementContext context)
    {
        if (chain.Branches.IsDefaultOrEmpty || chain.Branches.Length > SemanticProgramValidator.MaximumRequirements)
        {
            return false;
        }

        return chain.Branches.All(branch =>
                branch is not null &&
                SemanticExpressionAnalysis.IsValid(branch.Condition) &&
                !branch.Body.IsDefaultOrEmpty &&
                SemanticProgramValidator.AreValid(branch.Body, depth + 1, context)) &&
            SemanticProgramValidator.AreValid(chain.Otherwise, depth + 1, context);
    }
}
