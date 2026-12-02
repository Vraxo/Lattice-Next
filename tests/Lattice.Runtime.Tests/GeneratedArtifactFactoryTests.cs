using Lattice.Core.Generation;
using Lattice.Runtime;
using Xunit;

namespace Lattice.Runtime.Tests;

public sealed class GeneratedArtifactFactoryTests
{
    [Fact]
    public void Embedded_language_packs_declare_safe_source_extensions()
    {
        var loader = new GenerationLanguagePackLoader();
        Assert.True(loader.TryLoadEmbedded(out var packs, out var error), error);

        Assert.Equal("py", packs["python"].FileExtension);
        Assert.Equal("js", packs["javascript"].FileExtension);
    }

    [Fact]
    public void Artifact_factory_rejects_unsafe_file_name_segments()
    {
        var loader = new GenerationLanguagePackLoader();
        Assert.True(loader.TryLoadEmbedded(out var packs, out var error), error);
        var python = packs["python"];

        Assert.Null(GeneratedArtifactFactory.TryCreate("../pong", python, "print('hello')"));
        Assert.Null(GeneratedArtifactFactory.TryCreate("pong", python with { FileExtension = "../py" }, "print('hello')"));
        Assert.Null(GeneratedArtifactFactory.TryCreate("pong", python, string.Empty));
    }

    [Fact]
    public void Artifact_factory_preserves_exact_source_and_safe_suggested_name()
    {
        var loader = new GenerationLanguagePackLoader();
        Assert.True(loader.TryLoadEmbedded(out var packs, out var error), error);

        const string source = "print('hello')\n";
        var artifact = GeneratedArtifactFactory.TryCreate("hello-world", packs["python"], source);

        Assert.NotNull(artifact);
        Assert.Equal("hello-world.py", artifact.SuggestedFileName);
        Assert.Equal("python", artifact.Language);
        Assert.Equal(source, artifact.Content);
    }
}
