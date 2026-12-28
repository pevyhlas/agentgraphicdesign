using FTPlus.AgentGraphicDesign.Core.Authoring;
using FTPlus.AgentGraphicDesign.Core.Platform;
using FTPlus.AgentGraphicDesign.Core.Tests.Pixels;
using Xunit;

namespace FTPlus.AgentGraphicDesign.Core.Tests.Authoring;

public sealed partial class ProductionAuthoringTests
{
    private sealed class TemporaryDirectory : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("agd-authoring-");
        public string Path => _root.FullName;
        public void Dispose() => _root.Delete(recursive: true);
    }

    [Fact]
    public void FileLinksStayUnderProjectAndAreCheckedOnEveryLoad()
    {
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "edge.png");
        var png = Grid();
        var pin = StillImportFixture.Hash(png);
        File.WriteAllBytes(path, png);
        if (!PlatformProfile.Current.GateAdmits(PlatformCapability.AssetPipeline))
        {
            Assert.Equal(EngineErrors.AssetPlatformUnsupported,
                Assert.Throws<DocumentEngineException>(() => LinkedPng.Load(root.Path, "edge.png", pin)).Code);
        }
        else
        {
            CheckFileLinks(root, path, pin);
        }
    }

    private static void CheckFileLinks(TemporaryDirectory root, string path, string pin)
    {
        var linked = LinkedPng.Load(root.Path, "edge.png", pin);
        Assert.Equal(pin, linked.Sha256);
        Assert.DoesNotContain(root.Path, linked.Embed(Guid.NewGuid()).Src);
        foreach (var invalid in new[] { "../edge.png", path, "https://example.invalid/x.png", "missing.png" })
        {
            var error = Assert.Throws<DocumentEngineException>(() => LinkedPng.Load(root.Path, invalid, pin));
            Assert.DoesNotContain(root.Path, error.Message);
        }
        if (!OperatingSystem.IsWindows())
        {
            File.CreateSymbolicLink(Path.Combine(root.Path, "alias.png"), path);
            Assert.Throws<DocumentEngineException>(() => LinkedPng.Load(root.Path, "alias.png", pin));
        }
        File.WriteAllBytes(path, [0]);
        Assert.Equal("IMAGE_HASH_MISMATCH",
            Assert.Throws<DocumentEngineException>(() => LinkedPng.Load(root.Path, "edge.png", pin)).Code);
    }
}
