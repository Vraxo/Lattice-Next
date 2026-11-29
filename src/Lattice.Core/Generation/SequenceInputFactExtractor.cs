using System.Collections.Immutable;
using System.Globalization;
using Lattice.Core.Language;

namespace Lattice.Core.Generation;

public static class SequenceInputFactExtractor
{
    private const int MaximumInputLength = 65_536;

    public static bool TryExtract(
        SequenceKnowledgeBase knowledge,
        string input,
        out ImmutableArray<SequenceSemanticFact> facts,
        out string? error) =>
        TryExtractCore(knowledge, input, GenerationLanguagePackSelector.Select, out facts, out error);

    public static bool TryExtract(
        SequenceKnowledgeBase knowledge,
        string input,
        GenerationLanguagePack? languagePack,
        out ImmutableArray<SequenceSemanticFact> facts,
        out string? error) =>
        TryExtractCore(knowledge, input, _ => languagePack, out facts, out error);

    public static bool TryExtractProgram(
        SequenceKnowledgeBase knowledge,
        string input,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        if (!TryExtract(knowledge, input, out var facts, out error))
        {
            return false;
        }

        return SemanticProgramFactMapper.TryCreate(facts, out program, out error);
    }

    private static bool TryExtractCore(
        SequenceKnowledgeBase knowledge,
        string input,
        Func<ImmutableArray<SequenceSemanticFact>, GenerationLanguagePack?> resolveLanguagePack,
        out ImmutableArray<SequenceSemanticFact> facts,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(knowledge);
        facts = ImmutableArray<SequenceSemanticFact>.Empty;
        error = null;

        if (string.IsNullOrWhiteSpace(input) || input.Length > MaximumInputLength)
        {
            error = "A non-empty input within the supported length limit is required.";
            return false;
        }

        if (knowledge.InputRules.IsDefaultOrEmpty)
        {
            error = "The knowledge base contains no semantic input rules.";
            return false;
        }

        var tokens = EnglishLexer.Tokenize(input);
        var accumulator = new SequenceInputFactAccumulator();
        var expressionMaterializer = new SequenceSemanticExpressionMaterializer();
        var matchedAnyRule = false;

        foreach (var rule in knowledge.InputRules)
        {
            if (rule is null ||
                string.IsNullOrWhiteSpace(rule.Id) ||
                string.IsNullOrWhiteSpace(rule.FactId) ||
                rule.MatchTokens.IsDefaultOrEmpty)
            {
                continue;
            }

            var matchPositions = SequenceInputTokenMatcher.FindRuleMatches(tokens, rule);
            if (matchPositions.Count == 0)
            {
                continue;
            }

            matchedAnyRule = true;
            if (!TryApplyRule(input, tokens, rule, matchPositions, accumulator, expressionMaterializer, out error))
            {
                return false;
            }
        }

        if (!matchedAnyRule)
        {
            error = "No semantic input rule matched the supplied text.";
            return false;
        }

        var extractedFacts = accumulator.BuildFacts(input, tokens);
        var languagePack = resolveLanguagePack(extractedFacts);
        if (!expressionMaterializer.TryMaterialize(
                extractedFacts,
                languagePack,
                out var materializedFacts,
                out error) ||
            !SequenceInputFactValidator.TryValidate(
                knowledge.Validations, materializedFacts, languagePack, out error))
        {
            return false;
        }

        facts = materializedFacts;
        return true;
    }

