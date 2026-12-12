namespace Lattice.Runtime;

/// <summary>
/// Realizes a small compositional English phrase structure. It contains grammar rules, not response sentences.
/// </summary>
internal static class EnglishSentenceRealizer
{
    internal static string Realize(EnglishCopularClause clause)
    {
        ArgumentNullException.ThrowIfNull(clause);
        Validate(clause.Subject);
        Validate(clause.Complement);

        var subject = Realize(clause.Subject);
        var copula = clause.Subject.Number == EnglishGrammaticalNumber.Plural ? "are" : "is";
        var negation = clause.IsNegative ? " not" : string.Empty;
        var complement = Realize(clause.Complement);

        return $"{Capitalize(subject)} {copula}{negation} {complement}.";
    }

    private static string Realize(EnglishNounPhrase phrase)
    {
        var head = phrase.Head.Trim();
        var complement = phrase.OfComplement is null
            ? string.Empty
            : $" of {Realize(phrase.OfComplement)}";

        var determiner = phrase.Determiner switch
        {
            EnglishDeterminer.None => string.Empty,
            EnglishDeterminer.Definite => "the ",
            EnglishDeterminer.Indefinite when phrase.Number == EnglishGrammaticalNumber.Singular =>
                $"{IndefiniteArticle(head)} ",
            EnglishDeterminer.Indefinite => string.Empty,
            _ => throw new ArgumentOutOfRangeException(nameof(phrase), phrase.Determiner, "Unsupported determiner.")
        };

        return $"{determiner}{head}{complement}";
    }

    private static string IndefiniteArticle(string phrase)
    {
        var firstWord = phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        var word = firstWord.ToLowerInvariant();

        if (word.StartsWith("honest", StringComparison.Ordinal) ||
            word.StartsWith("honor", StringComparison.Ordinal) ||
            word.StartsWith("hour", StringComparison.Ordinal) ||
            word.StartsWith("heir", StringComparison.Ordinal))
        {
            return "an";
        }

        if (word.StartsWith("uni", StringComparison.Ordinal) ||
            word.StartsWith("use", StringComparison.Ordinal) ||
            word.StartsWith("user", StringComparison.Ordinal) ||
            word.StartsWith("usual", StringComparison.Ordinal) ||
            word.StartsWith("euro", StringComparison.Ordinal) ||
            word.StartsWith("one", StringComparison.Ordinal) ||
            word.StartsWith("once", StringComparison.Ordinal))
        {
            return "a";
        }

        return firstWord.Length > 0 && "aeiou".Contains(char.ToLowerInvariant(firstWord[0]))
            ? "an"
            : "a";
    }

    private static string Capitalize(string value) =>
        value.Length == 0
            ? value
            : char.ToUpperInvariant(value[0]) + value[1..];

    private static void Validate(EnglishNounPhrase phrase)
    {
        ArgumentNullException.ThrowIfNull(phrase);

        if (string.IsNullOrWhiteSpace(phrase.Head))
        {
            throw new ArgumentException("A noun phrase must have a head.", nameof(phrase));
        }

        if (phrase.OfComplement is not null)
        {
            Validate(phrase.OfComplement);
        }
    }
}
