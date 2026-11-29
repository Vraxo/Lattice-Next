using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class SemanticStatementFactProjector
{
    private const string AssignmentTargetFactId = "program.assignment.target";
    private const string AssignmentValueFactId = "program.assignment.value";
    private const string OutputFactId = "program.requirement.output";
    private const string CapturedOutputFactId = "value.output";
    private const string CapturedOutputValueId = "content";
    private const string ExpressionOutputFactPrefix = "value.output.expression";
    private const string OutputValueId = "value";
    private const string BranchSeparatorValueId = "branch";

    internal static bool TryProjectImportsAndApiCalls(
        ImmutableArray<SequenceSemanticFact> facts,
        ImmutableArray<RequirementEvent>.Builder events,
        ref int eventOrder,
        out string? error)
    {
        error = null;
        var import = facts.FirstOrDefault(fact => fact.Id == "program.requirement.import");
        if (import is not null)
        {
            if (!TryGetCollection(import, "module", out var modules) || modules.IsDefaultOrEmpty)
            {
                error = "An import requires module names.";
                return false;
            }

            var positions = GetCollectionPositions(import, "module", modules.Length);
            for (var index = 0; index < modules.Length; index++)
            {
                events.Add(new RequirementEvent(positions[index], eventOrder++, new ImportRequirement(modules[index])));
            }
        }

        var calls = facts.FirstOrDefault(fact => fact.Id == "program.requirement.api-call");
        var arguments = facts.FirstOrDefault(fact => fact.Id == "program.requirement.api-arguments");
        var parameterFacts = facts.Where(fact => fact.Id is "program.requirement.api-parameters" or "program.requirement.api-text-parameters").ToArray();
        var defaults = facts.FirstOrDefault(fact => fact.Id == "program.requirement.api-default-result");
        var results = facts.FirstOrDefault(fact => fact.Id == "program.requirement.api-result");
        if (calls is null)
        {
            if (arguments is not null || parameterFacts.Length > 0 || defaults is not null || results is not null)
            {
                error = "API arguments and result names need a declared API invocation.";
                return false;
            }

            return true;
        }

        if (!TryGetCollection(calls, "contract", out var contracts) || contracts.IsDefaultOrEmpty)
        {
            error = "An API invocation requires contract references.";
            return false;
        }

        var callPositions = GetCollectionPositions(calls, "contract", contracts.Length);
        var callEnds = calls.CollectionSentenceEnds.TryGetValue("contract", out var ends) && ends.Length == contracts.Length
            ? ends : Enumerable.Repeat(int.MaxValue, contracts.Length).ToImmutableArray();
        var callArguments = Enumerable.Repeat(ImmutableArray<SemanticExpression>.Empty, contracts.Length).ToArray();
        var argumentSeen = new bool[contracts.Length];
        var resultNames = new string?[contracts.Length];
        int FindCall(int position) => Enumerable.Range(0, contracts.Length)
            .Where(index => callPositions[index] <= position && position < callEnds[index])
            .OrderBy(index => callPositions[index]).LastOrDefault(-1);

        if (arguments is not null)
        {
            if (!TryGetExpressions(arguments, "values", out var values))
            {
                error = "API arguments need typed argument lists.";
                return false;
            }

            var positions = GetCollectionPositions(arguments, "values", values.Length);
            for (var index = 0; index < values.Length; index++)
            {
                var call = FindCall(positions[index]);
                if (call < 0 || argumentSeen[call] || values[index] is not SemanticArgumentsExpression inputs)
                {
                    error = "Each API argument clause must belong to one invocation in its sentence.";
                    return false;
                }

                callArguments[call] = inputs.Values;
                argumentSeen[call] = true;
            }
        }

        if (parameterFacts.Length > 0)
        {
            var slots = Enumerable.Range(0, contracts.Length)
                .Select(_ => new SortedDictionary<int, SemanticExpression>()).ToArray();
            foreach (var parameters in parameterFacts)
            {
                var fields = parameters.ExpressionCollections.Keys.Concat(parameters.Expressions.Keys).Distinct(StringComparer.Ordinal);
                foreach (var field in fields)
                {
                    if (!field.StartsWith("argument", StringComparison.Ordinal) ||
                        !int.TryParse(field.AsSpan("argument".Length), out var slot) || slot is < 0 or > 7 ||
                        !TryGetExpressions(parameters, field, out var values))
                    {
                        error = "API parameters need typed argument slots numbered zero through seven.";
                        return false;
                    }

                    var positions = GetCollectionPositions(parameters, field, values.Length);
                    for (var index = 0; index < values.Length; index++)
                    {
                        var call = FindCall(positions[index]);
                        if (call < 0 || argumentSeen[call] || !slots[call].TryAdd(slot, values[index]))
                        {
                            error = "An API argument slot must belong to one invocation and cannot duplicate a supplied argument list.";
                            return false;
                        }
                    }
                }

            }

            for (var call = 0; call < contracts.Length; call++)
            {
                if (slots[call].Count == 0)
                {
                    continue;
                }

                if (!slots[call].Keys.SequenceEqual(Enumerable.Range(0, slots[call].Count)))
                {
                    error = "API argument slots must be contiguous, starting at zero.";
                    return false;
                }

                callArguments[call] = slots[call].Values.ToImmutableArray();
            }
        }

        if (results is not null)
        {
            if (!TryGetCollection(results, "name", out var names))
            {
                error = "API result bindings need names.";
                return false;
            }

            var positions = GetCollectionPositions(results, "name", names.Length);
            for (var index = 0; index < names.Length; index++)
            {
                var call = FindCall(positions[index]);
                if (call < 0 || resultNames[call] is not null)
                {
                    error = "Each API result name must belong to one invocation in its sentence.";
                    return false;
                }

                resultNames[call] = names[index];
            }
        }

        if (defaults is not null)
        {
            if (!TryGetCollection(defaults, "name", out var names))
            {
                error = "Default API result bindings need names.";
                return false;
            }

            var positions = GetCollectionPositions(defaults, "name", names.Length);
            var seen = new HashSet<int>();
            for (var index = 0; index < names.Length; index++)
            {
                var call = FindCall(positions[index]);
                if (call < 0 || !seen.Add(call))
                {
                    error = "Each default API result must belong to one invocation.";
                    return false;
                }

                resultNames[call] ??= names[index];
            }
        }

        for (var index = 0; index < contracts.Length; index++)
        {
            ProgramRequirement requirement = resultNames[index] is { } name
                ? new AssignmentRequirement(name, new SemanticApiExpression(contracts[index]) { Arguments = callArguments[index] })
                : new CallRequirement("invoke", callArguments[index]) { ApiContract = contracts[index] };
            events.Add(new RequirementEvent(callPositions[index], eventOrder++, requirement));
        }

        return true;
    }

    internal static bool TryProjectAssignments(
        ImmutableArray<SequenceSemanticFact> facts,
        ImmutableArray<RequirementEvent>.Builder events,
        ref int eventOrder,
        out string? error)
    {
        error = null;
        var assignmentTarget = facts.FirstOrDefault(fact => fact.Id == AssignmentTargetFactId);
        var assignmentValue = facts.FirstOrDefault(fact => fact.Id == AssignmentValueFactId);
        if (assignmentTarget is null && assignmentValue is null)
        {
            return true;
        }

        if (assignmentTarget is null || assignmentValue is null ||
            !TryGetNames(assignmentTarget, out var variableNames) ||
            !TryGetExpressions(assignmentValue, OutputValueId, out var values) ||
            variableNames.IsDefaultOrEmpty ||
            variableNames.Length != values.Length ||
            variableNames.Any(string.IsNullOrWhiteSpace))
        {
            error = "A generic assignment requires aligned variable names and typed value expressions.";
            return false;
        }

        var targetPositions = GetCollectionPositions(assignmentTarget, "name", variableNames.Length);
        var valuePositions = GetCollectionPositions(assignmentValue, OutputValueId, values.Length);
        for (var index = 0; index < variableNames.Length; index++)
        {
            events.Add(new RequirementEvent(
                Math.Min(targetPositions[index], valuePositions[index]),
                eventOrder++,
                new AssignmentRequirement(variableNames[index], values[index])));
        }

        return true;
    }

    /// <summary>
    /// Projects the output a request names in words — "print Hello World", "outputs Done" — onto one output
    /// requirement. A typed output requirement is projected first, and a family that reports something itself
    /// has already declared an output, so this only fills the gap a captured value would otherwise leave.
    /// </summary>
    internal static bool TryProjectCapturedOutput(
        ImmutableArray<SequenceSemanticFact> facts,
        ImmutableArray<ProgramRequirement>.Builder declarations,
        ImmutableArray<RequirementEvent>.Builder events,
        ref int eventOrder)
    {
        // Anything else the request states keeps its own path: a declared loop, an arithmetic expression, or a
        // typed output is not something a captured value can stand in for.
        if (facts.Any(fact => fact.Id == OutputFactId) ||
            facts.Any(fact => fact.Id.StartsWith(ExpressionOutputFactPrefix, StringComparison.Ordinal)) ||
            facts.Any(fact => fact.Id.StartsWith("program.", StringComparison.Ordinal) &&
                !IsOutputCue(fact.Id)) ||
            declarations.Any(requirement => requirement is OutputRequirement) ||
            events.Any(item => item.Requirement is OutputRequirement))
        {
            return true;
        }

        var captured = facts.FirstOrDefault(fact =>
            fact.Id == CapturedOutputFactId &&
            fact.Values.TryGetValue(CapturedOutputValueId, out var value) &&
            !string.IsNullOrWhiteSpace(value));
        if (captured is null)
        {
            return true;
        }

        // A captured output is reported after everything the request states first.
        events.Add(new RequirementEvent(
            int.MaxValue,
            eventOrder++,
            new OutputRequirement(new SemanticTextExpression(captured.Values[CapturedOutputValueId]))));
        return true;
    }

    /// <summary>Whether a program fact is one of the cues a captured output is read through.</summary>
    private static bool IsOutputCue(string factId) =>
        factId is "program.output" or "program.output.start" ||
        factId.StartsWith("program.assignment", StringComparison.Ordinal);

    internal static bool TryProjectOutputs(
        ImmutableArray<SequenceSemanticFact> facts,
        ImmutableArray<RequirementEvent>.Builder events,
        ref int eventOrder,
        out int? branchSeparatorPosition,
        out string? error)
    {
        error = null;
        branchSeparatorPosition = null;
        var outputFact = facts.FirstOrDefault(fact => fact.Id == OutputFactId);
        if (outputFact is null)
        {
            return true;
        }

        if (!TryGetExpressions(outputFact, OutputValueId, out var outputValues))
        {
            if (outputFact.Values.ContainsKey(OutputValueId) ||
                outputFact.Collections.ContainsKey(OutputValueId))
            {
                error = "A generic output requirement requires typed value expressions.";
                return false;
            }

            outputValues = ImmutableArray<SemanticExpression>.Empty;
        }

        if (!outputValues.IsDefaultOrEmpty)
        {
            var outputPositions = GetCollectionPositions(outputFact, OutputValueId, outputValues.Length);
            for (var index = 0; index < outputValues.Length; index++)
            {
                events.Add(new RequirementEvent(
                    outputPositions[index],
                    eventOrder++,
                    new OutputRequirement(outputValues[index])));
            }
        }

        if (outputFact.Values.ContainsKey(BranchSeparatorValueId) &&
            outputFact.ValuePositions is not null &&
            outputFact.ValuePositions.TryGetValue(BranchSeparatorValueId, out var separatorPosition))
        {
            branchSeparatorPosition = separatorPosition;
        }

        return true;
    }
}
