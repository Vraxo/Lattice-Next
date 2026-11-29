using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Traverses ordered requirement blocks, enforces the planned-statement budget, and dispatches each
/// <see cref="ProgramRequirement"/> to its family-specific planner.
/// </summary>
internal static class SemanticRequirementPlanner
{
    internal static bool TryPlanRequirements(
        ImmutableArray<ProgramRequirement> requirements,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        foreach (var requirement in requirements)
        {
            if (!context.TryEnsureStatementCapacity(out error))
            {
                return false;
            }

            switch (requirement)
            {
                case AssignmentRequirement assignment:
                    if (!SemanticStatementPlanner.TryPlanAssignment(assignment, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case AugmentedAssignmentRequirement update:
                    if (!SemanticStatementPlanner.TryPlanAugmentedAssignment(update, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case ElementAssignmentRequirement element:
                    if (!SemanticStatementPlanner.TryPlanElementAssignment(element, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case OutputRequirement output:
                    if (!SemanticStatementPlanner.TryPlanOutput(output, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case SignClassificationRequirement classification:
                    if (!SemanticBranchPlanner.TryPlanSignClassification(classification, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case BreakRequirement:
                    if (!SemanticLoopPlanner.TryPlanBreak(depth, context, out error))
                    {
                        return false;
                    }

                    break;
                case ContinueRequirement:
                    if (!SemanticLoopPlanner.TryPlanContinue(depth, context, out error))
                    {
                        return false;
                    }

                    break;
                case ConditionalRequirement conditional:
                    if (!SemanticBranchPlanner.TryPlanConditional(conditional, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case ConditionalChainRequirement chain:
                    if (!SemanticBranchPlanner.TryPlanChain(chain, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case FileWriteRequirement fileWrite:
                    if (!SemanticFileIoPlanner.TryPlanFileWrite(fileWrite, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case SerializeRequirement serialize:
                    if (!SemanticFileIoPlanner.TryPlanSerialize(serialize, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case DeserializeRequirement deserialize:
                    if (!SemanticFileIoPlanner.TryPlanDeserialize(deserialize, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case DirectoryListingRequirement listing:
                    if (!SemanticFileIoPlanner.TryPlanDirectoryListing(listing, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case ImportRequirement import:
                    if (!SemanticStatementPlanner.TryPlanImport(import, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case FileReadRequirement fileRead:
                    if (!SemanticFileIoPlanner.TryPlanFileRead(fileRead, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case WhileRequirement repetition:
                    if (!SemanticLoopPlanner.TryPlanWhile(repetition, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case IterationRequirement iteration:
                    if (!SemanticLoopPlanner.TryPlanIteration(iteration, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case AccumulationRequirement accumulation:
                    if (!SemanticCollectionPlanner.TryPlanAccumulation(accumulation, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case FunctionRequirement function:
                    if (!SemanticDeclarationPlanner.TryPlanFunction(function, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case ReturnRequirement returned:
                    if (!SemanticDeclarationPlanner.TryPlanReturn(returned, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case ClassRequirement declaredClass:
                    if (!SemanticDeclarationPlanner.TryPlanClass(declaredClass, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case CallRequirement call:
                    if (!SemanticCallPlanner.TryPlanCall(call, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case DictionaryIterationRequirement dictionaryIteration:
                    if (!SemanticLoopPlanner.TryPlanDictionaryIteration(
                            dictionaryIteration,
                            depth,
                            defined,
                            context,
                            out error))
                    {
                        return false;
                    }

                    break;
                case FilterRequirement filter:
                    if (!SemanticCollectionPlanner.TryPlanFilter(filter, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case DictionaryMapRequirement dictionaryMap:
                    if (!SemanticCollectionPlanner.TryPlanDictionaryMap(
                            dictionaryMap,
                            depth,
                            defined,
                            context,
                            out error))
                    {
                        return false;
                    }

                    break;
                case MapRequirement map:
                    if (!SemanticCollectionPlanner.TryPlanMap(map, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case SortRequirement sort:
                    if (!SemanticCollectionPlanner.TryPlanSort(sort, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case RaiseRequirement raise:
                    if (!SemanticErrorHandlingPlanner.TryPlanRaise(raise, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                case TryRequirement attempt:
                    if (!SemanticErrorHandlingPlanner.TryPlanTry(attempt, depth, defined, context, out error))
                    {
                        return false;
                    }

                    break;
                default:
                    error = $"The program requirement '{requirement.GetType().Name}' has no known operation.";
                    return false;
            }
        }

        return true;
    }
}
