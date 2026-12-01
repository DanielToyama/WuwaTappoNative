namespace WuwatappoNative.Net;

/// <summary>
/// 发往库洛域名时统一使用的客户端身份。官方客户端是 Tauri/Chromium 前端，
/// 这里保持一致，不再让版本清单检查单独暴露 WuwatappoNative 的 UA。
/// </summary>
internal static class KuroClientIdentity
{
    internal const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36";
}
