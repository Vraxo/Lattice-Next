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


    internal static string Realize(EnglishVerbClause clause)
    {
        ArgumentNullException.ThrowIfNull(clause);
        Validate(clause.Subject);
        Validate(clause.Object);

        if (string.IsNullOrWhiteSpace(clause.VerbPhrase))
        {
            throw new ArgumentException("A verb clause must have a verb phrase.", nameof(clause));
        }

        var subject = Realize(clause.Subject);
        var verb = RealizeVerbPhrase(clause.VerbPhrase, clause.Subject.Number);
        var objectPhrase = Realize(clause.Object, clause.ObjectRole);

        return $"{Capitalize(subject)} {verb} {objectPhrase}.";
    }

    private static string RealizeVerbPhrase(
        string verbPhrase,
        EnglishGrammaticalNumber subjectNumber)
    {
        var normalized = string.Join(' ', verbPhrase.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries));

        if (subjectNumber == EnglishGrammaticalNumber.Singular)
        {
            return normalized;
        }

        var separator = normalized.IndexOf(' ');
        var head = separator < 0 ? normalized : normalized[..separator];
        var remainder = separator < 0 ? string.Empty : normalized[separator..];
        var pluralHead = head.ToLowerInvariant() switch
        {
            "is" => "are",
            "has" => "have",
            "does" => "do",
            "goes" => "go",
            _ when head.EndsWith("ies", StringComparison.OrdinalIgnoreCase) =>
                $"{head[..^3]}y",
            _ when head.EndsWith("ches", StringComparison.OrdinalIgnoreCase) ||
                   head.EndsWith("shes", StringComparison.OrdinalIgnoreCase) ||
                   head.EndsWith("sses", StringComparison.OrdinalIgnoreCase) ||
                   head.EndsWith("xes", StringComparison.OrdinalIgnoreCase) ||
                   head.EndsWith("zes", StringComparison.OrdinalIgnoreCase) ||
                   head.EndsWith("oes", StringComparison.OrdinalIgnoreCase) =>
                head[..^2],
            _ when head.EndsWith('s') => head[..^1],
            _ => head
        };

        return $"{pluralHead}{remainder}";
    }

    private static string Realize(EnglishNounPhrase phrase) =>
        Realize(phrase, null);

    private static string Realize(EnglishNounPhrase phrase, string? objectRole)
    {
        var phraseText = !phrase.Conjuncts.IsDefaultOrEmpty
            ? JoinConjuncts(phrase.Conjuncts.Select(Realize).ToArray())
            : RealizeHead(phrase);

        if (phrase.RelativeClause is not null)
        {
            phraseText = $"{phraseText} that {Realize(phrase.RelativeClause, phrase.Number)}";
        }

        if (!string.IsNullOrWhiteSpace(objectRole))
        {
            phraseText = $"{phraseText} {objectRole.Trim()}";
        }

        return phrase.Appositive is null
            ? phraseText
            : $"{phraseText}, {Realize(phrase.Appositive)}";
    }

    private static string Realize(
        EnglishRelativeClause clause,
        EnglishGrammaticalNumber subjectNumber)
    {
        var predicates = clause.Predicates.Select(predicate =>
        {
            var verb = RealizeVerbPhrase(predicate.VerbPhrase, subjectNumber);
            var adverb = string.IsNullOrWhiteSpace(predicate.Adverb)
                ? string.Empty
                : $" {predicate.Adverb.Trim()}";
            var objectPhrase = Realize(predicate.Object, predicate.ObjectRole);
            return $"{verb}{adverb} {objectPhrase}";
        }).ToArray();

        return clause.Conjunction switch
        {
            EnglishConjunction.And => JoinConjuncts(predicates),
            EnglishConjunction.Or => JoinAlternatives(predicates),
            _ => throw new ArgumentOutOfRangeException(nameof(clause), clause.Conjunction, "Unsupported conjunction.")
        };
    }

    private static string RealizeHead(EnglishNounPhrase phrase)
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

    private static string JoinConjuncts(IReadOnlyList<string> phrases) =>
        phrases.Count switch
        {
            1 => phrases[0],
            2 => $"{phrases[0]} and {phrases[1]}",
            _ => $"{string.Join(", ", phrases.Take(phrases.Count - 1))}, and {phrases[^1]}"
        };

    private static string JoinAlternatives(IReadOnlyList<string> phrases) =>
        phrases.Count switch
        {
            1 => phrases[0],
            2 => $"{phrases[0]} or {phrases[1]}",
            _ => $"{string.Join(", ", phrases.Take(phrases.Count - 1))}, or {phrases[^1]}"
        };

    private static void Validate(EnglishRelativeClause clause)
    {
        ArgumentNullException.ThrowIfNull(clause);

        if (clause.Predicates.IsDefaultOrEmpty)
        {
            throw new ArgumentException("A relative clause must contain at least one predicate.", nameof(clause));
        }

        foreach (var predicate in clause.Predicates)
        {
            if (string.IsNullOrWhiteSpace(predicate.VerbPhrase))
            {
                throw new ArgumentException("A relative clause predicate must have a verb phrase.", nameof(clause));
            }

            Validate(predicate.Object);
        }
    }

    private static void Validate(EnglishNounPhrase phrase)
    {
        ArgumentNullException.ThrowIfNull(phrase);

        if (!phrase.Conjuncts.IsDefaultOrEmpty)
        {
            if (!string.IsNullOrWhiteSpace(phrase.Head) ||
                phrase.Determiner != EnglishDeterminer.None ||
                phrase.OfComplement is not null)
            {
                throw new ArgumentException("A coordinated noun phrase cannot also have a head, determiner, or of-complement.", nameof(phrase));
            }

            foreach (var conjunct in phrase.Conjuncts)
            {
                Validate(conjunct);
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(phrase.Head))
            {
                throw new ArgumentException("A noun phrase must have a head.", nameof(phrase));
            }

            if (phrase.OfComplement is not null)
            {
                Validate(phrase.OfComplement);
            }
        }

        if (phrase.Appositive is not null)
        {
            Validate(phrase.Appositive);
        }

        if (phrase.RelativeClause is not null)
        {
            Validate(phrase.RelativeClause);
        }
    }
}
