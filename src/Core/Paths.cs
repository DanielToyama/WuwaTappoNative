using System;
using System.IO;

namespace WuwatappoNative.Core;

/// <summary>应用与用户数据路径。运行目录只读，所有可写数据放 %LOCALAPPDATA%。</summary>
public static class Paths
{
    public static string AppDir { get; } = AppContext.BaseDirectory;
    static string _root;
    /// <summary>用户数据根目录。测试可临时改写；生产环境固定为 %LOCALAPPDATA%\WuwatappoNative。</summary>
    public static string Root
    {
        get => _root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WuwatappoNative");
        internal set => _root = string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value);
    }
    public static string CacheDir => Path.Combine(Root, "cache");
    public static string ImageCacheDir => Path.Combine(CacheDir, "images");
    /// <summary>主题背景图缓存；要求放在 cache 下，便于统一清理且避免 config 携带大图。</summary>
    public static string ThemeDir => Path.Combine(CacheDir, "theme");
    /// <summary>旧版主题图片目录，仅用于启动时迁移到 cache\theme。</summary>
    public static string LegacyThemeDir => Path.Combine(Root, "theme");
    public static string ConfigFile => Path.Combine(Root, "config.json");
    public static string StateFile => Path.Combine(Root, "state.json");
    /// <summary>安装器完成页写入的一次性选项（开机自启）；程序启动时读取后删除。</summary>
    public static string InstallerOptionsFile => Path.Combine(Root, "installer-options.txt");
    /// <summary>主题预设与轮换状态；独立 JSON，避免塞进 config 大字段。</summary>
    public static string ThemePresetFile => Path.Combine(Root, "theme_presets.json");
    /// <summary>按账号/区服隔离的点击账本，避免重启后未上报点击丢失。</summary>
    public static string ClickLedgerFile => Path.Combine(Root, "click_ledger.json");
    /// <summary>面板关闭期间领取到的宝箱奖励；下次打开面板时补进「最近获得」。</summary>
    public static string RecentChestFile => Path.Combine(Root, "recent_chests.json");
    /// <summary>社区排行榜匿名凭据、待上报状态与榜单缓存。</summary>
    public static string LeaderboardFile => Path.Combine(Root, "leaderboard.json");
    /// <summary>按账号隔离的开箱事件账本，用于欧气榜月度统计。</summary>
    public static string AcquisitionLedgerFile => Path.Combine(Root, "acquisition_ledger.json");
    /// <summary>ServerChan/Webhook 推送配置；URL 含密钥，使用 DPAPI 加密后单独保存。</summary>
    public static string ServerChanFile => Path.Combine(Root, "serverchan.json");
    /// <summary>多账号切换的登录态列表；token 使用 DPAPI 加密。</summary>
    public static string AccountsFile => Path.Combine(Root, "accounts.json");
    /// <summary>本机设备标识（device_id/device_name/platform），官方 1.0.7 设备会话使用；不含凭据。</summary>
    public static string LoginDeviceFile => Path.Combine(Root, "login_device.json");
    public static string UpdatesDir => Path.Combine(Root, "updates");
    /// <summary>日志根目录；按天滚动的 app/diag 日志和合成 JSONL 都放在这里。</summary>
    public static string LogsDir => Path.Combine(Root, "logs");
    /// <summary>合成快照目录。当前与 logs 同目录，单独暴露便于后续调整。</summary>
    public static string SynthLogsDir => LogsDir;
    /// <summary>诊断快照目录。当前与 logs 同目录，单独暴露便于后续调整。</summary>
    public static string DiagLogsDir => LogsDir;
    /// <summary>今天的 app 日志。跨天时属性会返回新日期文件。</summary>
    public static string CurrentAppLogFile => Path.Combine(LogsDir, "app-" + DateTime.Now.ToString("yyyy-MM-dd") + ".log");
    /// <summary>兼容旧引用：等价于当前 app 日志。</summary>
    public static string LogFile => CurrentAppLogFile;
    public static string CatalogCache => Path.Combine(CacheDir, "appearance_asset.json");
    public static string CatalogMeta => Path.Combine(CacheDir, "appearance_meta.json");
    public static string DefaultAssets => Path.Combine(AppDir, "assets", "default");
    public static string BundledCatalog => Path.Combine(AppDir, "data", "appearance_asset.json");
    public static string WwwRoot => Path.Combine(AppDir, "wwwroot");

    public static void EnsureDirs()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(CacheDir);
        Directory.CreateDirectory(ImageCacheDir);
        Directory.CreateDirectory(ThemeDir);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(SynthLogsDir);
        Directory.CreateDirectory(DiagLogsDir);
    }
}
