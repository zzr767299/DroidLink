using DroidLink.Core.Validation;

namespace DroidLink.Core.Tests;

public sealed class ApkFileValidatorTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "DroidLink.Core.Tests",
        Guid.NewGuid().ToString("N"));

    public ApkFileValidatorTests()
    {
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void Validate_ReturnsValid_ForNonEmptyApk()
    {
        var path = CreateFile("app.apk", 32);

        var result = ApkFileValidator.Validate(path);

        Assert.True(result.IsValid);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Validate_AcceptsUpperCaseExtension()
    {
        var path = CreateFile("APP.APK", 1);

        var result = ApkFileValidator.Validate(path);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_RejectsMissingFile()
    {
        var result = ApkFileValidator.Validate(Path.Combine(_directory, "missing.apk"));

        Assert.False(result.IsValid);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void Validate_RejectsNonApkExtension()
    {
        var path = CreateFile("app.zip", 10);

        var result = ApkFileValidator.Validate(path);

        Assert.False(result.IsValid);
        Assert.Contains(".apk", result.Error);
    }

    [Fact]
    public void Validate_RejectsEmptyFile()
    {
        var path = CreateFile("empty.apk", 0);

        var result = ApkFileValidator.Validate(path);

        Assert.False(result.IsValid);
        Assert.Contains("为空", result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_RejectsBlankInput(string? path)
    {
        var result = ApkFileValidator.Validate(path);

        Assert.False(result.IsValid);
    }

    public void Dispose()
    {
        TryDeleteDirectory(_directory);
    }

    private string CreateFile(string name, int bytes)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
