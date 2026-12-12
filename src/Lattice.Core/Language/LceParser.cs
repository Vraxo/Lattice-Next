using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

public sealed class LceParser
{
    private static readonly Regex UniversalRulePattern = new(
        @"^Every\s+(?<description>[a-z][a-z0-9-]*(?:\s+[a-z][a-z0-9-]*)*)\s+is\s+(?:a|an)\s+(?<supertype>[a-z][a-z0-9-]*)\.$",
        RegexOptions.CultureInvariant);

    private static readonly Regex UniversalRelationRulePattern = new(
        @"^Every\s+(?<description>[a-z][a-z0-9-]*(?:\s+[a-z][a-z0-9-]*)*)\s+(?<predicate>(?!is\b)[a-z][a-z0-9-]*s)\s+(?<object>[A-Z][a-zA-Z0-9-]*|[Tt]he\s+(?:[a-z][a-z0-9-]*\s+)*[a-z][a-z0-9-]*|(?!the\b)[a-z][a-z0-9-]*)\.$",
        RegexOptions.CultureInvariant);

    private static readonly Regex ExistentialAssertionPattern = new(
        @"^(?:A|An)\s+(?<description>[a-z][a-z0-9-]*(?:\s+[a-z][a-z0-9-]*)*)\s+exists\.$",
        RegexOptions.CultureInvariant);

    private static readonly Regex IndefiniteAssertionPattern = new(
        @"^(?:A|An)\s+(?<description>[a-z][a-z0-9-]*(?:\s+[a-z][a-z0-9-]*)*)\s+is\s+(?:(?:a|an)\s+)?(?<property>[a-z][a-z0-9-]*)\.$",
        RegexOptions.CultureInvariant);

    private static readonly Regex ExistentialQuestionPattern = new(
        @"^Does\s+(?:a|an)\s+(?<description>[a-z][a-z0-9-]*(?:\s+[a-z][a-z0-9-]*)*)\s+exist\?$",
        RegexOptions.CultureInvariant);

    private static readonly Regex DefiniteExistentialQuestionPattern = new(
        @"^Does\s+[Tt]he\s+(?:[a-z][a-z0-9-]*\s+)*[a-z][a-z0-9-]*\s+exist\?$",
        RegexOptions.CultureInvariant);

    private static readonly Regex AssertionPattern = new(
        @"^(?<individual>(?!It\s)(?:[A-Z][a-zA-Z0-9-]*|[Tt]he\s+(?:[a-z][a-z0-9-]*\s+)*[a-z][a-z0-9-]*))\s+is\s+(?:a|an)\s+(?<concept>[a-z][a-z0-9-]*)\.$",
        RegexOptions.CultureInvariant);

    private static readonly Regex PropertyAssertionPattern = new(
        @"^(?<individual>[Tt]he\s+(?:[a-z][a-z0-9-]*\s+)*[a-z][a-z0-9-]*)\s+is\s+(?<property>[a-z][a-z0-9-]*)\.$",
        RegexOptions.CultureInvariant);

    private static readonly Regex PronounAssertionPattern = new(
        @"^It\s+is\s+(?:a|an)\s+(?<concept>[a-z][a-z0-9-]*)\.$",
        RegexOptions.CultureInvariant);

    private static readonly Regex RelationAssertionPattern = new(
        @"^(?<individual>It|[A-Z][a-zA-Z0-9-]*|[Tt]he\s+(?:[a-z][a-z0-9-]*\s+)*[a-z][a-z0-9-]*)\s+(?<predicate>(?!is\b)[a-z][a-z0-9-]*s)\s+(?<object>[A-Z][a-zA-Z0-9-]*|[Tt]he\s+(?:[a-z][a-z0-9-]*\s+)*[a-z][a-z0-9-]*|(?!the\b)[a-z][a-z0-9-]*)\.$",
        RegexOptions.CultureInvariant);

    private static readonly Regex QuestionPattern = new(
        @"^Is\s+(?<individual>(?!It\s)(?:[A-Z][a-zA-Z0-9-]*|[Tt]he\s+(?:[a-z][a-z0-9-]*\s+)*[a-z][a-z0-9-]*))\s+(?:a|an)\s+(?<concept>[a-z][a-z0-9-]*)\?$",
        RegexOptions.CultureInvariant);

    private static readonly Regex PropertyQuestionPattern = new(
        @"^Is\s+(?<individual>[Tt]he\s+(?:[a-z][a-z0-9-]*\s+)*[a-z][a-z0-9-]*)\s+(?<property>[a-z][a-z0-9-]*)\?$",
        RegexOptions.CultureInvariant);

    private static readonly Regex PronounQuestionPattern = new(
        @"^Is\s+it\s+(?:a|an)\s+(?<concept>[a-z][a-z0-9-]*)\?$",
        RegexOptions.CultureInvariant);

