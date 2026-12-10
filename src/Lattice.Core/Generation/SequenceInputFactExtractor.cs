using System.Collections.Immutable;
using System.Globalization;
using Lattice.Core.Language;

namespace Lattice.Core.Generation;

public static class SequenceInputFactExtractor
{
    private const int MaximumInputLength = 65_536;

    public static bool TryExtract(
        SequenceKnowledgeBase knowledge,
        string input,
        out ImmutableArray<SequenceSemanticFact> facts,
        out string? error) =>
        TryExtractCore(knowledge, input, GenerationLanguagePackSelector.Select, out facts, out error);

    public static bool TryExtract(
        SequenceKnowledgeBase knowledge,
        string input,
        GenerationLanguagePack? languagePack,
        out ImmutableArray<SequenceSemanticFact> facts,
        out string? error) =>
        TryExtractCore(knowledge, input, _ => languagePack, out facts, out error);

    public static bool TryExtractProgram(
        SequenceKnowledgeBase knowledge,
        string input,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        if (!TryExtract(knowledge, input, out var facts, out error))
        {
            return false;
        }

        return SemanticProgramFactMapper.TryCreate(facts, out program, out error);
    }

    private static bool TryExtractCore(
        SequenceKnowledgeBase knowledge,
        string input,
        Func<ImmutableArray<SequenceSemanticFact>, GenerationLanguagePack?> resolveLanguagePack,
        out ImmutableArray<SequenceSemanticFact> facts,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(knowledge);
        facts = ImmutableArray<SequenceSemanticFact>.Empty;
        error = null;

        if (string.IsNullOrWhiteSpace(input) || input.Length > MaximumInputLength)
        {
            error = "A non-empty input within the supported length limit is required.";
            return false;
        }

        if (knowledge.InputRules.IsDefaultOrEmpty)
        {
            error = "The knowledge base contains no semantic input rules.";
            return false;
        }

        var tokens = EnglishLexer.Tokenize(input);
        var accumulator = new SequenceInputFactAccumulator();
        var expressionMaterializer = new SequenceSemanticExpressionMaterializer();
        var matchedAnyRule = false;

        foreach (var rule in knowledge.InputRules)
        {
            if (rule is null ||
                string.IsNullOrWhiteSpace(rule.Id) ||
                string.IsNullOrWhiteSpace(rule.FactId) ||
                rule.MatchTokens.IsDefaultOrEmpty)
            {
                continue;
            }

            var matchPositions = SequenceInputTokenMatcher.FindRuleMatches(tokens, rule);
            if (matchPositions.Count == 0)
            {
                continue;
            }

            matchedAnyRule = true;
            if (!SequenceInputRuleApplier.TryApplyRule(input, tokens, rule, matchPositions, accumulator, expressionMaterializer, out error))
            {
                return false;
            }
        }

        if (!matchedAnyRule)
        {
            error = "No semantic input rule matched the supplied text.";
            return false;
        }

        var extractedFacts = accumulator.BuildFacts(input, tokens);
        var languagePack = resolveLanguagePack(extractedFacts);
        if (!expressionMaterializer.TryMaterialize(
                extractedFacts,
                languagePack,
                out var materializedFacts,
                out error) ||
            !SequenceInputFactValidator.TryValidate(
                knowledge.Validations, materializedFacts, languagePack, out error))
        {
            return false;
        }

        facts = materializedFacts;
        return true;
    }
}