using System;
using System.IO;
using System.Threading.Tasks;

namespace WuwatappoNative.Core;

/// <summary>
/// 单文件发布会把运行文件解压到 %TEMP%\.net\&lt;应用名&gt;\&lt;hash&gt;\；
/// 升级后旧 hash 目录不会自动删除。启动时清掉除当前解压目录外的同级目录，
/// 避免便携版或安装版长期累积占用空间。
/// </summary>
internal static class BundleCacheCleaner
{
    internal static void CleanupObsoleteExtractionsAsync()
    {
        Task.Run(() =>
        {
            try
            {
                int deleted = CleanupObsoleteExtractions(AppContext.BaseDirectory);
                if (deleted > 0) Log.Write($"已清理 {deleted} 个旧版临时解压目录");
            }
            catch (Exception ex)
            {
                Log.Write("清理旧版临时解压目录失败：" + ex.Message);
            }
        });
    }

    /// <summary>返回删除的旧解压目录数量；当前目录、非单文件目录和删除失败项会保留。</summary>
    internal static int CleanupObsoleteExtractions(string currentBaseDirectory)
    {
        string current = TrimEnd(currentBaseDirectory);
        if (string.IsNullOrEmpty(current)) return 0;

        string bundleRoot = Path.GetDirectoryName(current);
        string netRoot = string.IsNullOrEmpty(bundleRoot) ? "" : Path.GetDirectoryName(bundleRoot);
        if (string.IsNullOrEmpty(bundleRoot) || string.IsNullOrEmpty(netRoot)) return 0;
        if (!string.Equals(Path.GetFileName(netRoot), ".net", StringComparison.OrdinalIgnoreCase)) return 0;

        string appName = typeof(BundleCacheCleaner).Assembly.GetName().Name ?? "";
        if (appName.Length == 0 ||
            !string.Equals(Path.GetFileName(bundleRoot), appName, StringComparison.OrdinalIgnoreCase))
            return 0;
        if (!Directory.Exists(bundleRoot)) return 0;

        int deleted = 0;
        foreach (string dir in Directory.EnumerateDirectories(bundleRoot))
        {
            string candidate = TrimEnd(dir);
            if (string.Equals(candidate, current, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                Directory.Delete(candidate, recursive: true);
                deleted++;
            }
            catch
            {
                // 目录可能仍被旧进程/杀毒软件占用，留到下次启动再试。
            }
        }
        return deleted;
    }

    static string TrimEnd(string path) =>
        (path ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
