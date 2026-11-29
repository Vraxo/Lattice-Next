using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class SemanticScalarFactProjector
{
    private static readonly char[] LabelTrimCharacters = [',', '.', ';', ':', ' '];

    private const string SignClassificationFactId = "program.classification.sign";
    private const string SignPositiveLabelValueId = "positive";
    private const string SignNegativeLabelValueId = "negative";
    private const string SignZeroLabelValueId = "zero";
    private const string NumberDeclarationFactId = "program.declaration.numbers";
    private const string NumberDeclarationCountValueId = "count";
    private const string NumberDeclarationSumValueId = "sum";
    /// <summary>
    /// Projects a request that asks for numbered variables and then combines them: "stores two numbers in
    /// variables, adds them, and prints the result". The request supplies the count and the name of the sum;
    /// the values and the ordinal names come from the pack's declared example data, because the request names
    /// neither.
    /// </summary>
    internal static bool TryProjectNumberDeclarations(
        ImmutableArray<SequenceSemanticFact> facts,
        GenerationExampleData? exampleData,
        ImmutableArray<ProgramRequirement>.Builder declarations,
        out string? error)
    {
        error = null;
        var fact = facts.FirstOrDefault(candidate => candidate.Id == NumberDeclarationFactId);
        if (fact is null)
        {
            return true;
        }

        if (!fact.Values.TryGetValue(NumberDeclarationCountValueId, out var countText) ||
            !TryParseQuantity(countText, out var count) ||
            count < 1)
        {
            error = "A number declaration requires a quantity.";
            return false;
        }

        if (exampleData is null ||
            exampleData.NumberVariableValues.Length < count ||
            exampleData.Ordinals.Length < count)
        {
            error = "A number declaration needs declared example values and ordinal names.";
            return false;
        }

        var names = ImmutableArray.CreateBuilder<string>(count);
        for (var index = 0; index < count; index++)
        {
            names.Add($"{exampleData.Ordinals[index]}_{exampleData.NumberItemName}");
            declarations.Add(new AssignmentRequirement(
                names[index],
                new SemanticNumberExpression(exampleData.NumberVariableValues[index])));
        }

        if (!fact.Values.TryGetValue(NumberDeclarationSumValueId, out var sumName) ||
            string.IsNullOrWhiteSpace(sumName))
        {
            return true;
        }

        SemanticExpression sum = new SemanticNameExpression(names[0]);
        for (var index = 1; index < names.Count; index++)
        {
            sum = new SemanticBinaryExpression(
                SemanticExpressionOperator.Add,
                sum,
                new SemanticNameExpression(names[index]));
        }

        declarations.Add(new AssignmentRequirement(sumName, sum));
        return true;
    }

    /// <summary>
    /// Projects a request that classifies a value by its sign: "reports whether an integer is positive,
    /// negative, or zero". The three labels come from the request and the value and the variable name come
    /// from the pack's declared example data, because the request names neither.
    /// </summary>
    internal static bool TryProjectSignClassifications(
        ImmutableArray<SequenceSemanticFact> facts,
        GenerationExampleData? exampleData,
        ImmutableArray<ProgramRequirement>.Builder declarations,
        out string? error)
    {
        error = null;
        var fact = facts.FirstOrDefault(candidate => candidate.Id == SignClassificationFactId);
        if (fact is null)
        {
            return true;
        }

        if (!TryGetLabel(fact, SignPositiveLabelValueId, out var positive) ||
            !TryGetLabel(fact, SignNegativeLabelValueId, out var negative) ||
            !TryGetLabel(fact, SignZeroLabelValueId, out var zero))
        {
            error = "A sign classification requires one label per branch.";
            return false;
        }

        if (exampleData is null || string.IsNullOrWhiteSpace(exampleData.IntegerValue))
        {
            error = "A sign classification needs a declared example integer.";
            return false;
        }

        var value = exampleData.IntegerValue.Trim();
        SemanticExpression literal = value.StartsWith('-') && value.Length > 1
            ? new SemanticUnaryExpression(
                SemanticExpressionOperator.Negative,
                new SemanticNumberExpression(value[1..]))
            : new SemanticNumberExpression(value);

        declarations.Add(new SignClassificationRequirement(
            exampleData.NumberItemName,
            literal,
            positive,
            negative,
            zero));
        return true;
    }

    private static bool TryGetLabel(SequenceSemanticFact fact, string valueId, out string label)
    {
        label = string.Empty;
        if (!fact.Values.TryGetValue(valueId, out var text) || string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        // The request separates its labels with commas and the word "or", so a captured label is the
        // word between those separators.
        label = text.Trim().Trim(LabelTrimCharacters);
        return label.Length > 0;
    }

    private static bool TryParseQuantity(string? text, out int quantity)
    {
        quantity = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (int.TryParse(text, out var numeric) && numeric > 0)
        {
            quantity = numeric;
            return true;
        }

        quantity = text.Trim().ToLowerInvariant() switch
        {
            "one" => 1,
            "two" => 2,
            "three" => 3,
            "four" => 4,
            "five" => 5,
            "six" => 6,
            "seven" => 7,
            "eight" => 8,
            "nine" => 9,
            "ten" => 10,
            _ => 0
        };
        return quantity > 0;
    }
}
