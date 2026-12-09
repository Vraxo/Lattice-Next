using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactEntryReader;
using static Lattice.Core.Generation.SemanticFactValueReader;
using static Lattice.Core.Generation.SemanticFactValueTextReader;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects a declared class from request facts: the identity the request names, the fields it
/// declares with what they start from, and the methods with their parameters, in-place updates,
/// guards, and returned values. Method bodies keep request order: guards first, then updates, then
/// the value the method returns.
/// </summary>
internal static class SemanticClassMethodBodyProjector
{
    private const string ClassMethodFactId = "program.requirement.class.method";
    private const string ClassMethodNameValueId = "method";
    private const string ClassMethodParameterValueId = "parameter";
    private const string ClassMethodResultValueId = "result";
    private const string ClassMethodGuardFactId = "program.requirement.class.method.guard";
    private const string ClassMethodUpdateFactId = "program.requirement.class.method.update";
    private const string ClassMethodResultFactId = "program.requirement.class.method.result";
    private const string ClassFieldNameValueId = "field";
    private const string GuardLeftValueId = "left";
    private const string GuardRightValueId = "right";
    private const string GuardOperatorValueId = "operator";
    private const string NoResultMarker = "none";

    /// <summary>Projects the methods a class fact declares, keeping request order inside every body.</summary>
    internal static bool TryReadMethods(
        ImmutableArray<SequenceSemanticFact> facts,
        string instanceName,
        ImmutableArray<ClassField> fields,
        out ImmutableArray<MethodRequirement> methods,
        out string? error)
    {
        methods = ImmutableArray<MethodRequirement>.Empty;
        error = null;
        var methodFact = facts.FirstOrDefault(fact => fact.Id == ClassMethodFactId);
        if (methodFact is null)
        {
            return true;
        }

        if (!TryGetCollection(methodFact, ClassMethodNameValueId, out var methodNames) ||
            methodNames.IsDefaultOrEmpty ||
            !TryGetOptionalCollection(methodFact, ClassMethodParameterValueId, out var parameterLists) ||
            (!parameterLists.IsDefaultOrEmpty && parameterLists.Length != methodNames.Length) ||
            !TryGetOptionalCollection(methodFact, ClassMethodResultValueId, out var resultKinds) ||
            (!resultKinds.IsDefaultOrEmpty && resultKinds.Length != methodNames.Length))
        {
            error = "A generic class method requires aligned names, parameters, and declared result kinds.";
            return false;
        }

        var guards = facts.FirstOrDefault(fact => fact.Id == ClassMethodGuardFactId);
        var updates = facts.FirstOrDefault(fact => fact.Id == ClassMethodUpdateFactId);
        var results = facts.FirstOrDefault(fact => fact.Id == ClassMethodResultFactId);
        var methodBuilder = ImmutableArray.CreateBuilder<MethodRequirement>(methodNames.Length);
        for (var index = 0; index < methodNames.Length; index++)
        {
            var methodName = methodNames[index];
            var parameters = parameterLists.IsDefaultOrEmpty
                ? ImmutableArray<FunctionParameter>.Empty
                : SplitParameters(parameterLists[index]);
            if (!TryReadReturnKind(resultKinds, index, methodName, out var returnKind, out error))
            {
                return false;
            }

            var body = ImmutableArray.CreateBuilder<ProgramRequirement>();
            if (!TryAddMethodGuards(
                    guards,
                    methodName,
                    parameters,
                    fields,
                    instanceName,
                    body,
                    out error) ||
                !TryAddMethodUpdates(
                    updates,
                    methodName,
                    parameters,
                    fields,
                    instanceName,
                    body,
                    out error) ||
                !TryAddMethodResults(results, methodName, parameters, fields, instanceName, body, out error))
            {
                return false;
            }

            if (body.Count == 0)
            {
                error = $"A generic class method '{methodName}' requires at least one body requirement.";
                return false;
            }

            methodBuilder.Add(new MethodRequirement(methodName, parameters, returnKind, body.ToImmutable()));
        }

        methods = methodBuilder.ToImmutable();
        return true;
    }

