namespace Lattice.Tui;

internal static class TuiInput
{
    private static Func<string?>? reader;

    public static void SetReader(Func<string?> inputReader)
    {
        reader = inputReader;
    }

    public static string? ReadLine()
    {
        return reader is null
            ? Console.ReadLine()
            : reader();
    }

    public static void Clear()
    {
        reader = null;
    }
}
