using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace WuwatappoNative.Core;

public enum UpdateInstallKind
{
    /// <summary>Inno Setup 安装版，更新走 Setup 安装包。</summary>
    Installed,
    /// <summary>解压即用的便携版（单个 exe），更新走便携 zip 并替换自身。</summary>
    Portable,
}

/// <summary>
/// 判断当前进程是安装版还是便携版。同一个 exe 同时打进 Setup 和 portable zip，
/// 只能运行时判断：
///   - exe 所在目录与 Inno 卸载信息的 InstallLocation 一致，或同目录存在 unins*.exe → 安装版；
///   - 否则视为便携版。只有在目录可写时才允许便携版自替换更新。
/// 无法定位自身或判断异常时一律按安装版处理（走 Setup，不冒险改文件）。
/// </summary>
internal static class InstallModeDetector
{
    public const string AppExeName = "WuwatappoNative.exe";
    const string AppId = "{A7C3F6D2-5B1E-4E8A-9C2D-8F4B6A1D3E57}";
    const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppId + "_is1";

    static UpdateInstallKind? _cachedKind;
    static bool? _cachedCanAuto;

    public static string ResolveExePath()
    {
        string process = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(process) &&
            !string.Equals(Path.GetFileNameWithoutExtension(process), "dotnet", StringComparison.OrdinalIgnoreCase))
            return process;
        return Path.Combine(AppContext.BaseDirectory, AppExeName);
    }

    public static UpdateInstallKind Current => _cachedKind ??= Detect(ResolveExePath());

    public static string ModeName => Current == UpdateInstallKind.Portable ? "portable" : "installed";

    /// <summary>便携版能否自动替换自身；安装版更新是启动 Setup，不需要写程序目录。</summary>
    public static bool CanAutoInstall
    {
        get
        {
            if (Current != UpdateInstallKind.Portable) return true;
            return _cachedCanAuto ??= IsDirectoryWritable(Path.GetDirectoryName(ResolveExePath()));
        }
    }

    /// <summary>安装/更新前重新确认可写性，避免启动后目录权限变化导致缓存过期。</summary>
    public static bool CanAutoInstallFresh()
    {
        if (Current != UpdateInstallKind.Portable) return true;
        _cachedCanAuto = IsDirectoryWritable(Path.GetDirectoryName(ResolveExePath()));
        return _cachedCanAuto.Value;
    }

    internal static void ResetCache()
    {
        _cachedKind = null;
        _cachedCanAuto = null;
    }

    internal static UpdateInstallKind Detect(string exePath)
    {
        return Detect(exePath, ReadRegisteredInstallLocations());
    }

    internal static UpdateInstallKind Detect(string exePath, IEnumerable<string> registeredInstallLocations)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return UpdateInstallKind.Installed;
        string dir;
        try { dir = Path.GetDirectoryName(Path.GetFullPath(exePath)); }
        catch { return UpdateInstallKind.Installed; }
        if (string.IsNullOrWhiteSpace(dir)) return UpdateInstallKind.Installed;

        foreach (string location in registeredInstallLocations ?? Array.Empty<string>())
        {
            if (IsSameDirectory(dir, location)) return UpdateInstallKind.Installed;
        }
        if (HasUninstaller(dir)) return UpdateInstallKind.Installed;
        return UpdateInstallKind.Portable;
    }

    internal static bool IsSameDirectory(string left, string right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
        try
        {
            return string.Equals(NormalizeDirectory(left), NormalizeDirectory(right), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    static string NormalizeDirectory(string path)
    {
        string full = Path.GetFullPath(path.Trim());
        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    static bool HasUninstaller(string directory)
    {
        try
        {
            return Directory.Exists(directory) &&
                   Directory.EnumerateFiles(directory, "unins*.exe", SearchOption.TopDirectoryOnly).Any();
        }
        catch { return false; }
    }

    internal static List<string> ReadRegisteredInstallLocations()
    {
        var locations = new List<string>();
        var probes = new (RegistryHive Hive, RegistryView View)[]
        {
            (RegistryHive.CurrentUser, RegistryView.Registry64),
            (RegistryHive.CurrentUser, RegistryView.Registry32),
            (RegistryHive.LocalMachine, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry32),
        };
        foreach (var (hive, view) in probes)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var key = baseKey.OpenSubKey(UninstallKeyPath);
                if (key?.GetValue("InstallLocation") is string location && !string.IsNullOrWhiteSpace(location))
                    locations.Add(location);
            }
            catch
            {
                // 注册表不可读时保留其它探测结果；读不到就按便携规则继续判断。
            }
        }
        return locations;
    }

    internal static bool IsDirectoryWritable(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return false;
        string probe = Path.Combine(directory, ".wuwatappo-write-test-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
            }
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            try { if (File.Exists(probe)) File.Delete(probe); } catch { }
        }
    }
}
