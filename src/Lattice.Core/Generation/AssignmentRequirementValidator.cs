using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Validates assignment, augmented-assignment, and element-assignment requirements.</summary>
internal static class AssignmentRequirementValidator
{
    internal static bool IsValidUpdateTarget(SemanticExpression target) =>
        target switch
        {
            SemanticNameExpression name => ProgramNameRules.IsValidName(name.Name),
            SemanticMemberAccessExpression member =>
                ProgramNameRules.IsValidName(member.Member) && SemanticExpressionAnalysis.IsValid(member.Target),
            _ => false
        };
}
