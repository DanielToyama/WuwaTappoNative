using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace WuwatappoNative.Core;

/// <summary>
/// 便携版更新包（zip）的暂存与校验：只接受包内唯一、位于根目录的 WuwatappoNative.exe，
/// 解到 updates 下独立目录并校验版本高于当前程序，绝不改动其它文件。
/// </summary>
internal static class PortableUpdatePackage
{
    public static string ExtractStagedExe(string zipPath, string targetExePath)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            throw new UpdateDownloadException("便携版更新包不存在，请重新下载");
        if (string.IsNullOrWhiteSpace(targetExePath) || !File.Exists(targetExePath))
            throw new UpdateDownloadException("找不到当前程序文件，无法应用便携版更新");

        string stageRoot = Path.Combine(Paths.UpdatesDir, "portable-stage-" + Guid.NewGuid().ToString("N"));
        string stagedExe = Path.Combine(stageRoot, InstallModeDetector.AppExeName);
        try
        {
            Directory.CreateDirectory(stageRoot);
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                var entry = FindPayloadEntry(archive);
                if (entry == null)
                    throw new UpdateDownloadException("便携版更新包中缺少 " + InstallModeDetector.AppExeName);
                using var input = entry.Open();
                using (var output = new FileStream(stagedExe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: false))
                {
                    input.CopyTo(output);
                    output.Flush(true);
                }
                if (new FileInfo(stagedExe).Length <= 0 ||
                    (entry.Length > 0 && new FileInfo(stagedExe).Length != entry.Length))
                    throw new UpdateDownloadException("便携版更新包解压不完整，请重新下载");
            }
            ValidateStagedExe(stagedExe, targetExePath);
            return stagedExe;
        }
        catch
        {
            TryDeleteDirectory(stageRoot);
            throw;
        }
    }

    /// <summary>只认根目录下唯一的 WuwatappoNative.exe；带路径的同名项或重复项一律拒绝。</summary>
    internal static ZipArchiveEntry FindPayloadEntry(ZipArchive archive)
    {
        if (archive == null) return null;
        ZipArchiveEntry found = null;
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            if (!string.Equals(entry.FullName, InstallModeDetector.AppExeName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (found != null)
                throw new UpdateDownloadException("便携版更新包包含多个同名程序文件，已停止更新");
            found = entry;
        }
        return found;
    }

    internal static void ValidateStagedExe(string stagedExe, string targetExePath)
    {
        FileVersionInfo staged;
        FileVersionInfo current;
        try
        {
            staged = FileVersionInfo.GetVersionInfo(stagedExe);
            current = FileVersionInfo.GetVersionInfo(targetExePath);
        }
        catch (Exception ex)
        {
            throw new UpdateDownloadException("无法读取更新程序版本信息：" + ex.Message);
        }
        if (!IsOurApp(staged))
            throw new UpdateDownloadException("便携版更新包不是有效的 Wuwatappo Native 程序，已停止更新");
        if (!TryParseFileVersion(staged.FileVersion, out var stagedVersion) ||
            !TryParseFileVersion(current.FileVersion, out var currentVersion) ||
            stagedVersion <= currentVersion)
            throw new UpdateDownloadException(
                $"便携版更新包版本（{staged?.FileVersion ?? "未知"}）不高于当前版本（{current?.FileVersion ?? "未知"}），已停止更新");
    }

    internal static bool IsOurApp(FileVersionInfo info)
    {
        return info != null &&
               string.Equals((info.ProductName ?? "").Trim(), "Wuwatappo Native", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool TryParseFileVersion(string raw, out Version version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var match = Regex.Match(raw.Trim(), @"^\d+(?:\.\d+){1,3}");
        if (!match.Success) return false;
        try
        {
            version = Version.Parse(match.Value);
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static void TryDeleteDirectory(string directory)
    {
        try { if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
        catch { }
    }
}

/// <summary>
/// 便携版自替换：旧程序先启动暂存的新 exe（--apply-update），再退出；
/// 新 exe 等旧进程退出后，只替换目标目录里的 WuwatappoNative.exe，成功后重新启动它。
/// 任何一步失败都不改动目标文件；已经替换但启动失败时用备份还原。
/// </summary>
internal static class PortableUpdateApplier
{
    public const string ApplyArg = "--apply-update";
    const string TargetArg = "--target";
    const string WaitPidArg = "--wait-pid";
    const uint MoveFileReplaceExisting = 0x1;
    const uint MoveFileWriteThrough = 0x8;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool MoveFileEx(string existingFileName, string newFileName, uint flags);

    public static bool IsApplyInvocation(string[] args)
        => args != null && args.Length > 0 && string.Equals(args[0], ApplyArg, StringComparison.Ordinal);

    /// <summary>旧程序调用：启动暂存的新 exe 作为替换助手，并把自己的 PID 交给它等待。</summary>
    public static void Launch(string stagedExe, string targetExe)
    {
        if (string.IsNullOrWhiteSpace(stagedExe) || !File.Exists(stagedExe))
            throw new UpdateDownloadException("暂存的更新程序不存在，请重新下载");
        var psi = new ProcessStartInfo
        {
            FileName = stagedExe,
            WorkingDirectory = Path.GetDirectoryName(stagedExe) ?? "",
            UseShellExecute = false,
        };
        psi.ArgumentList.Add(ApplyArg);
        psi.ArgumentList.Add(TargetArg);
        psi.ArgumentList.Add(targetExe);
        psi.ArgumentList.Add(WaitPidArg);
        psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        try
        {
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            throw new UpdateDownloadException("无法启动便携版更新程序：" + ex.Message);
        }
    }

    public static void Run(string[] args)
    {
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
        }
        catch { }

        string target = ArgValue(args, TargetArg) ?? "";
        int waitPid = ParsePid(ArgValue(args, WaitPidArg));
        string backup = null;
        bool replaced = false;
        try
        {
            string self = Environment.ProcessPath ?? "";
            target = ValidateTarget(self, target);
            if (waitPid > 0) WaitForProcessExit(waitPid, TimeSpan.FromSeconds(90));
            WaitForSingleInstanceRelease(TimeSpan.FromSeconds(15));
            backup = ReplaceTarget(target, self);
            replaced = true;
            StartTarget(target);
            TryDelete(backup);
            Log.Write("便携版更新已应用：" + target + "（新版本 " + ReadFileVersion(target) + "）");
        }
        catch (Exception ex)
        {
            string error = ex.Message;
            try { Log.Write("便携版更新应用失败：" + ex); } catch { }
            if (replaced && !string.IsNullOrEmpty(backup))
            {
                try { RestoreBackup(backup, target); }
                catch (Exception restoreError)
                {
                    error += "；恢复旧版本失败：" + restoreError.Message;
                    try { Log.Write("便携版更新恢复旧版本失败：" + restoreError); } catch { }
                }
            }
            // 失败时把原程序重新拉起来，避免用户既没更新成功也没有程序可用。
            try
            {
                if (!string.IsNullOrEmpty(target) && File.Exists(target)) StartTarget(target);
            }
            catch { }
            ShowFailure(error);
            Environment.ExitCode = 1;
        }
    }

    /// <summary>
    /// 只接受与当前程序同名、确属 Wuwatappo Native、版本更高且不是链接的目标文件。
    /// 任何不符合都直接抛错，绝不尝试“猜”目标路径。
    /// </summary>
    internal static string ValidateTarget(string selfPath, string targetPath)
    {
        if (string.IsNullOrWhiteSpace(selfPath) || !File.Exists(selfPath))
            throw new InvalidOperationException("找不到更新程序文件，已取消替换");
        if (!string.Equals(Path.GetFileName(selfPath), InstallModeDetector.AppExeName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("更新程序文件名异常，已取消替换");
        if (string.IsNullOrWhiteSpace(targetPath))
            throw new InvalidOperationException("缺少要替换的目标程序路径，已取消替换");

        string target = Path.GetFullPath(targetPath.Trim());
        string targetDir = Path.GetDirectoryName(target) ?? "";
        if (!string.Equals(Path.GetFileName(target), InstallModeDetector.AppExeName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("目标文件不是 WuwatappoNative.exe，已取消替换");
        if (string.IsNullOrEmpty(targetDir) || !File.Exists(target))
            throw new InvalidOperationException("目标程序不存在，已取消替换");
        string selfDir = Path.GetDirectoryName(Path.GetFullPath(selfPath)) ?? "";
        if (InstallModeDetector.IsSameDirectory(selfDir, targetDir))
            throw new InvalidOperationException("更新程序与目标程序在同一目录，已取消替换");
        if (IsReparsePoint(selfPath) || IsReparsePoint(target) || IsReparsePoint(targetDir))
            throw new InvalidOperationException("程序路径包含链接，已取消替换");

        FileVersionInfo selfInfo;
        FileVersionInfo targetInfo;
        try
        {
            selfInfo = FileVersionInfo.GetVersionInfo(selfPath);
            targetInfo = FileVersionInfo.GetVersionInfo(target);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("无法读取程序版本信息，已取消替换：" + ex.Message);
        }
        if (!PortableUpdatePackage.IsOurApp(selfInfo) || !PortableUpdatePackage.IsOurApp(targetInfo))
            throw new InvalidOperationException("程序文件不是有效的 Wuwatappo Native，已取消替换");
        if (!PortableUpdatePackage.TryParseFileVersion(selfInfo.FileVersion, out var selfVersion) ||
            !PortableUpdatePackage.TryParseFileVersion(targetInfo.FileVersion, out var targetVersion) ||
            selfVersion <= targetVersion)
            throw new InvalidOperationException(
                $"更新包版本（{selfInfo.FileVersion}）不高于当前版本（{targetInfo.FileVersion}），已取消替换");
        return target;
    }

    static void WaitForProcessExit(int pid, TimeSpan timeout)
    {
        if (pid <= 0 || pid == Environment.ProcessId) return;
        var sw = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.HasExited) return;
            }
            catch (ArgumentException) { return; }
            catch (System.ComponentModel.Win32Exception) { }
            if (sw.Elapsed >= timeout)
                throw new InvalidOperationException("等待原程序退出超时，已取消替换");
            Thread.Sleep(150);
        }
    }

    static void WaitForSingleInstanceRelease(TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (SingleInstance.IsHeld() && sw.Elapsed < timeout) Thread.Sleep(150);
    }

    /// <summary>在目标目录生成临时副本并校验，再原子替换；失败时目标文件保持原样。</summary>
    static string ReplaceTarget(string target, string staged)
    {
        string dir = Path.GetDirectoryName(target) ?? "";
        string backup = Path.Combine(dir, "." + InstallModeDetector.AppExeName + ".old");
        string temp = Path.Combine(dir, "." + InstallModeDetector.AppExeName + ".new");
        TryDelete(temp);
        TryDelete(backup);
        try
        {
            File.Copy(staged, temp, overwrite: false);
            if (new FileInfo(temp).Length != new FileInfo(staged).Length || !SameSha256(staged, temp))
                throw new IOException("更新文件复制校验失败，已取消替换");
            try
            {
                File.Replace(temp, target, backup, ignoreMetadataErrors: true);
                return backup;
            }
            catch (Exception ex) when (ex is IOException || ex is PlatformNotSupportedException || ex is UnauthorizedAccessException)
            {
                // 部分文件系统（如 FAT/exFAT）不支持 ReplaceFile：先保留旧文件副本，再覆盖移动。
                try
                {
                    File.Copy(target, backup, overwrite: true);
                    if (!MoveFileEx(temp, target, MoveFileReplaceExisting | MoveFileWriteThrough))
                        throw new IOException("替换程序文件失败（Win32 " + Marshal.GetLastWin32Error() + "）", ex);
                    return backup;
                }
                catch
                {
                    TryDelete(temp);
                    TryDelete(backup);
                    throw;
                }
            }
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    static void RestoreBackup(string backup, string target)
    {
        if (string.IsNullOrEmpty(backup) || !File.Exists(backup)) return;
        try
        {
            File.Replace(backup, target, null, ignoreMetadataErrors: true);
            return;
        }
        catch (Exception ex) when (ex is IOException || ex is PlatformNotSupportedException || ex is UnauthorizedAccessException)
        {
        }
        if (!MoveFileEx(backup, target, MoveFileReplaceExisting | MoveFileWriteThrough))
            throw new IOException("恢复旧版本失败（Win32 " + Marshal.GetLastWin32Error() + "）");
    }

    static void StartTarget(string target)
    {
        var psi = new ProcessStartInfo
        {
            FileName = target,
            WorkingDirectory = Path.GetDirectoryName(target) ?? "",
            UseShellExecute = false,
        };
        Process.Start(psi);
    }

    static bool SameSha256(string left, string right)
    {
        try
        {
            string leftHash, rightHash;
            using (var stream = File.OpenRead(left)) leftHash = Convert.ToHexString(SHA256.HashData(stream));
            using (var stream = File.OpenRead(right)) rightHash = Convert.ToHexString(SHA256.HashData(stream));
            return string.Equals(leftHash, rightHash, StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    static void ShowFailure(string error)
    {
        try { Localization.SetLocale(ConfigStore.Load()?.Locale ?? "zh"); } catch { }
        string message = Localization.T("update.portableApplyFailed",
            "便携版更新未能应用，原程序已保留，请重新打开 Wuwatappo Native。") + "\n\n" + error;
        try
        {
            MessageBox.Show(message, Localization.T("update.portableApplyTitle", "Wuwatappo Native 更新"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch { }
    }

    static bool IsReparsePoint(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch { return false; }
    }

    static string ReadFileVersion(string path)
    {
        try { return FileVersionInfo.GetVersionInfo(path).FileVersion ?? ""; }
        catch { return ""; }
    }

    static string ArgValue(string[] args, string name)
    {
        if (args == null) return null;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        }
        return null;
    }

    static int ParsePid(string raw)
        => int.TryParse((raw ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid) && pid > 0
            ? pid
            : 0;

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
