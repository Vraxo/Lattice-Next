using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Checks one pack's input-syntax section, including its operators, literals, and delimiters.</summary>
internal static class LanguagePackInputSyntaxRules
{
    internal static bool IsValidCollectionLiteralFormat(GenerationCollectionLiteralFormat format)
    {
        if (string.IsNullOrWhiteSpace(format.OpeningDelimiter) ||
            format.OpeningDelimiter.Length > 32 ||
            string.IsNullOrWhiteSpace(format.ClosingDelimiter) ||
            format.ClosingDelimiter.Length > 32 ||
            string.IsNullOrWhiteSpace(format.ItemSeparator) ||
            format.ItemSeparator.Length > 32 ||
            format.ItemFormats.IsDefaultOrEmpty ||
            format.ItemFormats.Length > 8)
        {
            return false;
        }

        var itemEncodings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var itemFormat in format.ItemFormats)
        {
            if (itemFormat is null ||
                itemFormat.Kind is not ("number" or "text") ||
                itemFormat.Encoding is not ("none" or "string-literal") ||
                (itemFormat.Kind == "number" && itemFormat.Encoding != "none") ||
                (itemFormat.Kind == "text" && itemFormat.Encoding != "string-literal") ||
                !itemEncodings.TryAdd(itemFormat.Kind, itemFormat.Encoding))
            {
                return false;
            }
        }

