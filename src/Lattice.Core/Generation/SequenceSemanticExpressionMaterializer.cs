using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal sealed class SequenceSemanticExpressionMaterializer
{
    private sealed record SemanticExpressionCapture(
        string Kind,
        bool IsCollection,
        bool IsOptional);

    private readonly Dictionary<(string FactId, string ValueId), SemanticExpressionCapture> _captures = new();

    public bool TryRegister(
        string factId,
        string valueId,
        string kind,
        bool isCollection,
        bool isOptional,
        out string? error)
    {
        error = null;
        if (kind is not ("arithmetic" or "boolean" or "value" or "text" or "functionCall" or "arguments" or "comparisonOperator"))
        {
            error = $"Semantic expression capture kind '{kind}' is unsupported.";
            return false;
        }

        if (kind == "comparisonOperator" && isCollection)
        {
            error = "A comparison-operator capture must be a single semantic value.";
            return false;
        }

        var key = (factId, valueId);
        var capture = new SemanticExpressionCapture(kind, isCollection, isOptional);
        if (_captures.TryGetValue(key, out var existing) && existing != capture)
        {
            error = $"Semantic input fact '{factId}.{valueId}' has conflicting expression capture metadata.";
            return false;
        }

        _captures[key] = capture;
        return true;
    }

    public bool TryMaterialize(
        ImmutableArray<SequenceSemanticFact> facts,
        GenerationLanguagePack? languagePack,
        out ImmutableArray<SequenceSemanticFact> materializedFacts,
        out string? error)
    {
        materializedFacts = ImmutableArray<SequenceSemanticFact>.Empty;
        error = null;
        if (_captures.Count == 0)
        {
            materializedFacts = facts;
            return true;
        }

        var output = ImmutableArray.CreateBuilder<SequenceSemanticFact>(facts.Length);
        foreach (var fact in facts)
        {
            var values = fact.Values.ToBuilder();
            var collections = fact.Collections.ToBuilder();
            var expressions = fact.Expressions.ToBuilder();
            var expressionCollections = fact.ExpressionCollections.ToBuilder();
            var comparisonOperators = fact.ComparisonOperators.ToBuilder();

            foreach (var pair in _captures.Where(pair => pair.Key.FactId == fact.Id))
            {
                var valueId = pair.Key.ValueId;
                var capture = pair.Value;
                if (capture.IsCollection)
                {
                    if (values.ContainsKey(valueId))
                    {
                        error = $"Semantic expression collection '{fact.Id}.{valueId}' was captured as a scalar value.";
                        return false;
                    }

                    if (!collections.TryGetValue(valueId, out var rawItems))
                    {
                        continue;
                    }

                    if (capture.Kind == "comparisonOperator")
                    {
                        error = $"Semantic comparison-operator collection '{fact.Id}.{valueId}' is unsupported.";
                        return false;
                    }

                    var parsedItems = ImmutableArray.CreateBuilder<SemanticExpression>(rawItems.Length);
                    var dropOptionalCollection = false;
                    foreach (var rawItem in rawItems)
                    {
                        if (!TryParseCapturedExpression(
                                capture, rawItem, languagePack, out var parsed, out error))
                        {
                            if (!capture.IsOptional)
                            {
                                error ??= $"Semantic expression collection '{fact.Id}.{valueId}' contains invalid syntax.";
                                return false;
                            }

                            dropOptionalCollection = true;
                            break;
                        }

                        parsedItems.Add(parsed!);
                    }

                    collections.Remove(valueId);
                    if (dropOptionalCollection)
                    {
                        error = null;
                        continue;
                    }

                    expressionCollections[valueId] = parsedItems.ToImmutable();
                    continue;
                }

                if (collections.ContainsKey(valueId))
                {
                    error = $"Semantic expression '{fact.Id}.{valueId}' was captured as a collection.";
                    return false;
                }

                if (!values.TryGetValue(valueId, out var rawValue))
                {
                    continue;
                }

                if (capture.Kind == "comparisonOperator")
                {
                    if (languagePack?.InputSyntax is not { } syntax ||
                        !SemanticExpressionParser.TryParseComparisonOperator(
                            rawValue, syntax, out var parsedOperator))
                    {
                        if (!capture.IsOptional)
                        {
                            error = $"Semantic input value '{fact.Id}.{valueId}' contains an unsupported comparison operator.";
                            return false;
                        }

                        values.Remove(valueId);
                        error = null;
                        continue;
                    }

                    comparisonOperators[valueId] = parsedOperator;
                }
                else
                {
                    if (!TryParseCapturedExpression(
                            capture, rawValue, languagePack, out var parsed, out error))
                    {
                        if (!capture.IsOptional)
                        {
                            error ??= $"Semantic expression '{fact.Id}.{valueId}' contains invalid syntax.";
                            return false;
                        }

                        values.Remove(valueId);
                        error = null;
                        continue;
                    }

                    expressions[valueId] = parsed!;
                }

                values.Remove(valueId);
            }

            output.Add(fact with
            {
                Values = values.ToImmutable(),
                Collections = collections.ToImmutable(),
                Expressions = expressions.ToImmutable(),
                ExpressionCollections = expressionCollections.ToImmutable(),
                ComparisonOperators = comparisonOperators.ToImmutable()
            });
        }

        materializedFacts = output.ToImmutable();
        return true;
    }

    private static bool TryParseCapturedExpression(
        SemanticExpressionCapture capture,
        string source,
        GenerationLanguagePack? languagePack,
        out SemanticExpression? expression,
        out string? error)
    {
        expression = null;
        error = null;
        if (languagePack?.InputSyntax is not { } inputSyntax)
        {
            error = $"No selected language pack provides syntax for semantic expression '{capture.Kind}'.";
            return false;
        }

        return SemanticExpressionParser.TryParse(
                capture.Kind, source, inputSyntax, out expression) &&
            SemanticExpressionAnalysis.IsValid(expression);
    }
}
