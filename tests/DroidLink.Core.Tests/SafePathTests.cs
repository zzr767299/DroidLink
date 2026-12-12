using DroidLink.Core.Lan;

namespace DroidLink.Core.Tests;

public sealed class SafePathTests
{
    private static readonly string Root = Path.Combine(
        Path.GetTempPath(),
        "DroidLink.SafePathTests",
        "root");

    [Theory]
    [InlineData("", "")]
    [InlineData("a.txt", "a.txt")]
    [InlineData("a/b.txt", "a/b.txt")]
    [InlineData("/a/b.txt", "a/b.txt")]
    [InlineData("照片/2024.jpg", "照片/2024.jpg")]
    [InlineData("a//b.txt", "a/b.txt")]
    public void TryResolve_AcceptsPathsInsideRoot(string input, string expectedRelative)
    {
        var ok = SafePath.TryResolve(Root, input, out var fullPath, out var error);

        Assert.True(ok, error);
        Assert.Equal(
            Path.GetFullPath(Path.Combine(Root, expectedRelative.Replace('/', Path.DirectorySeparatorChar))),
            fullPath);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../secret.txt")]
    [InlineData("a/../../secret.txt")]
    [InlineData("..\\..\\windows\\system32")]
    [InlineData("/../secret.txt")]
    public void TryResolve_RejectsTraversal(string input)
    {
        var ok = SafePath.TryResolve(Root, input, out _, out var error);

        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("C:\\Windows\\notepad.exe")]
    [InlineData("C:/Windows/notepad.exe")]
    [InlineData("\\\\server\\share\\file.txt")]
    [InlineData("file.txt:stream")]
    public void TryResolve_RejectsAbsoluteAndAlternateStreams(string input)
    {
        Assert.False(SafePath.TryResolve(Root, input, out _, out _));
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("a/NUL.txt")]
    [InlineData("aux")]
    [InlineData("a/COM1.log")]
    public void TryResolve_RejectsReservedDeviceNames(string input)
    {
        Assert.False(SafePath.TryResolve(Root, input, out _, out _));
    }

    [Fact]
    public void TryResolve_RejectsBlankRoot()
    {
        Assert.False(SafePath.TryResolve("  ", "a.txt", out _, out var error));
        Assert.Contains("根目录", error);
    }

    [Fact]
    public void ToRelative_ReturnsForwardSlashPath()
    {
        var full = Path.Combine(Root, "照片", "a.jpg");

        Assert.Equal("照片/a.jpg", SafePath.ToRelative(Root, full));
    }

    [Fact]
    public void ToRelative_ReturnsEmptyOutsideRoot()
    {
        var outside = Path.Combine(Path.GetTempPath(), "elsewhere", "a.txt");

        Assert.Equal(string.Empty, SafePath.ToRelative(Root, outside));
    }
}