    private static bool TryApplyRule(
        string input,
        ImmutableArray<EnglishToken> tokens,
        SequenceInputFactRule rule,
        List<int> matchPositions,
        SequenceInputFactAccumulator accumulator,
        SequenceSemanticExpressionMaterializer expressionMaterializer,
        out string? error)
    {
        error = null;

        if (rule.ValueId is not null && rule.SemanticExpressionKind is { } ruleExpressionKind &&
            !expressionMaterializer.TryRegister(
                rule.FactId,
                rule.ValueId,
                ruleExpressionKind,
                rule.RepeatMatches,
                isOptional: false,
                out error))
        {
            return false;
        }

        if (rule.ValueId is null && rule.Captures.IsDefaultOrEmpty)
        {
            accumulator.EnsureFact(rule.FactId);
        }

        if (rule.ValueId is not null &&
            !TryApplyRuleValue(input, tokens, rule, matchPositions, accumulator, out error))
        {
            return false;
        }

        if (rule.Captures.IsDefaultOrEmpty)
        {
            return true;
        }

        foreach (var captureMatch in matchPositions)
        {
            foreach (var capture in rule.Captures)
            {
                if (!TryApplyRuleCapture(
                        input,
                        tokens,
                        rule,
                        capture,
                        captureMatch,
                        accumulator,
                        expressionMaterializer,
                        out error))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool TryApplyRuleValue(
        string input,
        ImmutableArray<EnglishToken> tokens,
        SequenceInputFactRule rule,
        List<int> matchPositions,
        SequenceInputFactAccumulator accumulator,
        out string? error)
    {
        error = null;
        var valueMatches = rule.RepeatMatches
            ? matchPositions
            : new List<int> { matchPositions[0] };

        foreach (var valueMatch in valueMatches)
        {
            var capturedValue = rule.LiteralValue;
            if (capturedValue is null &&
                !SequenceInputTokenMatcher.TryCaptureValue(
                    input,
                    tokens,
                    valueMatch,
                    ImmutableArray<string>.Empty,
                    ImmutableArray<ImmutableArray<string>>.Empty,
                    ImmutableArray<string>.Empty,
                    ImmutableArray<ImmutableArray<string>>.Empty,
                    ImmutableArray<string>.Empty,
                    string.Empty,
                    preserveRawValue: false,
                    out capturedValue))
            {
                continue;
            }

            if (capturedValue is null)
            {
                continue;
            }

            var isRepeatedExpression = rule.RepeatMatches && rule.SemanticExpressionKind is not null;
            bool added;
            if (isRepeatedExpression)
            {
                accumulator.EnsureFact(rule.FactId);
                added = accumulator.TryAppendCollection(
                    rule.FactId, rule.ValueId!, [capturedValue], out error);
            }
            else
            {
                added = accumulator.TryAddValue(
                    rule.FactId,
                    rule.ValueId!,
                    capturedValue,
                    rule.MatchTokens.Length,
                    out error);
            }

            if (!added)
            {
                return false;
            }

            accumulator.RegisterCapturedValuePosition(
                rule.FactId,
                rule.ValueId!,
                valueMatch,
                0,
                capturedValue,
                isRepeatedExpression);
        }

        return true;
    }

    private static bool TryApplyRuleCapture(
        string input,
        ImmutableArray<EnglishToken> tokens,
        SequenceInputFactRule rule,
        SequenceInputFactCapture capture,
        int captureMatchToken,
        SequenceInputFactAccumulator accumulator,
        SequenceSemanticExpressionMaterializer expressionMaterializer,
        out string? error)
    {
        error = null;

        if (capture.SemanticExpressionKind is { } captureExpressionKind &&
            !expressionMaterializer.TryRegister(
                capture.FactId,
                capture.ValueId,
                captureExpressionKind,
                rule.RepeatMatches || capture.CollectionDelimiter is not null ||
                    !capture.CollectionDelimiters.IsDefaultOrEmpty,
                capture.OptionalExpression,
                out error))
        {
            return false;
        }

        var capturedValue = capture.LiteralValue;
        if (capturedValue is null &&
            !SequenceInputTokenMatcher.TryCaptureValue(
                input,
                tokens,
                captureMatchToken,
                capture.StartAfterTokens,
                capture.StartAfterSequences,
                capture.StopBeforeTokens,
                capture.StopBeforeSequences,
                capture.TrimPrefixTokens,
                capture.TrimSuffixCharacters,
                capture.PreserveRawValue,
                out capturedValue))
        {
            return true;
        }

        if (capture.SemanticCollectionFormat is { } semanticCollectionFormat)
        {
            if (!SemanticCollectionInputParser.TryParse(
                capturedValue,
                semanticCollectionFormat,
                out var semanticCollection))
            {
                error = $"Input rule '{rule.Id}' could not parse a structured semantic collection.";
                return false;
            }

            accumulator.EnsureFact(capture.FactId);
            return accumulator.TryAddSemanticCollection(
                capture.FactId,
                capture.ValueId,
                semanticCollection!,
                rule.RepeatMatches,
                out error);
        }

        if (capture.NumericOffset != 0 &&
            !TryApplyNumericOffset(rule.Id, capture.NumericOffset, ref capturedValue, out error))
        {
            return false;
        }

        if (!SequenceInputCollectionParser.TryParseItems(
                rule.Id,
                capture,
                capturedValue,
                out var immutableItems,
                out error))
        {
            return false;
        }

        if (!immutableItems.IsDefaultOrEmpty)
        {
            accumulator.EnsureFact(capture.FactId);
            var added = rule.RepeatMatches
                ? accumulator.TryAppendCollection(capture.FactId, capture.ValueId, immutableItems, out error)
                : accumulator.TryAddCollection(capture.FactId, capture.ValueId, immutableItems, out error);
            if (!added)
            {
                return false;
            }

            for (var itemIndex = 0; itemIndex < immutableItems.Length; itemIndex++)
            {
                accumulator.RegisterCapturedValuePosition(
                    capture.FactId,
                    capture.ValueId,
                    captureMatchToken,
                    itemIndex,
                    immutableItems[itemIndex],
                    rule.RepeatMatches);
            }

            return true;
        }

        if (rule.RepeatMatches)
        {
            accumulator.EnsureFact(capture.FactId);
            if (!accumulator.TryAppendCollection(
                capture.FactId,
                capture.ValueId,
                [capturedValue],
                out error))
            {
                return false;
            }

            accumulator.RegisterCapturedValuePosition(
                capture.FactId,
                capture.ValueId,
                captureMatchToken,
                0,
                capturedValue,
                repeated: true);
            return true;
        }

        var specificity = rule.MatchTokens.Length +
            (capture.StartAfterTokens.IsDefaultOrEmpty ? 0 : capture.StartAfterTokens.Length);
        if (!accumulator.TryAddValue(capture.FactId, capture.ValueId, capturedValue, specificity, out error))
        {
            return false;
        }

        accumulator.RegisterCapturedValuePosition(
            capture.FactId,
            capture.ValueId,
            captureMatchToken,
            0,
            capturedValue,
            repeated: false);
        return true;
    }

    private static bool TryApplyNumericOffset(
        string ruleId,
        int numericOffset,
        ref string capturedValue,
        out string? error)
    {
        error = null;
        if (!int.TryParse(capturedValue, NumberStyles.None, CultureInfo.InvariantCulture, out var numericValue))
        {
            error = $"Input rule '{ruleId}' applied a numeric offset to a non-integer value.";
            return false;
        }

        try
        {
            capturedValue = checked(numericValue + numericOffset)
                .ToString(CultureInfo.InvariantCulture);
            return true;
        }
        catch (OverflowException)
        {
            error = $"Input rule '{ruleId}' produced an integer outside the supported range.";
            return false;
        }
    }
}
