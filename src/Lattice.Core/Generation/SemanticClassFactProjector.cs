using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class SemanticClassFactProjector
{
    private const string ClassFactId = "program.requirement.class";
    private const string ClassIdentityValueId = "name";
    private const string ClassInstanceValueId = "instance";
    private const string ClassFieldFactId = "program.requirement.class.field";
    private const string ClassFieldNameValueId = "field";
    private const string ClassFieldInitialValueId = "initial";
    private const string DefaultInstanceName = "self";

    /// <summary>
    /// Projects a declared class from request facts: the identity the request names, the fields it
    /// declares with what they start from, and the methods with their parameters, in-place updates,
    /// guards, and returned values. Method bodies keep request order: guards first, then updates, then
    /// the value the method returns.
    /// </summary>
    internal static bool TryProjectClasses(
        ImmutableArray<SequenceSemanticFact> facts,
        ImmutableArray<ProgramRequirement>.Builder declarations,
        out string? error)
    {
        error = null;
        var classFacts = facts.Where(fact => fact.Id == ClassFactId).ToArray();
        if (classFacts.Length == 0)
        {
            return true;
        }

        if (classFacts.Length > 1)
        {
            error = "A generic program declares one class per request.";
            return false;
        }

        var classFact = classFacts[0];
        if (!SemanticFactValueReader.TryGetCollection(classFact, ClassIdentityValueId, out var identities) ||
            identities.Length != 1 ||
            !ClassNameDeriver.TryDeriveClassName(identities[0], out var className))
        {
            error = "A generic class declaration requires an identity the request names.";
            return false;
        }

        // The instance a body refers to is declared by the request when it says so, and otherwise takes
        // the neutral default the model documents.
        var instanceName = DefaultInstanceName;
        if (SemanticFactValueReader.TryGetCollection(classFact, ClassInstanceValueId, out var declaredInstances) &&
            declaredInstances.Length == 1 &&
            !string.IsNullOrWhiteSpace(declaredInstances[0]))
        {
            instanceName = declaredInstances[0];
        }

        var fields = ImmutableArray<ClassField>.Empty;
        var fieldFact = facts.FirstOrDefault(fact => fact.Id == ClassFieldFactId);
        if (fieldFact is not null)
        {
            if (!SemanticFactValueReader.TryGetCollection(fieldFact, ClassFieldNameValueId, out var fieldNames) ||
                fieldNames.IsDefaultOrEmpty ||
                !SemanticFactEntryReader.TryGetOptionalCollection(fieldFact, ClassFieldInitialValueId, out var initialTexts) ||
                (!initialTexts.IsDefaultOrEmpty && initialTexts.Length != fieldNames.Length))
            {
                error = "A generic class field requires one initial value per declared field.";
                return false;
            }

            var fieldBuilder = ImmutableArray.CreateBuilder<ClassField>(fieldNames.Length);
            for (var index = 0; index < fieldNames.Length; index++)
            {
                // A field the request gives no starting value for starts from the value the constructor
                // receives for it, so the two names stay one value.
                if (initialTexts.IsDefaultOrEmpty)
                {
                    fieldBuilder.Add(new ClassField(fieldNames[index], new SemanticNameExpression(fieldNames[index])));
                    continue;
                }

                if (!SemanticFactValueTextReader.TryReadInitialValue(initialTexts[index], out var initialValue))
                {
                    error = $"A generic class field '{fieldNames[index]}' starts from a value the request does not describe.";
                    return false;
                }

                fieldBuilder.Add(new ClassField(fieldNames[index], initialValue));
            }

            fields = fieldBuilder.ToImmutable();
        }

        if (!SemanticClassMethodBodyProjector.TryReadMethods(
                facts,
                instanceName,
                fields,
                out var methods,
                out error))
        {
            return false;
        }

        if (fields.IsDefaultOrEmpty && methods.IsDefaultOrEmpty)
        {
            error = "A generic class declaration requires at least one field or method.";
            return false;
        }

        declarations.Add(new ClassRequirement(className, fields, methods)
        {
            InstanceName = instanceName
        });
        return true;
    }
}
