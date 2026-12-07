namespace Lattice.Client;

public enum LatticeAcceptanceCriterionValueKind
{
    String,
    Number,
    Boolean
}

/// <summary>A JSON-safe typed scalar used by an explicit evidence mapping.</summary>
public sealed record LatticeAcceptanceCriterionValue(
    LatticeAcceptanceCriterionValueKind Kind,
    string? Text = null,
    decimal? Number = null,
    bool? Boolean = null)
{
    public bool TryGetValue(out object? value)
    {
        value = Kind switch
        {
            LatticeAcceptanceCriterionValueKind.String
                when !string.IsNullOrWhiteSpace(Text) &&
                     Text.Length <= 2048 &&
                     Number is null &&
                     Boolean is null => Text,
            LatticeAcceptanceCriterionValueKind.Number
                when Number.HasValue &&
                     Text is null &&
                     Boolean is null => Number.Value,
            LatticeAcceptanceCriterionValueKind.Boolean
                when Boolean.HasValue &&
                     Text is null &&
                     Number is null => Boolean.Value,
            _ => null
        };

        return value is not null;
    }
}
