using DroidLink.Infrastructure.Adb;

namespace DroidLink.Infrastructure.Tests;

public sealed class RemoteListingParserTests
{
    private const string Listing = """
                                   total 32
                                   drwxrwx--x 4 root sdcard_rw 4096 2025-11-02 22:31 Download
                                   drwxrwx--x 2 root sdcard_rw 4096 2025-11-02 22:31 中文目录
                                   -rw-rw---- 1 u0_a123 sdcard_rw 1234 2025-11-02 22:31 my file.txt
                                   -rw-r--r-- 1 root root 0 2025-01-01 00:00 empty.log
                                   lrwxrwxrwx 1 root root 21 2025-01-01 00:00 link -> /storage/emulated/0
                                   drwxrwx--x 2 root sdcard_rw 4096 2025-11-02 22:31 .
                                   drwxrwx--x 2 root sdcard_rw 4096 2025-11-02 22:31 ..
                                   ls: cannot access '/sdcard/nope': Permission denied
                                   """;

    [Fact]
    public void Parse_ReadsDirectoriesFilesAndSymlinks()
    {
        var entries = RemoteListingParser.Parse(Listing, "/sdcard");

        Assert.Equal(5, entries.Count);

        Assert.Equal("Download", entries[0].Name);
        Assert.True(entries[0].IsDirectory);
        Assert.Equal("/sdcard/Download", entries[0].FullPath);
        Assert.Equal(4096, entries[0].SizeBytes);
        Assert.NotNull(entries[0].LastModified);

        var chineseDirectory = entries.Single(entry => entry.Name == "中文目录");
        Assert.True(chineseDirectory.IsDirectory);
        Assert.Equal("/sdcard/中文目录", chineseDirectory.FullPath);

        var spacedFile = entries.Single(entry => entry.Name == "my file.txt");
        Assert.False(spacedFile.IsDirectory);
        Assert.Equal(1234, spacedFile.SizeBytes);
        Assert.Equal("/sdcard/my file.txt", spacedFile.FullPath);

        var empty = entries.Single(entry => entry.Name == "empty.log");
        Assert.Equal(0, empty.SizeBytes);

        var link = entries.Single(entry => entry.Name == "link");
        Assert.True(link.IsSymbolicLink);
        Assert.False(link.IsDirectory);
        Assert.Equal("/sdcard/link", link.FullPath);
    }

    [Fact]
    public void Parse_SortsDirectoriesFirst()
    {
        var entries = RemoteListingParser.Parse(Listing, "/sdcard");

        Assert.True(entries[0].IsDirectory);
        Assert.True(entries[1].IsDirectory);
        Assert.False(entries[2].IsDirectory);
    }

    [Fact]
    public void Parse_CombinesRootPath()
    {
        const string output = "drwxrwx--x 2 root root 4096 2025-01-01 00:00 data\n";

        var entries = RemoteListingParser.Parse(output, "/");

        var entry = Assert.Single(entries);
        Assert.Equal("/data", entry.FullPath);
    }

    [Fact]
    public void Parse_SupportsLegacyFormatWithoutLinksColumn()
    {
        const string output = "-rw-r--r-- root root 10 2024-01-01 12:00 old.txt\n";

        var entries = RemoteListingParser.Parse(output, "/sdcard");

        var entry = Assert.Single(entries);
        Assert.Equal("old.txt", entry.Name);
        Assert.Equal(10, entry.SizeBytes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("total 0")]
    [InlineData("ls: cannot access: Permission denied")]
    public void Parse_ReturnsEmptyForNonListing(string? output)
    {
        Assert.Empty(RemoteListingParser.Parse(output, "/sdcard"));
    }
}