    private static bool TryReadReturnKind(
        ImmutableArray<string> resultKinds,
        int index,
        string methodName,
        out SemanticValueKind? returnKind,
        out string? error)
    {
        returnKind = null;
        error = null;
        if (resultKinds.IsDefaultOrEmpty ||
            string.Equals(resultKinds[index], NoResultMarker, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!Enum.TryParse<SemanticValueKind>(resultKinds[index], ignoreCase: false, out var declaredKind) ||
            !Enum.IsDefined(declaredKind))
        {
            error = $"A generic class method '{methodName}' declares a result kind the model does not know.";
            return false;
        }

        returnKind = declaredKind;
        return true;
    }

    private static bool TryAddMethodGuards(
        SequenceSemanticFact? guardFact,
        string methodName,
        ImmutableArray<FunctionParameter> parameters,
        ImmutableArray<ClassField> fields,
        string instanceName,
        ImmutableArray<ProgramRequirement>.Builder body,
        out string? error)
    {
        error = null;
        if (!TryReadScopedEntries(
                guardFact,
                methodName,
                [GuardLeftValueId, GuardRightValueId, GuardOperatorValueId, GuardValueId],
                out var entries,
                out error))
        {
            return false;
        }

        foreach (var entry in entries)
        {
            if (!TryReadOperand(entry[0], parameters, fields, instanceName, out var left) ||
                !TryReadOperand(entry[1], parameters, fields, instanceName, out var right) ||
                !SemanticComparisonOperatorReader.TryReadOperator(entry[2], out var comparison) ||
                !TryReadOperand(entry[3], parameters, fields, instanceName, out var returnedValue))
            {
                error = $"A generic class method '{methodName}' guards an update with a comparison the model cannot express.";
                return false;
            }

            body.Add(new ConditionalChainRequirement(
                [new ConditionalBranch(new SemanticBinaryExpression(comparison, left, right), [new ReturnRequirement(returnedValue)])],
                ImmutableArray<ProgramRequirement>.Empty));
        }

        return true;
    }

    private static bool TryAddMethodUpdates(
        SequenceSemanticFact? updateFact,
        string methodName,
        ImmutableArray<FunctionParameter> parameters,
        ImmutableArray<ClassField> fields,
        string instanceName,
        ImmutableArray<ProgramRequirement>.Builder body,
        out string? error)
    {
        error = null;
        if (!TryReadScopedEntries(
                updateFact,
                methodName,
                [ClassFieldNameValueId, GuardOperatorValueId, GuardValueId],
                out var entries,
                out error))
        {
            return false;
        }

        foreach (var entry in entries)
        {
            if (!fields.Any(field => string.Equals(field.Name, entry[0], StringComparison.Ordinal)) ||
                !SemanticComparisonOperatorReader.TryReadUpdateOperator(entry[1], out var updateOperator) ||
                !TryReadOperand(entry[2], parameters, fields, instanceName, out var updatedBy))
            {
                error = $"A generic class method '{methodName}' updates a value the model cannot express.";
                return false;
            }

            body.Add(new AugmentedAssignmentRequirement(
                new SemanticMemberAccessExpression(new SemanticNameExpression(instanceName), entry[0]),
                updateOperator,
                updatedBy));
        }

        return true;
    }

    private static bool TryAddMethodResults(
        SequenceSemanticFact? resultFact,
        string methodName,
        ImmutableArray<FunctionParameter> parameters,
        ImmutableArray<ClassField> fields,
        string instanceName,
        ImmutableArray<ProgramRequirement>.Builder body,
        out string? error)
    {
        error = null;
        if (!TryReadScopedEntries(resultFact, methodName, [GuardValueId], out var entries, out error))
        {
            return false;
        }

        foreach (var entry in entries)
        {
            if (!TryReadOperand(entry[0], parameters, fields, instanceName, out var returnedValue))
            {
                error = $"A generic class method '{methodName}' returns a value the model cannot express.";
                return false;
            }

            body.Add(new ReturnRequirement(returnedValue));
        }

        return true;
    }

    private static ImmutableArray<FunctionParameter> SplitParameters(string parameterList) =>
        string.IsNullOrWhiteSpace(parameterList)
            ? ImmutableArray<FunctionParameter>.Empty
            : parameterList
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(name => new FunctionParameter(name, null))
                .ToImmutableArray();
}
