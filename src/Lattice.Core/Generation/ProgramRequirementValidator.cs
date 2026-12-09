using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Validates one requirement of a semantic program and, through it, the requirements it contains.</summary>
internal static class ProgramRequirementValidator
{
    /// <summary>Returns true when this requirement is well formed in the given context.</summary>
    internal static bool IsValid(
        ProgramRequirement requirement,
        int depth,
        RequirementContext context) =>
        requirement switch
        {
            AssignmentRequirement assignment =>
                ProgramNameRules.IsValidName(assignment.VariableName) &&
                SemanticExpressionAnalysis.IsValid(assignment.Value),
            AugmentedAssignmentRequirement update =>
                AssignmentRequirementValidator.IsValidUpdateTarget(update.Target) &&
                update.Operator is SemanticExpressionOperator.Add or SemanticExpressionOperator.Subtract &&
                SemanticExpressionAnalysis.IsValid(update.Value) &&
                SemanticExpressionAnalysis.IsArithmetic(update.Value),
            ElementAssignmentRequirement element =>
                element.Target is SemanticSubscriptExpression &&
                SemanticExpressionAnalysis.IsValid(element.Target) &&
                SemanticExpressionAnalysis.IsValid(element.Value),
            OutputRequirement output =>
                SemanticExpressionAnalysis.IsValid(output.Value) &&
                CallRequirementValidator.IsValidDeclaredCall(output.Value, context),
            WhileRequirement repetition =>
                SemanticExpressionAnalysis.IsValid(repetition.Condition) &&
                SemanticExpressionAnalysis.GetReferencedNames(repetition.Condition).All(ProgramNameRules.IsValidName) &&
                SemanticValueKindAnalysis.IsCompatible(
                    SemanticValueKindAnalysis.Infer(repetition.Condition, context.Names, context.FunctionResults),
                    SemanticValueKind.Boolean) &&
                !repetition.Body.IsDefaultOrEmpty &&
                SemanticProgramValidator.AreValid(repetition.Body, depth + 1, context with { InsideIteration = true }),
            ConditionalRequirement conditional =>
                SemanticExpressionAnalysis.IsValid(conditional.Condition) &&
                (!conditional.ThenRequirements.IsDefaultOrEmpty ||
                 !conditional.ElseRequirements.IsDefaultOrEmpty) &&
                SemanticProgramValidator.AreValid(conditional.ThenRequirements, depth + 1, context) &&
                SemanticProgramValidator.AreValid(conditional.ElseRequirements, depth + 1, context),
            DictionaryMapRequirement dictionaryMap =>
                ProgramNameRules.IsValidName(dictionaryMap.ResultName) &&
                ProgramNameRules.IsValidName(dictionaryMap.ItemName) &&
                !string.Equals(dictionaryMap.ResultName, dictionaryMap.ItemName, StringComparison.Ordinal) &&
                SemanticExpressionAnalysis.IsValid(dictionaryMap.Source) &&
                SemanticExpressionAnalysis.IsValid(dictionaryMap.Value) &&
                ProgramNameRules.ReferencesName(dictionaryMap.Value, dictionaryMap.ItemName),
            SignClassificationRequirement classification =>
                ProgramNameRules.IsValidName(classification.VariableName) &&
                SemanticExpressionAnalysis.IsValid(classification.Value) &&
                ProgramNameRules.IsValidLabel(classification.PositiveLabel) &&
                ProgramNameRules.IsValidLabel(classification.NegativeLabel) &&
                ProgramNameRules.IsValidLabel(classification.ZeroLabel),
            ImportRequirement import => ProgramNameRules.IsValidModuleName(import.Module),
            FileWriteRequirement fileWrite =>
                ProgramNameRules.IsValidPath(fileWrite.Path) &&
                ProgramNameRules.IsValidName(fileWrite.StreamName) &&
                !fileWrite.Body.IsDefaultOrEmpty &&
                SemanticProgramValidator.AreValid(fileWrite.Body, depth + 1, context),
            SerializeRequirement serialize =>
                ProgramNameRules.IsValidFormat(serialize.Format) &&
                SemanticExpressionAnalysis.IsValid(serialize.Value) &&
                ProgramNameRules.IsValidName(serialize.StreamName) &&
                ProgramNameRules.IsValidIndent(serialize.Indent),
            DeserializeRequirement deserialize =>
                ProgramNameRules.IsValidFormat(deserialize.Format) &&
                ProgramNameRules.IsValidName(deserialize.StreamName) &&
                ProgramNameRules.IsValidName(deserialize.ResultName),
            DirectoryListingRequirement listing =>
                SemanticExpressionAnalysis.IsValid(listing.Directory) &&
                ProgramNameRules.IsValidName(listing.ItemName) &&
                SemanticExpressionAnalysis.IsValid(listing.SortKey) &&
                ProgramNameRules.ReferencesName(listing.SortKey, listing.ItemName) &&
                !listing.Body.IsDefaultOrEmpty &&
                SemanticProgramValidator.AreValid(listing.Body, depth + 1, context),
            FileReadRequirement fileRead =>
                ProgramNameRules.IsValidPath(fileRead.Path) &&
                ProgramNameRules.IsValidName(fileRead.StreamName) &&
                !fileRead.Body.IsDefaultOrEmpty &&
                SemanticProgramValidator.AreValid(fileRead.Body, depth + 1, context),
            IterationRequirement iteration =>
                ProgramNameRules.IsValidName(iteration.ItemName) &&
                SemanticExpressionAnalysis.IsValid(iteration.Source) &&
                !iteration.Body.IsDefaultOrEmpty &&
                SemanticProgramValidator.AreValid(iteration.Body, depth + 1, context with { InsideIteration = true }),
            ContinueRequirement continueStatement => context.InsideIteration,
            BreakRequirement => context.InsideIteration,
            FilterRequirement filter =>
                ProgramNameRules.IsValidName(filter.ResultName) &&
                ProgramNameRules.IsValidName(filter.ItemName) &&
                !string.Equals(filter.ResultName, filter.ItemName, StringComparison.Ordinal) &&
                SemanticExpressionAnalysis.IsValid(filter.Source) &&
                ProgramNameRules.ReferencesName(filter.Predicate, filter.ItemName),
            MapRequirement map =>
                ProgramNameRules.IsValidName(map.ResultName) &&
                ProgramNameRules.IsValidName(map.ItemName) &&
                !string.Equals(map.ResultName, map.ItemName, StringComparison.Ordinal) &&
                SemanticExpressionAnalysis.IsValid(map.Source) &&
                ProgramNameRules.ReferencesName(map.Value, map.ItemName),
            AccumulationRequirement accumulation =>
                ProgramNameRules.IsValidName(accumulation.AccumulatorName) &&
                ProgramNameRules.IsValidName(accumulation.ItemName) &&
                !string.Equals(accumulation.AccumulatorName, accumulation.ItemName, StringComparison.Ordinal) &&
                accumulation.AccumulatorKind is SemanticCollectionItemKind.Number or SemanticCollectionItemKind.Text &&
                SemanticExpressionAnalysis.IsValid(accumulation.Source) &&
                SemanticExpressionAnalysis.IsValid(accumulation.InitialValue) &&
                ProgramNameRules.ReferencesName(accumulation.Update, accumulation.AccumulatorName) &&
                ProgramNameRules.ReferencesName(accumulation.Update, accumulation.ItemName),
            SortRequirement sort =>
                ProgramNameRules.IsValidName(sort.ResultName) &&
                ProgramNameRules.IsValidName(sort.ItemName) &&
                !string.Equals(sort.ResultName, sort.ItemName, StringComparison.Ordinal) &&
                SemanticExpressionAnalysis.IsValid(sort.Source) &&
                ProgramNameRules.ReferencesName(sort.Key, sort.ItemName),
            DictionaryIterationRequirement iteration =>
                ProgramNameRules.IsValidName(iteration.KeyName) &&
                ProgramNameRules.IsValidName(iteration.ValueName) &&
                !string.Equals(iteration.KeyName, iteration.ValueName, StringComparison.Ordinal) &&
                SemanticExpressionAnalysis.IsValid(iteration.Source) &&
                !iteration.Body.IsDefaultOrEmpty &&
                SemanticProgramValidator.AreValid(iteration.Body, depth + 1, context with { InsideIteration = true }),
            ConditionalChainRequirement chain => ControlFlowRequirementValidator.IsValidChain(chain, depth, context),
            FunctionRequirement function => FunctionRequirementValidator.IsValidFunction(function, depth, context),
            ReturnRequirement ret => FunctionRequirementValidator.IsValidReturn(ret, context),
            CallRequirement call => CallRequirementValidator.IsValidCall(call, context),
            ClassRequirement declaredClass => ClassRequirementValidator.IsValidClass(declaredClass, depth, context),
            RaiseRequirement raise => ExceptionRequirementValidator.IsValidRaise(raise, context),
            TryRequirement attempt => ExceptionRequirementValidator.IsValidTry(attempt, depth, context),
            _ => false
        };
}
