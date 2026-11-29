using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class SemanticFunctionFactProjector
{
    private const string FunctionFactId = "program.requirement.function";
    private const string FunctionParametersValueId = "parameters";
    private const string FunctionBodyFactId = "program.requirement.function.body";
    private const string FunctionResultFactId = "program.requirement.function.result";
    private const string FunctionBranchesFactId = "program.requirement.function.branches";
    private const string FunctionOtherwiseFactId = "program.requirement.function.otherwise";
    private const string FunctionCallFactId = "program.requirement.function.call";
    private const string ConditionValueId = "condition";
    private const string ReturnValueId = "value";
    private const string CallValueId = "call";
    private const string FunctionConversionFactId = "program.requirement.function.conversion";
    private const string FunctionTemplateFactId = "program.requirement.function.template";
    private const string FunctionSamplesFactId = "program.requirement.function.samples";
    private const string ConversionTargetValueId = "target";
    private const string ConversionErrorValueId = "error";
    private const string ConversionFallbackValueId = "fallback";
    private const string TemplatePrefixValueId = "prefix";
    private const string TemplateSuffixValueId = "suffix";
    private const string SampleValueId = "sample";
    private const string FunctionKeywordFactId = "program.function";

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
        var declarationFacts = facts.Where(fact => fact.Id == FunctionFactId).ToArray();
        if (declarationFacts.Length == 0)
        {
            if (facts.Any(fact => string.Equals(fact.Id, FunctionKeywordFactId, StringComparison.Ordinal)))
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

        var declaredParameters = GetParameterLists(declaration, functionNames.Length, out error);
        if (declaredParameters is not { } parameters)
        {
            return false;
        }

        var results = ImmutableArray<SemanticExpression>.Empty;
        var resultFact = facts.FirstOrDefault(fact => fact.Id == FunctionResultFactId);
        if (resultFact is not null &&
            !TryGetExpressions(resultFact, ReturnValueId, out results))
        {
            error = "A generic function result requires typed value expressions.";
            return false;
        }

        var bodyFact = facts.FirstOrDefault(fact => fact.Id == FunctionBodyFactId);
        var branchFact = facts.FirstOrDefault(fact => fact.Id == FunctionBranchesFactId);
        var otherwiseFact = facts.FirstOrDefault(fact => fact.Id == FunctionOtherwiseFactId);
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
                !TryGetExpressions(bodyFact, ReturnValueId, out var localValues) ||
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
            if (!TryGetExpressions(branchFact, ConditionValueId, out var conditions) ||
                !TryGetExpressions(branchFact, ReturnValueId, out var branchValues) ||
                conditions.IsDefaultOrEmpty ||
                conditions.Length != branchValues.Length)
            {
                error = "A generic branch chain requires aligned conditions and typed results.";
                return false;
            }

            var otherwise = ImmutableArray<ProgramRequirement>.Empty;
            if (otherwiseFact is not null)
            {
                if (!TryGetExpressions(otherwiseFact, ReturnValueId, out var otherwiseValues) ||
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

        var conversionFact = facts.FirstOrDefault(fact => fact.Id == FunctionConversionFactId);
        var templateFact = facts.FirstOrDefault(fact => fact.Id == FunctionTemplateFactId);
        var samplesFact = facts.FirstOrDefault(fact => fact.Id == FunctionSamplesFactId);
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
            !TryBuildConversion(conversionFact, parameters[0][0].Name, out conversion, out error))
        {
            return false;
        }

        ReturnRequirement? templateResult = null;
        if (templateFact is not null &&
            !TryBuildTemplateResult(templateFact, parameters[0][0].Name, out templateResult, out error))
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

        var resultKind = InferResultKind(returned);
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
            if (!samplesFact.Collections.TryGetValue(SampleValueId, out var samples) ||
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

        var callFact = facts.FirstOrDefault(fact => fact.Id == FunctionCallFactId);
        if (callFact is not null)
        {
            if (!TryGetExpressions(callFact, CallValueId, out var calls) || calls.IsDefaultOrEmpty)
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

            var callPositions = GetCollectionPositions(callFact, CallValueId, calls.Length);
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

    /// <summary>
    /// Builds the attempted conversion a declaration performs and the recovery it describes: the body
    /// converts the declared parameter and the handler returns the captured fallback message.
    /// </summary>
    private static bool TryBuildConversion(
        SequenceSemanticFact fact,
        string parameterName,
        out ProgramRequirement? requirement,
        out string? error)
    {
        requirement = null;
        error = null;
        if (!fact.Values.TryGetValue(ConversionTargetValueId, out var targetText) ||
            !Enum.TryParse<SemanticValueKind>(targetText, ignoreCase: false, out var target) ||
            target is not (SemanticValueKind.Number or SemanticValueKind.Text) ||
            !fact.Values.TryGetValue(ConversionErrorValueId, out var errorType) ||
            string.IsNullOrWhiteSpace(errorType) ||
            !fact.Values.TryGetValue(ConversionFallbackValueId, out var fallback))
        {
            error = "A generic conversion requires a target kind, a handled error type, and a fallback message.";
            return false;
        }

        requirement = new TryRequirement(
            [
                new ReturnRequirement(new SemanticConversionExpression(
                    target,
                    new SemanticNameExpression(parameterName)))
            ],
            [
                new HandlerRequirement(
                    errorType,
                    [new ReturnRequirement(new SemanticTextExpression(fallback))])
            ],
            ResultName: null);
        return true;
    }

    /// <summary>
    /// Builds the text a declaration returns when it embeds one parameter between captured fragments.
    /// </summary>
    private static bool TryBuildTemplateResult(
        SequenceSemanticFact fact,
        string parameterName,
        out ReturnRequirement? requirement,
        out string? error)
    {
        requirement = null;
        error = null;
        if (!fact.Values.TryGetValue(TemplatePrefixValueId, out var prefix) ||
            !fact.Values.TryGetValue(TemplateSuffixValueId, out var suffix))
        {
            error = "A generic text template requires the fragments that surround the embedded value.";
            return false;
        }

        requirement = new ReturnRequirement(new SemanticTextTemplateExpression(
            [
                new SemanticTextExpression(prefix),
                new SemanticNameExpression(parameterName),
                new SemanticTextExpression(suffix)
            ]));
        return true;
    }

    /// <summary>
    /// Reads the parameter list of every declared function. A declaration group carries one captured
    /// parameter list per function, and each captured list names its parameters in call order.
    /// </summary>
    private static ImmutableArray<ImmutableArray<FunctionParameter>>? GetParameterLists(
        SequenceSemanticFact declaration,
        int count,
        out string? error)
    {
        error = null;
        ImmutableArray<string> declared;
        if (declaration.Collections.TryGetValue(FunctionParametersValueId, out var collection))
        {
            declared = collection;
        }
        else if (declaration.Values.TryGetValue(FunctionParametersValueId, out var single))
        {
            declared = [single];
        }
        else
        {
            error = "A generic function requirement requires declared parameters.";
            return null;
        }

        if (declared.IsDefault || declared.Length == 0)
        {
            error = "A generic function requirement requires declared parameters.";
            return null;
        }

        if (count == 1)
        {
            // A single declaration captures one entry per spoken parameter, so every entry names a parameter.
            var names = declared
                .SelectMany(entry => entry.Split(
                    ',',
                    StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                .ToImmutableArray();
            if (names.IsDefaultOrEmpty || names.Any(string.IsNullOrWhiteSpace))
            {
                error = "A generic function requirement requires named parameters.";
                return null;
            }

            return [names.Select(name => new FunctionParameter(name, null)).ToImmutableArray()];
        }

        if (declared.Length != count)
        {
            error = "A generic function requirement requires one parameter list per declared function.";
            return null;
        }

        var lists = ImmutableArray.CreateBuilder<ImmutableArray<FunctionParameter>>();
        foreach (var entry in declared)
        {
            var parameterNames = entry.Split(
                ',',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parameterNames.Length == 0)
            {
                error = "A generic function requirement requires named parameters.";
                return null;
            }

            lists.Add(parameterNames
                .Select(name => new FunctionParameter(name, null))
                .ToImmutableArray());
        }

        return lists.ToImmutable();
    }

    /// <summary>
    /// Infers the result kind a group of declarations states: every returned value must agree on one
    /// known kind, and an undeclared result leaves the kind unknown.
    /// </summary>
    private static SemanticValueKind? InferResultKind(
        ImmutableArray<SemanticExpression>.Builder returned)
    {
        if (returned.Count == 0)
        {
            return null;
        }

        SemanticValueKind? result = null;
        foreach (var expression in returned)
        {
            var kind = SemanticValueKindAnalysis.Infer(
                expression,
                ImmutableDictionary.Create<string, SemanticValueKind>(StringComparer.Ordinal),
                ImmutableDictionary.Create<string, SemanticValueKind>(StringComparer.Ordinal));
            if (kind is not { } known)
            {
                return null;
            }

            if (result is { } declared && declared != known)
            {
                return null;
            }

            result = known;
        }

        return result;
    }
}
