using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Walks a semantic program requirement sequence and dispatches each requirement to its planner, recursing into nested bodies.
/// </summary>
internal static class RequirementPlanner
{
    internal static bool TryPlanRequirements(
        ImmutableArray<ProgramRequirement> requirements,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        foreach (var requirement in requirements)
        {
            if (planned.Count >= PlanLimits.MaximumStatements)
            {
                error = $"A program plan supports at most {PlanLimits.MaximumStatements} statements.";
                return false;
            }

            switch (requirement)
            {
                case AssignmentRequirement assignment:
                    if (!AssignmentPlanner.TryPlanAssignment(assignment, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case AugmentedAssignmentRequirement update:
                    if (!AssignmentPlanner.TryPlanAugmentedAssignment(update, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case ElementAssignmentRequirement element:
                    if (!AssignmentPlanner.TryPlanElementAssignment(element, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case OutputRequirement output:
                    if (!OutputPlanner.TryPlanOutput(output, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case SignClassificationRequirement classification:
                    if (!RequirementPlanner.TryPlanRequirements(
                        OutputPlanner.ExpandSignClassification(classification),
                        depth,
                        defined,
                        pack,
                        pipeline,
                        planned,
                        out error))
                    {
                        return false;
                    }

                    break;
                case BreakRequirement:
                    if (!LoopPlanner.TryPlanBreak(depth, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case ContinueRequirement continueStatement:
                    if (!LoopPlanner.TryPlanContinue(depth, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case ConditionalRequirement conditional:
                    if (!ConditionalPlanner.TryPlanConditional(conditional, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case ConditionalChainRequirement chain:
                    if (!ConditionalPlanner.TryPlanChain(chain, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case FileWriteRequirement fileWrite:
                    if (!FileWritePlanner.TryPlanFileWrite(fileWrite, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case SerializeRequirement serialize:
                    if (!SerializePlanner.TryPlanSerialize(serialize, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case DeserializeRequirement deserialize:
                    if (!DeserializePlanner.TryPlanDeserialize(deserialize, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case DirectoryListingRequirement listing:
                    if (!DirectoryListingPlanner.TryPlanDirectoryListing(listing, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case ImportRequirement import:
                    if (!ImportPlanner.TryPlanImport(import, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case FileReadRequirement fileRead:
                    if (!FileReadPlanner.TryPlanFileRead(fileRead, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case WhileRequirement repetition:
                    if (!LoopPlanner.TryPlanWhile(repetition, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case IterationRequirement iteration:
                    if (!LoopPlanner.TryPlanIteration(iteration, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case AccumulationRequirement accumulation:
                    if (!AccumulationPlanner.TryPlanAccumulation(accumulation, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case FunctionRequirement function:
                    if (!FunctionPlanner.TryPlanFunction(function, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case ReturnRequirement returned:
                    if (!FunctionPlanner.TryPlanReturn(returned, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case ClassRequirement declaredClass:
                    if (!ClassPlanner.TryPlanClass(declaredClass, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case CallRequirement call:
                    if (!CallPlanner.TryPlanCall(call, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case DictionaryIterationRequirement dictionaryIteration:
                    if (!DictionaryIterationPlanner.TryPlanDictionaryIteration(
                            dictionaryIteration,
                            depth,
                            defined,
                            pack,
                            pipeline,
                            planned,
                            out error))
                    {
                        return false;
                    }

                    break;
                case FilterRequirement filter:
                    if (!CollectionExpressionPlanner.TryPlanCollectionExpression(
                            filter.ResultName,
                            filter.ItemName,
                            filter.Source,
                            filter.Predicate,
                            "predicate",
                            "filter-binding",
                            "filter",
                            depth,
                            defined,
                            pack,
                            pipeline,
                            planned,
                            out error))
                    {
                        return false;
                    }

                    break;
                case DictionaryMapRequirement dictionaryMap:
                    if (!DictionaryMapPlanner.TryPlanDictionaryMap(
                            dictionaryMap,
                            depth,
                            defined,
                            pack,
                            pipeline,
                            planned,
                            out error))
                    {
                        return false;
                    }

                    break;
                case MapRequirement map:
                    if (!CollectionExpressionPlanner.TryPlanCollectionExpression(
                            map.ResultName,
                            map.ItemName,
                            map.Source,
                            map.Value,
                            "expression",
                            "map-binding",
                            "map",
                            depth,
                            defined,
                            pack,
                            pipeline,
                            planned,
                            out error))
                    {
                        return false;
                    }

                    break;
                case SortRequirement sort:
                    if (!SortPlanner.TryPlanSort(sort, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case RaiseRequirement raise:
                    if (!ExceptionPlanner.TryPlanRaise(raise, depth, defined, pack, pipeline, planned, out error))
                    {
                        return false;
                    }

                    break;
                case TryRequirement attempt:
                    if (!ExceptionPlanner.TryPlanTry(attempt, depth, defined, pack, pipeline, planned, out error))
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
