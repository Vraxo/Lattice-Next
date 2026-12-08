using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Lattice.Core.Generation;

namespace Lattice.Core.Verification;

/// <summary>
/// Derives candidate behavioral criteria from explicit language-neutral program requirements.
/// It never inspects rendered source or treats syntax-only requirements as expected behavior.
/// </summary>
public static class ProgramRequirementAcceptanceCriteriaFactory
{
    public static ImmutableArray<AcceptanceCriterionCandidate> Create(SemanticProgram program)
    {
        ArgumentNullException.ThrowIfNull(program);
        if (program.Requirements.IsDefaultOrEmpty)
        {
            return ImmutableArray<AcceptanceCriterionCandidate>.Empty;
        }

        var candidates = ImmutableArray.CreateBuilder<AcceptanceCriterionCandidate>();
        VisitRequirements(program.Requirements, "requirements", null, candidates);
        return candidates.DistinctBy(item => item.Criterion.Id, StringComparer.Ordinal).ToImmutableArray();
    }

    private static void VisitRequirements(
        ImmutableArray<ProgramRequirement> requirements,
        string path,
        string? functionName,
        ImmutableArray<AcceptanceCriterionCandidate>.Builder candidates)
    {
        for (var index = 0; index < requirements.Length; index++)
        {
            var requirement = requirements[index];
            var nodePath = $"{path}[{index}]";
            switch (requirement)
            {
                case SortRequirement sort:
                    AddSort(sort.ResultName, sort.Descending, nodePath, nameof(SortRequirement), functionName, candidates);
                    VisitExpression(sort.Source, nodePath + ".Source", functionName, candidates);
                    VisitExpression(sort.Key, nodePath + ".Key", functionName, candidates);
                    break;
                case FilterRequirement filter:
                    AddFilter(filter.ResultName, nodePath, nameof(FilterRequirement), functionName, candidates);
                    VisitExpression(filter.Source, nodePath + ".Source", functionName, candidates);
                    VisitExpression(filter.Predicate, nodePath + ".Predicate", functionName, candidates);
                    break;
                case FunctionRequirement function:
                    VisitRequirements(function.Body, nodePath + ".Body", function.Name, candidates);
                    break;
                case AssignmentRequirement simpleAssignment:
                    VisitExpression(simpleAssignment.Value, nodePath + ".Value", functionName, candidates);
                    break;
                case AugmentedAssignmentRequirement augmentedAssignment:
                    VisitExpression(augmentedAssignment.Target, nodePath + ".Target", functionName, candidates);
                    VisitExpression(augmentedAssignment.Value, nodePath + ".Value", functionName, candidates);
                    break;
                case ElementAssignmentRequirement elementAssignment:
                    VisitExpression(elementAssignment.Target, nodePath + ".Target", functionName, candidates);
                    VisitExpression(elementAssignment.Value, nodePath + ".Value", functionName, candidates);
                    break;
                case WhileRequirement loop:
                    VisitExpression(loop.Condition, nodePath + ".Condition", functionName, candidates);
                    VisitRequirements(loop.Body, nodePath + ".Body", functionName, candidates);
                    break;
                case ConditionalRequirement conditional:
                    VisitExpression(conditional.Condition, nodePath + ".Condition", functionName, candidates);
                    VisitRequirements(conditional.ThenRequirements, nodePath + ".ThenRequirements", functionName, candidates);
                    VisitRequirements(conditional.ElseRequirements, nodePath + ".ElseRequirements", functionName, candidates);
                    break;
                case OutputRequirement output:
                    VisitExpression(output.Value, nodePath + ".Value", functionName, candidates);
                    break;
                case SignClassificationRequirement classification:
                    VisitExpression(classification.Value, nodePath + ".Value", functionName, candidates);
                    break;
                case DirectoryListingRequirement listing:
                    VisitExpression(listing.Directory, nodePath + ".Directory", functionName, candidates);
                    VisitExpression(listing.SortKey, nodePath + ".SortKey", functionName, candidates);
                    VisitRequirements(listing.Body, nodePath + ".Body", functionName, candidates);
                    break;
                case FileWriteRequirement fileWrite:
                    VisitRequirements(fileWrite.Body, nodePath + ".Body", functionName, candidates);
                    break;
                case FileReadRequirement fileRead:
                    VisitRequirements(fileRead.Body, nodePath + ".Body", functionName, candidates);
                    break;
                case SerializeRequirement serialize:
                    VisitExpression(serialize.Value, nodePath + ".Value", functionName, candidates);
                    break;
                case IterationRequirement iteration:
                    VisitExpression(iteration.Source, nodePath + ".Source", functionName, candidates);
                    VisitRequirements(iteration.Body, nodePath + ".Body", functionName, candidates);
                    break;
                case DictionaryIterationRequirement dictionaryIteration:
                    VisitExpression(dictionaryIteration.Source, nodePath + ".Source", functionName, candidates);
                    VisitRequirements(dictionaryIteration.Body, nodePath + ".Body", functionName, candidates);
                    break;
                case MapRequirement collectionMap:
                    VisitExpression(collectionMap.Source, nodePath + ".Source", functionName, candidates);
                    VisitExpression(collectionMap.Value, nodePath + ".Value", functionName, candidates);
                    break;
                case AccumulationRequirement accumulation:
                    VisitExpression(accumulation.Source, nodePath + ".Source", functionName, candidates);
                    VisitExpression(accumulation.InitialValue, nodePath + ".InitialValue", functionName, candidates);
                    VisitExpression(accumulation.Update, nodePath + ".Update", functionName, candidates);
                    break;
                case DictionaryMapRequirement dictionaryMap:
                    VisitExpression(dictionaryMap.Source, nodePath + ".Source", functionName, candidates);
                    VisitExpression(dictionaryMap.Value, nodePath + ".Value", functionName, candidates);
                    break;
                case ReturnRequirement result:
                    VisitExpression(result.Value, nodePath + ".Value", functionName, candidates);
                    break;
                case CallRequirement call:
                    for (var argumentIndex = 0; argumentIndex < call.Arguments.Length; argumentIndex++)
                    {
                        VisitExpression(call.Arguments[argumentIndex],
                            $"{nodePath}.Arguments[{argumentIndex}]", functionName, candidates);
                    }
                    break;
                case ClassRequirement classRequirement:
                    for (var fieldIndex = 0; fieldIndex < classRequirement.Fields.Length; fieldIndex++)
                    {
                        VisitExpression(classRequirement.Fields[fieldIndex].InitialValue,
                            $"{nodePath}.Fields[{fieldIndex}].InitialValue", functionName, candidates);
                    }
                    for (var methodIndex = 0; methodIndex < classRequirement.Methods.Length; methodIndex++)
                    {
                        var method = classRequirement.Methods[methodIndex];
                        VisitRequirements(method.Body, $"{nodePath}.Methods[{methodIndex}].Body",
                            $"{classRequirement.Name}.{method.Name}", candidates);
                    }
                    break;
                case RaiseRequirement raise when raise.Condition is not null:
                    VisitExpression(raise.Condition, nodePath + ".Condition", functionName, candidates);
                    break;
                case HandlerRequirement handler:
                    VisitRequirements(handler.Body, nodePath + ".Body", functionName, candidates);
                    break;
                case TryRequirement attempt:
                    VisitRequirements(attempt.Body, nodePath + ".Body", functionName, candidates);
                    for (var handlerIndex = 0; handlerIndex < attempt.Handlers.Length; handlerIndex++)
                    {
                        VisitRequirements(attempt.Handlers[handlerIndex].Body,
                            $"{nodePath}.Handlers[{handlerIndex}].Body", functionName, candidates);
                    }
                    break;
                case ConditionalChainRequirement chain:
                    for (var branchIndex = 0; branchIndex < chain.Branches.Length; branchIndex++)
                    {
                        VisitExpression(chain.Branches[branchIndex].Condition,
                            $"{nodePath}.Branches[{branchIndex}].Condition", functionName, candidates);
                        VisitRequirements(chain.Branches[branchIndex].Body,
                            $"{nodePath}.Branches[{branchIndex}].Body", functionName, candidates);
                    }
                    VisitRequirements(chain.Otherwise, nodePath + ".Otherwise", functionName, candidates);
                    break;
            }
        }
    }

