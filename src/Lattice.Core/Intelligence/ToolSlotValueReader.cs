using System.Globalization;

namespace Lattice.Core.Intelligence;

/// <summary>Reads one token as the value of a manifest slot type.</summary>
internal static class ToolSlotValueReader
{
    internal static bool TryReadSlot(
        string token,
        string type,
        out object? value)
    {
        value = null;

        switch (type)
        {
            case "number":
                if (!decimal.TryParse(
                    token,
                    NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,
                    out var number))
                {
                    return false;
                }

                value = number;
                return true;

            case "word":
                if (!token.All(char.IsLetter))
                {
                    return false;
                }

                value = token;
                return true;

            case "text":
                value = token;
                return true;

            default:
                return false;
        }
    }
}
