using System.Globalization;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

internal static class ObjectiveDisplayText
{
    internal static string FormatMoney(ObjectiveMoneyValue money) =>
        $"{money.CurrencySymbol}{money.Amount.ToString("0.##", CultureInfo.InvariantCulture)}";

    internal static string FormatAttributeName(string name) =>
        string.Join(' ', name.Split('-', StringSplitOptions.RemoveEmptyEntries));

    internal static string JoinNames(IReadOnlyList<string> names) =>
        names.Count switch
        {
            0 => string.Empty,
            1 => names[0],
            2 => $"{names[0]} and {names[1]}",
            _ => $"{string.Join(", ", names.Take(names.Count - 1))}, and {names[^1]}"
        };
}
