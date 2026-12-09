using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Finds the sequence-knowledge modules embedded in this assembly and merges them into one document.</summary>
internal static class EmbeddedSequenceKnowledgeReader
{
    private const int MaximumInputRules = 4096;
    private const int MaximumValidations = 4096;
    private const string ResourcePrefix = "Lattice.Core.SequenceKnowledge.";

    internal static bool TryRead(
        out SequenceKnowledgeBase? knowledge,
        out string? error)
    {
        knowledge = null;
        error = null;

        var assembly = typeof(EmbeddedSequenceKnowledgeReader).Assembly;
        var resources = assembly.GetManifestResourceNames()
            .Where(name =>
                name.StartsWith(ResourcePrefix, StringComparison.Ordinal) &&
                (name.EndsWith(".json", StringComparison.Ordinal) || name.EndsWith(".toon", StringComparison.Ordinal)))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        if (resources.Length == 0)
        {
            error = "No embedded sequence knowledge modules were found.";
            return false;
        }

        var inputRules = ImmutableArray.CreateBuilder<SequenceInputFactRule>();
        var validations = ImmutableArray.CreateBuilder<SequenceInputFactValidation>();
        var inputRuleIdentifiers = new HashSet<string>(StringComparer.Ordinal);
        var validationIdentifiers = new HashSet<string>(StringComparer.Ordinal);

        foreach (var resource in resources)
        {
            using var stream = assembly.GetManifestResourceStream(resource);
            if (stream is null)
            {
                error = $"The embedded sequence knowledge module '{resource}' is missing.";
                return false;
            }

            using var reader = new StreamReader(stream);
            if (!SequenceKnowledgeBaseLoader.TryLoad(reader.ReadToEnd(), out var module, out error) || module is null)
            {
                return false;
            }

            foreach (var inputRule in module.InputRules.IsDefault
                ? ImmutableArray<SequenceInputFactRule>.Empty
                : module.InputRules)
            {
                if (!inputRuleIdentifiers.Add(inputRule.Id))
                {
                    error = $"More than one sequence knowledge module declares input rule '{inputRule.Id}'.";
                    return false;
                }

                inputRules.Add(inputRule);
                if (inputRules.Count > MaximumInputRules)
                {
                    error = "The combined sequence knowledge modules contain too many input fact rules.";
                    return false;
                }
            }

            foreach (var validation in module.Validations.IsDefault
                ? ImmutableArray<SequenceInputFactValidation>.Empty
                : module.Validations)
            {
                if (!validationIdentifiers.Add(validation.Id))
                {
                    error = $"More than one sequence knowledge module declares input validation '{validation.Id}'.";
                    return false;
                }

                validations.Add(validation);
                if (validations.Count > MaximumValidations)
                {
                    error = "The combined sequence knowledge modules contain too many input validations.";
                    return false;
                }
            }
        }

        knowledge = new SequenceKnowledgeBase(
            inputRules.ToImmutable(),
            validations.ToImmutable());
        return true;
    }
}
