using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace Lattice.Core.Generation;

internal static class SequenceInputCollectionParser
{
    public static bool TryParseItems(
        string ruleId,
        SequenceInputFactCapture capture,
        string capturedValue,
        out ImmutableArray<string> items,
        out string? error)
    {
        items = ImmutableArray<string>.Empty;
        error = null;

        var rawItems = !capture.CollectionDelimiters.IsDefaultOrEmpty
            ? SplitText(capturedValue, capture.CollectionDelimiters)
            : capture.CollectionDelimiter is { Length: > 0 } delimiter
                ? capturedValue.Split(
                    delimiter,
                    StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .ToImmutableArray()
                : ImmutableArray<string>.Empty;

        if (rawItems.IsDefaultOrEmpty)
        {
            return true;
        }

        if (capture.CollectionItemSeparator is { } itemSeparator)
        {
            rawItems = [string.Join(itemSeparator, rawItems)];
        }

        if (rawItems.IsDefaultOrEmpty)
        {
            error = $"Input rule '{ruleId}' produced an empty ordered collection.";
            return false;
        }

        var builder = ImmutableArray.CreateBuilder<string>(rawItems.Length);
        foreach (var rawItem in rawItems)
        {
            string itemValue;
            if (capture.CollectionFieldDelimiter is { Length: > 0 } fieldDelimiter)
            {
                var fields = SplitText(rawItem, ImmutableArray.Create(fieldDelimiter));
                if (fields.Length < 2 ||
                    (capture.CollectionFieldIndex is not null &&
                     capture.CollectionFieldIndex.Value >= fields.Length))
                {
                    error = $"Input rule '{ruleId}' produced a collection item with missing fields.";
                    return false;
                }

                if (capture.CollectionTemplate is { } template)
                {
                    if (fields.Length != 2)
                    {
                        error = $"Input rule '{ruleId}' produced an item with an unexpected number of fields.";
                        return false;
                    }

                    itemValue = template.Replace("{0}", fields[0], StringComparison.Ordinal)
                        .Replace("{1}", fields[1], StringComparison.Ordinal);
                }
                else
                {
                    itemValue = fields[capture.CollectionFieldIndex!.Value];
                }
            }
            else
            {
                itemValue = rawItem;
            }

            builder.Add(itemValue);
        }

        var immutableItems = builder.ToImmutable();
        if (immutableItems.Any(string.IsNullOrWhiteSpace))
        {
            error = $"Input rule '{ruleId}' produced an empty collection value.";
            return false;
        }

        items = immutableItems;
        return true;
    }

    private static ImmutableArray<string> SplitText(
        string value,
        ImmutableArray<string> delimiters)
    {
        var patterns = delimiters
            .Select(delimiter => delimiter.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(terms => terms.Length > 0)
            .Select(terms =>
            {
                var separator = terms.All(term => term.All(char.IsPunctuation)) ? @"\s*" : @"\s+";
                var leadingSeparator = terms[0].All(char.IsPunctuation) ? @"\s*" : separator;
                return leadingSeparator + string.Join(separator, terms.Select(Regex.Escape)) + separator;
            })
            .ToArray();
        if (patterns.Length == 0)
        {
            return ImmutableArray<string>.Empty;
        }

        var pattern = "(?:" + string.Join("|", patterns) + ")";
        return Regex.Split(value, pattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)
            .Select(item => item.Trim())
            .Where(item => item.Length > 0)
            .ToImmutableArray();
    }
}
