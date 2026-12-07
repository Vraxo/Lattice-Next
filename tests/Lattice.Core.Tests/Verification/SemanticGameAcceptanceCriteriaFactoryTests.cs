using Lattice.Core.Reasoning;
using Lattice.Core.Verification;
using Xunit;

namespace Lattice.Core.Tests.Verification;

public sealed class SemanticGameAcceptanceCriteriaFactoryTests
{
    [Fact]
    public void Derives_candidates_only_from_declared_behavioral_domain_facts()
    {
        var source = new SemanticWorldModelSource("test:game-profile");
        var profile = new SemanticGameProfile(
            new SemanticConcept("crystal-game", "Crystal game", SemanticConceptKind.Individual),
            [
                new SemanticRelationAssertion("crystal-game", "game-has-rule", "orb-motion", source),
                new SemanticRelationAssertion("orb-motion", "instance-of", "movement-rule", source),
                new SemanticRelationAssertion("crystal-game", "game-has-rule", "orb-collision", source),
                new SemanticRelationAssertion("orb-collision", "instance-of", "collision-rule", source),
                new SemanticRelationAssertion("crystal-game", "game-has-rule", "point-scoring", source),
                new SemanticRelationAssertion("point-scoring", "instance-of", "scoring-rule", source),
                new SemanticRelationAssertion("crystal-game", "game-has-winning-condition", "target-score", source),
                new SemanticRelationAssertion("target-score", "instance-of", "winning-condition", source),
                new SemanticRelationAssertion("crystal-game", "game-has-rule", "untyped-rule", source),
                new SemanticRelationAssertion("untyped-rule", "instance-of", "game-rule", source)
            ],
            [])
        {
            Lexemes =
            [
                new SemanticLexeme("orb moves", "orb-motion", "noun"),
                new SemanticLexeme("orb collision", "orb-collision", "noun"),
                new SemanticLexeme("point scoring", "point-scoring", "noun"),
                new SemanticLexeme("reach the target score", "target-score", "noun")
            ]
        };

        var candidates = SemanticGameAcceptanceCriteriaFactory.Create(profile);

        Assert.Collection(candidates,
            candidate =>
            {
                Assert.Equal("game-movement-orb-motion", candidate.Criterion.Id);
                Assert.Equal("The game supports orb moves.", candidate.Criterion.Description);
                Assert.Equal("orb-motion", candidate.SourceConceptId);
                Assert.Equal("game-has-rule", candidate.SourceRelation);
            },
            candidate =>
            {
                Assert.Equal("game-collision-orb-collision", candidate.Criterion.Id);
                Assert.Equal("The game supports orb collision.", candidate.Criterion.Description);
            },
            candidate =>
            {
                Assert.Equal("game-scoring-point-scoring", candidate.Criterion.Id);
                Assert.Equal("The game supports point scoring.", candidate.Criterion.Description);
            },
            candidate =>
            {
                Assert.Equal("game-winning-target-score", candidate.Criterion.Id);
                Assert.Equal("The game ends according to its declared winning condition: reach the target score.",
                    candidate.Criterion.Description);
                Assert.Equal("game-has-winning-condition", candidate.SourceRelation);
            });
        Assert.All(candidates, candidate => Assert.True(candidate.Criterion.IsRequired));
    }

    [Fact]
    public void Returns_no_candidates_when_profile_declares_no_supported_behavioral_facts()
    {
        var profile = new SemanticGameProfile(
            new SemanticConcept("empty-game", "Empty game", SemanticConceptKind.Individual),
            [],
            []);

        Assert.Empty(SemanticGameAcceptanceCriteriaFactory.Create(profile));
    }

    [Fact]
    public void Produces_stable_unique_ids_for_repeated_domain_assertions()
    {
        var source = new SemanticWorldModelSource("test:game-profile");
        var assertion = new SemanticRelationAssertion("crystal-game", "game-has-rule", "orb-motion", source);
        var profile = new SemanticGameProfile(
            new SemanticConcept("crystal-game", "Crystal game", SemanticConceptKind.Individual),
            [
                assertion,
                assertion,
                new SemanticRelationAssertion("orb-motion", "instance-of", "movement-rule", source)
            ],
            []);

        var candidate = Assert.Single(SemanticGameAcceptanceCriteriaFactory.Create(profile));
        Assert.Equal("game-movement-orb-motion", candidate.Criterion.Id);
    }
}
