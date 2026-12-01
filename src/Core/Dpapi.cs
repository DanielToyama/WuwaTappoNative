using System;
using System.Security.Cryptography;
using System.Text;

namespace WuwatappoNative.Core;

/// <summary>
/// 当前 Windows 用户作用域的 DPAPI 加解密。用于 ServerChan/Webhook URL 等含密钥的本地配置，
/// 换 Windows 用户或换机器后无法解密，这是预期行为。
/// </summary>
internal static class Dpapi
{
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("WuwatappoNative.ServerChan.v1");

    public static string Protect(string plainText)
    {
        if (string.IsNullOrEmpty(plainText)) return "";
        byte[] data = Encoding.UTF8.GetBytes(plainText);
        byte[] encrypted = ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(encrypted);
    }

    public static string Unprotect(string protectedBase64)
    {
        if (string.IsNullOrWhiteSpace(protectedBase64)) return "";
        byte[] encrypted = Convert.FromBase64String(protectedBase64);
        byte[] data = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(data);
    }
}
