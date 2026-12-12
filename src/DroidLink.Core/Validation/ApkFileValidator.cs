namespace DroidLink.Core.Validation;

public readonly record struct ValidationResult(bool IsValid, string? Error)
{
    public static ValidationResult Valid => new(true, null);

    public static ValidationResult Invalid(string error) => new(false, error);
}

/// <summary>安装前的本地 APK 校验规则。</summary>
public static class ApkFileValidator
{
    public const string Extension = ".apk";

    public static ValidationResult Validate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return ValidationResult.Invalid("请选择要安装的 APK 文件");
        }

        if (!File.Exists(path))
        {
            return ValidationResult.Invalid("文件不存在，请重新选择");
        }

        if (!string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase))
        {
            return ValidationResult.Invalid("仅支持 .apk 格式的安装包");
        }

        try
        {
            if (new FileInfo(path).Length == 0)
            {
                return ValidationResult.Invalid("APK 文件为空，无法安装");
            }
        }
        catch (IOException)
        {
            return ValidationResult.Invalid("无法读取该 APK 文件");
        }
        catch (UnauthorizedAccessException)
        {
            return ValidationResult.Invalid("没有读取该 APK 文件的权限");
        }

        return ValidationResult.Valid;
    }
}
