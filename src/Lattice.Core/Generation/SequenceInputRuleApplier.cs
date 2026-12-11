using System.Collections.Immutable;
using System.Globalization;
using Lattice.Core.Language;

namespace Lattice.Core.Generation;

/// <summary>
/// Applies one matched input rule to the token stream: it captures values and captures, honours
/// repetition and numeric offsets, and records what it found in the accumulator. It does not decide
/// which rules run or how the result is validated.
/// </summary>
internal static class SequenceInputRuleApplier
{
    internal static bool TryApplyRule(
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
                if (!SequenceInputRuleCaptureApplier.TryApplyRuleCapture(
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

    internal static bool TryApplyRuleValue(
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
                !SequenceInputValueCapture.TryCaptureValue(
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
}