        return itemEncodings.ContainsKey("number") && itemEncodings.ContainsKey("text");
    }

    internal static bool IsValidInputSyntax(GenerationInputSyntax syntax)
    {
        if (string.IsNullOrEmpty(syntax.IdentifierStartCharacters) ||
            syntax.IdentifierStartCharacters.Length > 128 ||
            string.IsNullOrEmpty(syntax.IdentifierContinuationCharacters) ||
            syntax.IdentifierContinuationCharacters.Length > 128 ||
            syntax.IdentifierStartCharacters.Any(char.IsWhiteSpace) ||
            syntax.IdentifierContinuationCharacters.Any(char.IsWhiteSpace) ||
            syntax.IdentifierStartCharacters.Distinct().Count() != syntax.IdentifierStartCharacters.Length ||
            syntax.IdentifierContinuationCharacters.Distinct().Count() != syntax.IdentifierContinuationCharacters.Length ||
            syntax.IdentifierStartCharacters.Any(character => !syntax.IdentifierContinuationCharacters.Contains(character)) ||
            !LanguagePackFormatRules.IsValidNumberLiteralFormat(syntax.NumberLiteralFormat) ||
            (syntax.BooleanLiteralFormat is { } booleanFormat && !LanguagePackFormatRules.IsValidBooleanLiteralFormat(booleanFormat, syntax)) ||
            syntax.StringLiteralFormats.IsDefaultOrEmpty ||
            syntax.StringLiteralFormats.Length > 8 ||
            !LanguagePackFormatRules.IsValidFunctionCallFormat(syntax.FunctionCallFormat) ||
            (syntax.MemberAccessFormat is { } memberAccessFormat &&
                !LanguagePackFormatRules.IsValidMemberAccessFormat(memberAccessFormat, syntax)) ||
            (syntax.ApiReferenceFunctionName is { } apiName &&
                (apiName.Length > 64 || !InputSyntaxLexicalReader.IsIdentifier(apiName, syntax) ||
                 apiName == syntax.BooleanLiteralFormat?.TrueLiteral ||
                 apiName == syntax.BooleanLiteralFormat?.FalseLiteral ||
                 syntax.ExpressionOperators.Any(operation => operation.Token == apiName))) ||
            (syntax.ProgramArgumentFormat?.Format is { } programArgumentFormat &&
                (!programArgumentFormat.Contains("{0}", StringComparison.Ordinal) ||
                 programArgumentFormat.Length > 64)) ||
            syntax.GroupingDelimiters.IsDefault ||
            syntax.GroupingDelimiters.Length > 16 ||
            syntax.ExpressionOperators.IsDefaultOrEmpty ||
            syntax.ExpressionOperators.Length > 32 ||
            !IsValidExpressionOperators(syntax.ExpressionOperators) ||
            !LanguagePackFormatRules.IsValidExpressionGroupingDelimiter(syntax.ExpressionGroupingDelimiter))
        {
            return false;
        }

        if (syntax.BooleanLiteralFormat is { } booleanLiteralFormat &&
            syntax.ExpressionOperators.Any(operation =>
                operation.Token == booleanLiteralFormat.TrueLiteral ||
                operation.Token == booleanLiteralFormat.FalseLiteral))
        {
            return false;
        }

        var literalKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var format in syntax.StringLiteralFormats)
        {
            if (format is null ||
                string.IsNullOrEmpty(format.OpeningDelimiter) ||
                format.OpeningDelimiter.Length > 8 ||
                string.IsNullOrEmpty(format.ClosingDelimiter) ||
                format.ClosingDelimiter.Length > 8 ||
                string.IsNullOrEmpty(format.EscapePrefix) ||
                format.EscapePrefix.Length > 4 ||
                format.EscapeSequences.IsDefault ||
                format.EscapeSequences.Length > 32 ||
                !literalKeys.Add($"{format.OpeningDelimiter}\\0{format.ClosingDelimiter}"))
            {
                return false;
            }

            var escapeSequences = new HashSet<string>(StringComparer.Ordinal);
            if (format.EscapeSequences.Any(sequence =>
                    sequence is null ||
                    string.IsNullOrEmpty(sequence.Sequence) ||
                    sequence.Sequence.Length > 16 ||
                    sequence.Value is null ||
                    sequence.Value.Length > 16 ||
                    !sequence.Sequence.StartsWith(format.EscapePrefix, StringComparison.Ordinal) ||
                    sequence.Sequence.Length == format.EscapePrefix.Length ||
                    !escapeSequences.Add(sequence.Sequence)))
            {
                return false;
            }
        }

        var delimiterOpenings = new HashSet<string>(StringComparer.Ordinal)
        {
            syntax.FunctionCallFormat.OpeningDelimiter
        };
        var delimiterClosings = new HashSet<string>(StringComparer.Ordinal)
        {
            syntax.FunctionCallFormat.ClosingDelimiter
        };
        foreach (var delimiter in syntax.GroupingDelimiters)
        {
            if (delimiter is null ||
                string.IsNullOrEmpty(delimiter.OpeningDelimiter) ||
                delimiter.OpeningDelimiter.Length > 16 ||
                string.IsNullOrEmpty(delimiter.ClosingDelimiter) ||
                delimiter.ClosingDelimiter.Length > 16 ||
                delimiter.OpeningDelimiter == delimiter.ClosingDelimiter ||
                !delimiterOpenings.Add(delimiter.OpeningDelimiter) ||
                !delimiterClosings.Add(delimiter.ClosingDelimiter))
            {
                return false;
            }
        }

        var expressionGroupingDelimiter = syntax.ExpressionGroupingDelimiter!;
        var declaredDelimiters = syntax.GroupingDelimiters.Add(new GenerationDelimiterPair(
            syntax.FunctionCallFormat.OpeningDelimiter,
            syntax.FunctionCallFormat.ClosingDelimiter));
        if (declaredDelimiters.Any(delimiter =>
                delimiter != expressionGroupingDelimiter &&
                (delimiter.OpeningDelimiter == expressionGroupingDelimiter.OpeningDelimiter ||
                 delimiter.ClosingDelimiter == expressionGroupingDelimiter.ClosingDelimiter ||
                 delimiter.OpeningDelimiter == expressionGroupingDelimiter.ClosingDelimiter ||
                 delimiter.ClosingDelimiter == expressionGroupingDelimiter.OpeningDelimiter)))
        {
            return false;
        }

        if (syntax.SubscriptDelimiter is { } subscript &&
            (!LanguagePackFormatRules.IsValidExpressionGroupingDelimiter(subscript) || subscript == expressionGroupingDelimiter ||
             subscript.OpeningDelimiter == syntax.FunctionCallFormat.OpeningDelimiter ||
             subscript.ClosingDelimiter == syntax.FunctionCallFormat.ClosingDelimiter ||
             declaredDelimiters.Any(delimiter => delimiter != subscript &&
                 (delimiter.OpeningDelimiter == subscript.OpeningDelimiter ||
                  delimiter.ClosingDelimiter == subscript.ClosingDelimiter ||
                  delimiter.OpeningDelimiter == subscript.ClosingDelimiter ||
                  delimiter.ClosingDelimiter == subscript.OpeningDelimiter))))
        {
            return false;
        }

        if (syntax.ListLiteralDelimiter is { } list &&
            (!LanguagePackFormatRules.IsValidExpressionGroupingDelimiter(list) || list == expressionGroupingDelimiter ||
             list.OpeningDelimiter == syntax.FunctionCallFormat.OpeningDelimiter ||
             list.ClosingDelimiter == syntax.FunctionCallFormat.ClosingDelimiter ||
             declaredDelimiters.Any(delimiter => delimiter != list &&
                 (delimiter.OpeningDelimiter == list.OpeningDelimiter || delimiter.ClosingDelimiter == list.ClosingDelimiter ||
                  delimiter.OpeningDelimiter == list.ClosingDelimiter || delimiter.ClosingDelimiter == list.OpeningDelimiter)) ||
             (syntax.SubscriptDelimiter is { } index && index != list &&
                 (index.OpeningDelimiter == list.OpeningDelimiter || index.ClosingDelimiter == list.ClosingDelimiter ||
                  index.OpeningDelimiter == list.ClosingDelimiter || index.ClosingDelimiter == list.OpeningDelimiter))))
        {
            return false;
        }

        return true;
    }

    internal static bool IsValidExpressionOperators(
        ImmutableArray<GenerationInputExpressionOperatorFormat> operators)
    {
        var supportedKinds = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["add"] = "infix",
            ["subtract"] = "infix",
            ["multiply"] = "infix",
            ["divide"] = "infix",
            ["remainder"] = "infix",
            ["equal"] = "infix",
            ["notEqual"] = "infix",
            ["lessThan"] = "infix",
            ["lessThanOrEqual"] = "infix",
            ["greaterThan"] = "infix",
            ["greaterThanOrEqual"] = "infix",
            ["and"] = "infix",
            ["or"] = "infix",
            ["not"] = "prefix",
            ["positive"] = "prefix",
            ["negative"] = "prefix"
        };
        var uniqueKinds = new HashSet<string>(StringComparer.Ordinal);
        var uniqueTokens = new HashSet<string>(StringComparer.Ordinal);
        foreach (var format in operators)
        {
            if (format is null ||
                string.IsNullOrEmpty(format.Kind) ||
                string.IsNullOrEmpty(format.Fixity) ||
                !supportedKinds.TryGetValue(format.Kind, out var expectedFixity) ||
                format.Fixity != expectedFixity ||
                string.IsNullOrEmpty(format.Token) ||
                format.Token.Length > 8 ||
                format.Token.Any(char.IsWhiteSpace) ||
                format.Precedence is < 1 or > 100 ||
                !uniqueKinds.Add($"{format.Kind}:{format.Fixity}") ||
                !uniqueTokens.Add($"{format.Fixity}:{format.Token}"))
            {
                return false;
            }
        }

        return true;
    }
}
