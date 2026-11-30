using Lattice.Core.Reasoning;
using Xunit;

namespace Lattice.Core.Tests.Reasoning;

public sealed class SemanticWorldModelToonTests
{
    [Fact]
    public void Loads_the_core_semantic_world_model_from_toon()
    {
        const string toon = """
            formatVersion: 4
            id: core-world-model
            name: Core semantic world model
            concepts[1]{id,label,kind}:
              entity,entity,Type
            lexemes[1]{form,concept,partOfSpeech}:
              entity,entity,noun
            relations[2]{id,verb,order,comparisonPriority,subjectKind,objectKind}:
              is-a,is a,0,0,type,type
              instance-of,is an instance of,0,0,individual,type
            definitions[1]:
              - concept: entity
                definitionKind: primitive
                necessaryConditions: []
                sufficientExpression: null
            relationAssertions[0]:
            dataProperties[0]:
            dataAssertions[0]:
            """;

        var loaded = new SemanticWorldModelLoader().TryLoad(toon, out var model, out var error);

        Assert.True(loaded, error);
        Assert.Equal("core-world-model", model!.Id);
        Assert.Single(model.Concepts);
        Assert.Equal("entity", model.Concepts[0].Id);
    }
}