    private static void VisitExpression(
        SemanticExpression expression,
        string path,
        string? functionName,
        ImmutableArray<AcceptanceCriterionCandidate>.Builder candidates)
    {
        switch (expression)
        {
            case SemanticSortExpression sort:
                AddSort(functionName ?? "program", sort.Descending, path, nameof(SemanticSortExpression), functionName, candidates);
                VisitExpression(sort.Source, path + ".Source", functionName, candidates);
                VisitExpression(sort.Key, path + ".Key", functionName, candidates);
                break;
            case SemanticFilterExpression filter:
                AddFilter(functionName ?? "program", path, nameof(SemanticFilterExpression), functionName, candidates);
                VisitExpression(filter.Source, path + ".Source", functionName, candidates);
                VisitExpression(filter.Predicate, path + ".Predicate", functionName, candidates);
                break;
            case SemanticUnaryExpression unary:
                VisitExpression(unary.Operand, path + ".Operand", functionName, candidates);
                break;
            case SemanticBinaryExpression binary:
                VisitExpression(binary.Left, path + ".Left", functionName, candidates);
                VisitExpression(binary.Right, path + ".Right", functionName, candidates);
                break;
            case SemanticFunctionCallExpression call:
                for (var index = 0; index < call.Arguments.Length; index++)
                    VisitExpression(call.Arguments[index], $"{path}.Arguments[{index}]", functionName, candidates);
                break;
            case SemanticMemberAccessExpression member:
                VisitExpression(member.Target, path + ".Target", functionName, candidates);
                break;
            case SemanticMethodCallExpression method:
                VisitExpression(method.Target, path + ".Target", functionName, candidates);
                for (var index = 0; index < method.Arguments.Length; index++)
                    VisitExpression(method.Arguments[index], $"{path}.Arguments[{index}]", functionName, candidates);
                break;
            case SemanticConversionExpression conversion:
                VisitExpression(conversion.Value, path + ".Value", functionName, candidates);
                break;
            case SemanticTextTemplateExpression template:
                for (var index = 0; index < template.Parts.Length; index++)
                    VisitExpression(template.Parts[index], $"{path}.Parts[{index}]", functionName, candidates);
                break;
            case SemanticListLiteralExpression list:
                for (var index = 0; index < list.Items.Length; index++)
                    VisitExpression(list.Items[index], $"{path}.Items[{index}]", functionName, candidates);
                break;
            case SemanticRecordLiteralExpression record:
                for (var index = 0; index < record.Entries.Length; index++)
                    VisitExpression(record.Entries[index].Value, $"{path}.Entries[{index}].Value", functionName, candidates);
                break;
            case SemanticMapLiteralExpression map:
                for (var index = 0; index < map.Entries.Length; index++)
                    VisitExpression(map.Entries[index].Value, $"{path}.Entries[{index}].Value", functionName, candidates);
                break;
            case SemanticArgumentsExpression arguments:
                for (var index = 0; index < arguments.Values.Length; index++)
                    VisitExpression(arguments.Values[index], $"{path}.Values[{index}]", functionName, candidates);
                break;
            case SemanticGeneratorExpression generator:
                VisitExpression(generator.Source, path + ".Source", functionName, candidates);
                VisitExpression(generator.Value, path + ".Value", functionName, candidates);
                break;
            case SemanticTupleExpression tuple:
                VisitExpression(tuple.Value, path + ".Value", functionName, candidates);
                break;
            case SemanticRangeExpression range:
                VisitExpression(range.Start, path + ".Start", functionName, candidates);
                VisitExpression(range.End, path + ".End", functionName, candidates);
                break;
            case SemanticSubscriptExpression subscript:
                VisitExpression(subscript.Target, path + ".Target", functionName, candidates);
                VisitExpression(subscript.Key, path + ".Key", functionName, candidates);
                break;
            case SemanticCaseFoldExpression caseFold:
                VisitExpression(caseFold.Value, path + ".Value", functionName, candidates);
                break;
            case SemanticLengthExpression length:
                VisitExpression(length.Value, path + ".Value", functionName, candidates);
                break;
            case SemanticTotalExpression total:
                VisitExpression(total.Source, path + ".Source", functionName, candidates);
                break;
            case SemanticApiExpression api:
                for (var index = 0; index < api.Arguments.Length; index++)
                    VisitExpression(api.Arguments[index], $"{path}.Arguments[{index}]", functionName, candidates);
                break;
        }
    }

