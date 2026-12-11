using System.Collections.Immutable;
using System.Globalization;
using Lattice.Core.Language;

namespace Lattice.Core.Generation;

/// <summary>
/// Turns one capture span into accumulated facts: capture extraction, structured semantic collections,
/// item collections, repetition, positional bookkeeping, and numeric offsets.
/// </summary>
internal static class SequenceInputRuleCaptureApplier
{
    internal static bool TryApplyRuleCapture(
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
            !SequenceInputValueCapture.TryCaptureValue(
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

    internal static bool TryApplyNumericOffset(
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
