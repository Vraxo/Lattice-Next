using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects declared imports and API-call statements onto requirement events.
/// </summary>
internal static class SemanticImportApiFactProjector
{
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
}