    private static readonly Regex RelationQuestionPattern = new(
        @"^Does\s+(?<individual>it|[A-Z][a-zA-Z0-9-]*|[Tt]he\s+(?:[a-z][a-z0-9-]*\s+)*[a-z][a-z0-9-]*)\s+(?<predicate>(?!be\b|exist\b)[a-z][a-z0-9-]*)\s+(?<object>[A-Z][a-zA-Z0-9-]*|[Tt]he\s+(?:[a-z][a-z0-9-]*\s+)*[a-z][a-z0-9-]*|(?!the\b)[a-z][a-z0-9-]*)\?$",
        RegexOptions.CultureInvariant);

    private static readonly Regex NegatedRelativeClausePattern = new(
        @"\bthat\s+(?:(?:is|are)|(?:does|do))\s+not\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public ParseResult Parse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return ParseResult.Failure("Input is empty.");
        }

        var originalSource = input.Trim();
        var source = InputNormalizer.Normalize(originalSource).Trim();

        if (source.Length == 0)
        {
            return ParseResult.Failure("Input is empty.");
        }

        if (CommunicativeActParser.TryParse(source, originalSource, out var communicativeActUtterance))
        {
            return ParseResult.Success(communicativeActUtterance!);
        }

        if (LceObjectiveParser.TryParseObjectiveCandidateInformation(source, originalSource, out var candidateInformationUtterance))
        {
            return ParseResult.Success(candidateInformationUtterance!);
        }

        if (LceObjectiveParser.TryParseObjectiveInformation(source, originalSource, out var informationUtterance))
        {
            return ParseResult.Success(informationUtterance!);
        }

        if (LceObjectiveParser.TryParseObjectiveConditionUpdates(source, originalSource, out var conditionUpdateUtterance))
        {
            return ParseResult.Success(conditionUpdateUtterance!);
        }

        if (LceObjectiveParser.TryParseObjective(source, originalSource, out var objectiveUtterance))
        {
            return ParseResult.Success(objectiveUtterance!);
        }

        if (SemanticWorldModelQuestionParser.TryParse(source, out var semanticQuestionUtterance))
        {
            return ParseResult.Success(semanticQuestionUtterance!);
        }

        if (NativeEnglishGrammar.TryParse(source, originalSource, out var nativeUtterance))
        {
            return ParseResult.Success(nativeUtterance!);
        }

        if (NegatedRelativeClausePattern.IsMatch(source))
        {
            return ParseResult.Failure(
                "Explicitly negated relative conditions are currently supported only in universal rules.");
        }

        var universalMatch = UniversalRulePattern.Match(source);

        if (universalMatch.Success)
        {
            var variable = new VariableTerm(new SemanticIdentifier("x"));
            var premises = LceSemanticFactory.CreateUniversalPremises(
                universalMatch.Groups["description"].Value,
                variable);
            SemanticFormula premise = premises.Length == 1
                ? premises[0]
                : new Conjunction(premises.Cast<SemanticFormula>().ToImmutableArray());
            var supertype = LceSemanticFactory.CreatePredicate(universalMatch.Groups["supertype"].Value, variable);
            var implication = new Implication(premise, supertype);
            var meaning = new UniversalQuantification(variable, implication);

            return ParseResult.Success(new SemanticUtterance(UtteranceKind.Assertion, meaning, originalSource));
        }

        var universalRelationMatch = UniversalRelationRulePattern.Match(source);

        if (universalRelationMatch.Success)
        {
            var variable = new VariableTerm(new SemanticIdentifier("x"));
            var premises = LceSemanticFactory.CreateUniversalPremises(
                universalRelationMatch.Groups["description"].Value,
                variable);
            SemanticFormula premise = premises.Length == 1
                ? premises[0]
                : new Conjunction(premises.Cast<SemanticFormula>().ToImmutableArray());
            var conclusion = new PredicateApplication(
                LceSemanticFactory.CreateIdentifier(universalRelationMatch.Groups["predicate"].Value),
                ImmutableArray.Create<SemanticTerm>(
                    variable,
                    LceSemanticFactory.CreateSubjectTerm(universalRelationMatch.Groups["object"].Value)));
            var meaning = new UniversalQuantification(
                variable,
                new Implication(premise, conclusion));

            return ParseResult.Success(new SemanticUtterance(
                UtteranceKind.Assertion,
                meaning,
                originalSource));
        }

        var existentialAssertionMatch = ExistentialAssertionPattern.Match(source);

        if (existentialAssertionMatch.Success)
        {
            var meaning = LceSemanticFactory.CreateExistentialFormula(
                existentialAssertionMatch.Groups["description"].Value,
                null);

            return ParseResult.Success(new SemanticUtterance(UtteranceKind.Assertion, meaning, originalSource));
        }

        var indefiniteAssertionMatch = IndefiniteAssertionPattern.Match(source);

        if (indefiniteAssertionMatch.Success)
        {
            var meaning = LceSemanticFactory.CreateExistentialFormula(
                indefiniteAssertionMatch.Groups["description"].Value,
                indefiniteAssertionMatch.Groups["property"].Value);

            return ParseResult.Success(new SemanticUtterance(UtteranceKind.Assertion, meaning, originalSource));
        }

