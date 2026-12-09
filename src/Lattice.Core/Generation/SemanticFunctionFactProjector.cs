using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class SemanticFunctionFactProjector
{
    /// <summary>
    /// Projects declared functions into function requirements. A declaration is projected once, before
    /// every other requirement, and each captured call becomes an output of that call.
    /// </summary>
    internal static bool TryProjectFunctions(
        ImmutableArray<SequenceSemanticFact> facts,
        ImmutableArray<ProgramRequirement>.Builder declarations,
        ImmutableArray<RequirementEvent>.Builder events,
        ref int eventOrder,
        out string? error)
    {
        error = null;
        var declarationFacts = facts.Where(fact => fact.Id == FunctionFactIds.FunctionFactId).ToArray();
        if (declarationFacts.Length == 0)
        {
            if (facts.Any(fact => string.Equals(fact.Id, FunctionFactIds.FunctionKeywordFactId, StringComparison.Ordinal)))
            {
                error = "A request that declares a function is planned only when its declaration is captured.";
                return false;
            }

            return true;
        }

        if (declarationFacts.Length > 1)
        {
            error = "A generic program supports one captured function declaration per request.";
            return false;
        }

        var declaration = declarationFacts[0];
        if (!TryGetNames(declaration, out var functionNames) ||
            functionNames.IsDefaultOrEmpty ||
            functionNames.Any(string.IsNullOrWhiteSpace))
        {
            error = "A generic function requirement requires declared function names.";
            return false;
        }

        var declaredParameters = FunctionParameterListReader.GetParameterLists(declaration, functionNames.Length, out error);
        if (declaredParameters is not { } parameters)
        {
            return false;
        }

        var results = ImmutableArray<SemanticExpression>.Empty;
        var resultFact = facts.FirstOrDefault(fact => fact.Id == FunctionFactIds.FunctionResultFactId);
        if (resultFact is not null &&
            !TryGetExpressions(resultFact, FunctionFactIds.ReturnValueId, out results))
        {
            error = "A generic function result requires typed value expressions.";
            return false;
        }

        var bodyFact = facts.FirstOrDefault(fact => fact.Id == FunctionFactIds.FunctionBodyFactId);
        var branchFact = facts.FirstOrDefault(fact => fact.Id == FunctionFactIds.FunctionBranchesFactId);
        var otherwiseFact = facts.FirstOrDefault(fact => fact.Id == FunctionFactIds.FunctionOtherwiseFactId);
        if (functionNames.Length > 1 &&
            (bodyFact is not null || branchFact is not null || otherwiseFact is not null))
        {
            error = "A generic program describes a captured function body for one declared function at a time.";
            return false;
        }

        var assignments = ImmutableArray<AssignmentRequirement>.Empty;
        if (bodyFact is not null)
        {
            if (!TryGetNames(bodyFact, out var localNames) ||
                !TryGetExpressions(bodyFact, FunctionFactIds.ReturnValueId, out var localValues) ||
                localNames.IsDefaultOrEmpty ||
                localNames.Length != localValues.Length ||
                localNames.Any(string.IsNullOrWhiteSpace))
            {
                error = "A generic function body requires aligned local names and typed value expressions.";
                return false;
            }

            assignments = Enumerable.Range(0, localNames.Length)
                .Select(index => new AssignmentRequirement(localNames[index], localValues[index]))
                .ToImmutableArray();
        }

        ConditionalChainRequirement? chain = null;
        if (branchFact is not null)
        {
            if (!TryGetExpressions(branchFact, FunctionFactIds.ConditionValueId, out var conditions) ||
                !TryGetExpressions(branchFact, FunctionFactIds.ReturnValueId, out var branchValues) ||
                conditions.IsDefaultOrEmpty ||
                conditions.Length != branchValues.Length)
            {
                error = "A generic branch chain requires aligned conditions and typed results.";
                return false;
            }

            var otherwise = ImmutableArray<ProgramRequirement>.Empty;
            if (otherwiseFact is not null)
            {
                if (!TryGetExpressions(otherwiseFact, FunctionFactIds.ReturnValueId, out var otherwiseValues) ||
                    otherwiseValues.Length != 1)
                {
                    error = "A generic otherwise clause requires exactly one typed value expression.";
                    return false;
                }

                otherwise = [new ReturnRequirement(otherwiseValues[0])];
            }

            chain = new ConditionalChainRequirement(
                Enumerable.Range(0, conditions.Length)
                    .Select(index => new ConditionalBranch(
                        conditions[index],
                        [new ReturnRequirement(branchValues[index])]))
                    .ToImmutableArray(),
                otherwise);
        }
        else if (otherwiseFact is not null)
        {
            error = "A generic otherwise clause requires the branch chain it completes.";
            return false;
        }

        var conversionFact = facts.FirstOrDefault(fact => fact.Id == FunctionFactIds.FunctionConversionFactId);
        var templateFact = facts.FirstOrDefault(fact => fact.Id == FunctionFactIds.FunctionTemplateFactId);
        var samplesFact = facts.FirstOrDefault(fact => fact.Id == FunctionFactIds.FunctionSamplesFactId);
        if (functionNames.Length > 1 &&
            (conversionFact is not null || templateFact is not null || samplesFact is not null))
        {
            error = "A generic program captures a converted, templated, or sampled result for one function at a time.";
            return false;
        }

        if (parameters[0].IsDefaultOrEmpty)
        {
            error = "A generic function requirement requires named parameters.";
            return false;
        }

        ProgramRequirement? conversion = null;
        if (conversionFact is not null &&
            !FunctionConversionRequirementReader.TryBuildConversion(conversionFact, parameters[0][0].Name, out conversion, out error))
        {
            return false;
        }

        ReturnRequirement? templateResult = null;
        if (templateFact is not null &&
            !FunctionTemplateResultReader.TryBuildTemplateResult(templateFact, parameters[0][0].Name, out templateResult, out error))
        {
            return false;
        }

        var bodies = ImmutableArray.CreateBuilder<ImmutableArray<ProgramRequirement>>();
        var returned = ImmutableArray.CreateBuilder<SemanticExpression>();
        for (var index = 0; index < functionNames.Length; index++)
        {
            var body = ImmutableArray.CreateBuilder<ProgramRequirement>();
            foreach (var assignment in assignments)
            {
                body.Add(assignment);
            }

            if (functionNames.Length > 1)
            {
                if (results.Length != functionNames.Length)
                {
                    error = "A generic function declaration group requires one result per declared function.";
                    return false;
                }

                body.Add(new ReturnRequirement(results[index]));
                returned.Add(results[index]);
            }
            else if (chain is not null)
            {
                body.Add(chain);
                foreach (var branch in chain.Branches)
                {
                    returned.Add(((ReturnRequirement)branch.Body[0]).Value);
                }

                if (!chain.Otherwise.IsDefaultOrEmpty)
                {
                    returned.Add(((ReturnRequirement)chain.Otherwise[0]).Value);
                }
            }
            else if (results.Length == 1)
            {
                body.Add(new ReturnRequirement(results[0]));
                returned.Add(results[0]);
            }
            else if (conversion is not null)
            {
                body.Add(conversion);
            }
            else if (templateResult is not null)
            {
                body.Add(templateResult);
                returned.Add(templateResult.Value);
            }

            if (body.Count == 0)
            {
                error = "A generic function requirement requires at least one body requirement.";
                return false;
            }

            bodies.Add(body.ToImmutable());
        }

        var resultKind = FunctionResultKindInference.InferResultKind(returned);
        for (var index = 0; index < functionNames.Length; index++)
        {
            declarations.Add(new FunctionRequirement(
                functionNames[index],
                parameters[index],
                resultKind,
                bodies[index]));
        }

        if (samplesFact is not null)
        {
            if (!samplesFact.Collections.TryGetValue(FunctionFactIds.SampleValueId, out var samples) ||
                samples.IsDefaultOrEmpty)
            {
                error = "A generic sample call requires the captured sample arguments.";
                return false;
            }

            foreach (var sample in samples)
            {
                events.Add(new RequirementEvent(
                    0,
                    eventOrder++,
                    new OutputRequirement(new SemanticFunctionCallExpression(
                        functionNames[0],
                        [new SemanticTextExpression(sample)]))));
            }
        }

        var callFact = facts.FirstOrDefault(fact => fact.Id == FunctionFactIds.FunctionCallFactId);
        if (callFact is not null)
        {
            if (!TryGetExpressions(callFact, FunctionFactIds.CallValueId, out var calls) || calls.IsDefaultOrEmpty)
            {
                error = "A generic function call requires typed call expressions.";
                return false;
            }

            if (calls.Any(call =>
                    call is not SemanticFunctionCallExpression declaredCall ||
                    !functionNames.Contains(declaredCall.Name, StringComparer.Ordinal)))
            {
                error = "A generic function call must call one of the declared functions.";
                return false;
            }

            var callPositions = GetCollectionPositions(callFact, FunctionFactIds.CallValueId, calls.Length);
            for (var index = 0; index < calls.Length; index++)
            {
                events.Add(new RequirementEvent(
                    callPositions[index],
                    eventOrder++,
                    new OutputRequirement(calls[index])));
            }
        }

        return true;
    }
}
