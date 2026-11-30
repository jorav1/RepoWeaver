using System;
using System.IO;
using System.Threading.Tasks;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests.KnowledgeBase;

public class KnowledgeBaseServiceTests : IDisposable
{
    private readonly string _vault;
    private readonly KnowledgeBaseService _service = new();

    public KnowledgeBaseServiceTests()
    {
        _vault = Path.Combine(Path.GetTempPath(), "rw-kb-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_vault);
    }

    public void Dispose() => Directory.Delete(_vault, true);

    private static KnowledgeFolderModel Folder(string relativePath) => new() { Name = Path.GetFileName(relativePath), RelativePath = relativePath };

    // Regression: create/delete used to treat vault-relative folder paths as absolute, writing notes next to the process CWD and deleting nothing on disk.
    [Fact]
    public async Task CreateMarkdownAsync_WritesInsideVaultNotCwd()
    {
        var folder = Folder("Guides");

        await _service.CreateMarkdownAsync(_vault, folder, "My Note");

        var expected = Path.Combine(_vault, "Guides", "My Note.md");
        Assert.True(File.Exists(expected));
        Assert.False(File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "Guides", "My Note.md")));
    }

    [Fact]
    public async Task DeleteMarkdownAsync_RemovesFileFromDisk()
    {
        var folder = Folder("Guides");
        var file = new KnowledgeFileModel { Name = "Gone.md" };
        Directory.CreateDirectory(Path.Combine(_vault, "Guides"));
        File.WriteAllText(Path.Combine(_vault, "Guides", "Gone.md"), "content");

        await _service.DeleteMarkdownAsync(_vault, folder, file);

        Assert.False(File.Exists(Path.Combine(_vault, "Guides", "Gone.md")));
        Assert.Empty(folder.Files);
    }
}