        var pronounAssertionMatch = PronounAssertionPattern.Match(source);

        if (pronounAssertionMatch.Success)
        {
            var meaning = LceSemanticFactory.CreatePredicate(
                pronounAssertionMatch.Groups["concept"].Value,
                LceSemanticFactory.CreateUnresolvedReference());

            return ParseResult.Success(new SemanticUtterance(UtteranceKind.Assertion, meaning, originalSource));
        }

        var assertionMatch = AssertionPattern.Match(source);

        if (assertionMatch.Success)
        {
            var meaning = LceSemanticFactory.CreatePredicate(
                assertionMatch.Groups["concept"].Value,
                LceSemanticFactory.CreateSubjectTerm(assertionMatch.Groups["individual"].Value));

            return ParseResult.Success(new SemanticUtterance(UtteranceKind.Assertion, meaning, originalSource));
        }

        var propertyAssertionMatch = PropertyAssertionPattern.Match(source);

        if (propertyAssertionMatch.Success)
        {
            var meaning = LceSemanticFactory.CreatePredicate(
                propertyAssertionMatch.Groups["property"].Value,
                LceSemanticFactory.CreateSubjectTerm(propertyAssertionMatch.Groups["individual"].Value));

            return ParseResult.Success(new SemanticUtterance(UtteranceKind.Assertion, meaning, originalSource));
        }

        var relationAssertionMatch = RelationAssertionPattern.Match(source);

        if (relationAssertionMatch.Success)
        {
            var meaning = LceSemanticFactory.CreateRelationPredicate(
                relationAssertionMatch.Groups["predicate"].Value,
                relationAssertionMatch.Groups["individual"].Value,
                relationAssertionMatch.Groups["object"].Value);

            if (LceSemanticFactory.HasMultipleUnresolvedReferences(meaning))
            {
                return ParseResult.Failure(
                    "Relational sentences currently support only one 'it' reference at a time.");
            }

            return ParseResult.Success(new SemanticUtterance(UtteranceKind.Assertion, meaning, originalSource));
        }

        var existentialQuestionMatch = ExistentialQuestionPattern.Match(source);

        if (existentialQuestionMatch.Success)
        {
            var meaning = LceSemanticFactory.CreateExistentialFormula(
                existentialQuestionMatch.Groups["description"].Value,
                null);

            return ParseResult.Success(new SemanticUtterance(UtteranceKind.Question, meaning, originalSource));
        }

        if (DefiniteExistentialQuestionPattern.IsMatch(source))
        {
            return ParseResult.Failure(
                "Existence questions currently require an indefinite description beginning with 'a' or 'an'.");
        }

        var pronounQuestionMatch = PronounQuestionPattern.Match(source);

        if (pronounQuestionMatch.Success)
        {
            var meaning = LceSemanticFactory.CreatePredicate(
                pronounQuestionMatch.Groups["concept"].Value,
                LceSemanticFactory.CreateUnresolvedReference());

            return ParseResult.Success(new SemanticUtterance(UtteranceKind.Question, meaning, originalSource));
        }

        var questionMatch = QuestionPattern.Match(source);

        if (questionMatch.Success)
        {
            var meaning = LceSemanticFactory.CreatePredicate(
                questionMatch.Groups["concept"].Value,
                LceSemanticFactory.CreateSubjectTerm(questionMatch.Groups["individual"].Value));

            return ParseResult.Success(new SemanticUtterance(UtteranceKind.Question, meaning, originalSource));
        }

        var propertyQuestionMatch = PropertyQuestionPattern.Match(source);

        if (propertyQuestionMatch.Success)
        {
            var meaning = LceSemanticFactory.CreatePredicate(
                propertyQuestionMatch.Groups["property"].Value,
                LceSemanticFactory.CreateSubjectTerm(propertyQuestionMatch.Groups["individual"].Value));

            return ParseResult.Success(new SemanticUtterance(UtteranceKind.Question, meaning, originalSource));
        }

        var relationQuestionMatch = RelationQuestionPattern.Match(source);

        if (relationQuestionMatch.Success)
        {
            var meaning = LceSemanticFactory.CreateRelationPredicate(
                LceSemanticFactory.InflectThirdPersonSingular(relationQuestionMatch.Groups["predicate"].Value),
                relationQuestionMatch.Groups["individual"].Value,
                relationQuestionMatch.Groups["object"].Value);

            if (LceSemanticFactory.HasMultipleUnresolvedReferences(meaning))
            {
                return ParseResult.Failure(
                    "Relational sentences currently support only one 'it' reference at a time.");
            }

            return ParseResult.Success(new SemanticUtterance(UtteranceKind.Question, meaning, originalSource));
        }

        return ParseResult.Failure(
            "That sentence is outside LCE 0.9. Use :help to see the supported forms.");
    }

    public TextParseResult ParseText(string? input) =>
        LceTextParser.Parse(this, input);
}