    private static void AddSort(
        string resultName,
        bool descending,
        string sourcePath,
        string sourceType,
        string? functionName,
        ImmutableArray<AcceptanceCriterionCandidate>.Builder candidates)
    {
        var direction = descending ? "descending" : "ascending";
        var description = sourceType == nameof(SortRequirement)
            ? $"The result collection '{resultName}' is ordered in {direction} order by its declared key."
            : functionName is null
                ? $"The program sorts its values in {direction} order by the declared key."
                : $"The function '{functionName}' returns values sorted in {direction} order by the declared key.";
        candidates.Add(new AcceptanceCriterionCandidate(
            new AcceptanceCriterion(CreateId("sort", sourcePath), description),
            SourceRequirementPath: sourcePath,
            SourceRequirementType: sourceType));
    }

    private static void AddFilter(
        string resultName,
        string sourcePath,
        string sourceType,
        string? functionName,
        ImmutableArray<AcceptanceCriterionCandidate>.Builder candidates)
    {
        var description = sourceType == nameof(FilterRequirement)
            ? $"The result collection '{resultName}' contains only source items that satisfy its declared predicate."
            : functionName is null
                ? "The program filters its source to items that satisfy the declared predicate."
                : $"The function '{functionName}' returns only items that satisfy its declared predicate.";
        candidates.Add(new AcceptanceCriterionCandidate(
            new AcceptanceCriterion(CreateId("filter", sourcePath), description),
            SourceRequirementPath: sourcePath,
            SourceRequirementType: sourceType));
    }

    private static string CreateId(string kind, string sourcePath)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sourcePath)))
            .ToLowerInvariant()[..10];
        return $"program-{kind}-{hash}";
    }
}
