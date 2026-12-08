using Lattice.Core.Generation;
using Lattice.Core.Verification;
using Xunit;

namespace Lattice.Runtime.Tests;

public sealed class ProgramRequirementAcceptanceCriteriaFactoryTests
{
    [Fact]
    public void Derives_criteria_from_nested_sort_and_filter_expressions()
    {
        var program = new SemanticProgram(
        [
            new FunctionRequirement(
                "filter_and_order",
                [],
                null,
                [
                    new ReturnRequirement(
                        new SemanticSortExpression(
                            new SemanticFilterExpression(
                                "value",
                                new SemanticNameExpression("values"),
                                new SemanticBinaryExpression(
                                    SemanticExpressionOperator.GreaterThan,
                                    new SemanticNameExpression("value"),
                                    new SemanticNumberExpression("10"))),
                            "value",
                            new SemanticNameExpression("value"),
                            Descending: true))
                ])
        ]);

        var candidates = ProgramRequirementAcceptanceCriteriaFactory.Create(program);
        Assert.Equal(2, candidates.Length);
        var sort = Assert.Single(candidates.Where(item => item.SourceRequirementType == nameof(SemanticSortExpression)));
        var filter = Assert.Single(candidates.Where(item => item.SourceRequirementType == nameof(SemanticFilterExpression)));
        Assert.Equal("requirements[0].Body[0].Value", sort.SourceRequirementPath);
        Assert.Contains("descending", sort.Criterion.Description, StringComparison.Ordinal);
        Assert.Equal("requirements[0].Body[0].Value.Source", filter.SourceRequirementPath);
        Assert.Contains("filter_and_order", filter.Criterion.Description, StringComparison.Ordinal);
        Assert.All(candidates, item =>
        {
            Assert.Null(item.SourceConceptId);
            Assert.Null(item.SourceRelation);
            Assert.True(item.Criterion.IsRequired);
        });
    }

    [Fact]
    public void Derives_criteria_from_direct_sort_and_filter_requirements()
    {
        var program = new SemanticProgram(
        [
            new FilterRequirement(
                "large_values",
                "value",
                new SemanticNameExpression("values"),
                new SemanticBinaryExpression(
                    SemanticExpressionOperator.GreaterThan,
                    new SemanticNameExpression("value"),
                    new SemanticNumberExpression("10"))),
            new SortRequirement(
                "ordered_values",
                "value",
                new SemanticNameExpression("large_values"),
                new SemanticNameExpression("value"),
                Descending: false)
        ]);

        var candidates = ProgramRequirementAcceptanceCriteriaFactory.Create(program);
        var repeatedCandidates = ProgramRequirementAcceptanceCriteriaFactory.Create(program);
        Assert.Equal(2, candidates.Length);
        Assert.Equal(
            candidates.Select(item => item.Criterion.Id),
            repeatedCandidates.Select(item => item.Criterion.Id));
        Assert.Equal(nameof(FilterRequirement), candidates[0].SourceRequirementType);
        Assert.Equal(nameof(SortRequirement), candidates[1].SourceRequirementType);
        Assert.Equal("requirements[0]", candidates[0].SourceRequirementPath);
        Assert.Equal("requirements[1]", candidates[1].SourceRequirementPath);
    }

    [Fact]
    public void Does_not_infer_behavioral_criteria_from_syntax_only_requirements()
    {
        var program = new SemanticProgram(
        [
            new ImportRequirement("math"),
            new WhileRequirement(
                new SemanticBooleanExpression(true),
                [
                    new OutputRequirement(new SemanticTextExpression("running")),
                    new BreakRequirement()
                ])
        ]);
        Assert.Empty(ProgramRequirementAcceptanceCriteriaFactory.Create(program));
    }

    [Fact]
    public void Returns_no_criteria_for_an_empty_program()
    {
        Assert.Empty(ProgramRequirementAcceptanceCriteriaFactory.Create(new SemanticProgram([])));
    }
}
