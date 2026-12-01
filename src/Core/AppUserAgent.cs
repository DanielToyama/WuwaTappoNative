using System;
using System.Text;

namespace WuwatappoNative.Core;

/// <summary>
/// 第三方接口统一 User-Agent。版本号去掉 +commit 元数据，避免 .NET/服务端日志出现无效或过长的 UA。
/// 服务端协议仍要求 Daniel_Lin/WuwatappoNative/... 前缀，因此调用方使用 TryAddWithoutValidation。
/// </summary>
internal static class AppUserAgent
{
    public static string Version { get; } = ReadVersion();

    public static string Native => "Daniel_Lin/WuwatappoNative/" + Version;

    static string ReadVersion()
    {
        var assembly = typeof(AppUserAgent).Assembly;
        var attr = (System.Reflection.AssemblyInformationalVersionAttribute[])assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false);
        string value = attr.Length > 0 ? attr[0].InformationalVersion : "";
        int plus = value.IndexOf('+');
        if (plus >= 0) value = value[..plus];
        value = value.Trim();
        if (value.Length > 0) return Sanitize(value);
        return assembly.GetName().Version?.ToString(3) ?? "0";
    }

    static string Sanitize(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            // HTTP product/version token 允许字母数字和 . - _ 等；其余字符替换为 -。
            sb.Append(char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '-');
        }
        return sb.Length > 48 ? sb.ToString(0, 48) : sb.ToString();
    }
}
