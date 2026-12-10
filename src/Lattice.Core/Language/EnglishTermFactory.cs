using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

/// <summary>
/// Turns a token span into a semantic term: a named individual, a pronoun reference, or a
/// definite description. Descriptions are read through <see cref="EnglishDescriptionParser"/>, which
/// in turn uses this factory when a relative clause has a definite or named object.
/// </summary>
internal static class EnglishTermFactory
{
    internal static bool TryCreateSubjectTerm(
        string[] tokens,
        int start,
        int end,
        bool allowPronoun,
        out SemanticTerm? term)
    {
        term = null;
        var count = end - start;

        if (count == 1)
        {
            return TryCreateIndividual(tokens[start], allowPronoun, out term);
        }

        if (count <= 1 ||
            !TryCreateDefiniteDescription(tokens, start, count, out var description))
        {
            return false;
        }

        term = description;
        return true;
    }

    internal static bool TryCreateObjectTerm(
        string[] tokens,
        int start,
        int end,
        out SemanticTerm? term)
    {
        term = null;
        var count = end - start;

        if (count == 1)
        {
            return TryCreateIndividual(tokens[start], allowPronoun: true, out term);
        }

        if (count <= 1 ||
            !TryCreateDefiniteDescription(tokens, start, count, out var description))
        {
            return false;
        }

        term = description;
        return true;
    }

    internal static bool TryCreateDefiniteDescription(
        string[] tokens,
        int start,
        int count,
        out DescriptiveIndividualTerm? description)
    {
        description = null;

        if (count < 2 || !EnglishGrammarTokens.Is(tokens[start], "the") ||
            !EnglishDescriptionParser.TryParseDescription(
                tokens,
                start + 1,
                start + count,
                expectPluralHead: false,
                out var parsedDescription))
        {
            return false;
        }

        description = parsedDescription!.ToDefiniteTerm();
        return true;
    }

    internal static bool TryCreateIndividual(
        string value,
        bool allowPronoun,
        out SemanticTerm? term)
    {
        term = null;

        if (allowPronoun && EnglishGrammarTokens.Is(value, "it"))
        {
            term = new UnresolvedReferenceTerm(EnglishGrammarTokens.CreateIdentifier("it"));
            return true;
        }

        if (!EnglishGrammarTokens.IsWord(value) || EnglishGrammarTokens.IsReservedIndividualTerm(value))
        {
            return false;
        }

        term = new IndividualTerm(EnglishGrammarTokens.CreateIdentifier(value));
        return true;
    }
}
