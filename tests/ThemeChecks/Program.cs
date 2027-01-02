using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using WuwatappoNative.Assets;
using WuwatappoNative.Core;
using WuwatappoNative.Net;
using WuwatappoNative.Pet;
using WuwatappoNative.Ui;

internal static class Program
{
    static int _checks;
    static string _root;

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            _root = Path.Combine(Path.GetTempPath(), "wuwa-themechecks-" + Guid.NewGuid().ToString("N"));
            Paths.Root = _root;
            Paths.EnsureDirs();
            Console.WriteLine("Theme checks use isolated data root: " + _root);

            CheckBottomBarColors();
            CheckBarIconContrast();
            CheckBarVisibilityAndHotkeys();
            CheckLoggedOutStrip();
            CheckSleepingPetForm();
            CheckBarClockColonSetting();
            CheckWidgets();
            CheckKeyboardMenuModes();
            CheckKeyboardTheme();
            CheckAccessoryTransform();
            CheckCompressionAndCache();
            CheckAtlasAliasResolution();
            CheckThemePresetPayloadMapping();
            CheckPresetsAndRotation();
            CheckLegacyPresetFile();
            CheckPresetReorderAndLastDelete();
            CheckOfficialBaseline();
            CheckCompatibilityGate();
            CheckOfflineRules();
            CheckUpdateRequiredPetForm();
            CheckUpdateRequiredWiring();
            CheckUpdateVersionOrdering();
            CheckUpdateFailureHandling();
            CheckUpdateCacheCleanup();
            CheckPortableUpdateSafety();
            CheckBundleCacheCleanup();
            CheckReleaseNotesLocalization();
            CheckControllerProtocolExtensionWiring();
            CheckAuthStateBasics();
            CheckBusinessErrorMessages();
            CheckDeviceSession();
            CheckAnnouncementBoard();
            CheckAuthPauseDoesNotLeaveRoom();
            CheckAutoSynthResultPayload();
            CheckAutoSynthBackoffPolicy();
            CheckBagFetchPolicy();
            CheckRetryBackoff();
            CheckChestCooldownPolicy();
            CheckClickLedgerAndChestFixes();
            CheckLogRetention();
            CheckLegacyLogMigration();
            CheckSynthesisSnapshotSerialization();
            CheckPetZOrderGuard();
            CheckCatOrderScreenSelection();
            CheckPetMultiSelectBehavior();
            CheckPetGridLogic();
            CheckPetLayoutPlacement();
            CheckMainGridAndGameModeScale();
            CheckPetScalePlacement();
            CheckPetBarClickDragRegression();
            CheckRoomProtocol105();
            CheckFullscreenGameMode();
            CheckMirrorMode();
            CheckPerfOptimizations();
            CheckKuroClientUserAgent();
            CheckHiddenMemberVisibility();
            CheckForeignSessionCallback();
            CheckI18n();
            CheckAtlasRoleLabels();
            CheckCompanionPets();
            CheckAppearanceRotation();
            CheckTrayHideOtherPets();
            CheckContextMenuDismissBehavior();
            CheckRemoteBlink();
            CheckLeaderboard();
            CheckNewbieGuide();
            CheckInstallerOptions();
            CheckStarPrompt();
            CheckServerChan();
            CheckChestNotificationFilters();
            CheckAdvancedSynthRemoved();
            if (args.Length > 0 && File.Exists(args[0])) CheckExternalPresetFile(args[0]);

            Console.WriteLine($"PASS: {_checks} assertions.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            try { Paths.Root = null; } catch { }
            try { if (!string.IsNullOrEmpty(_root) && Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
        }
    }

    static void Assert(bool condition, string message)
    {
        ++_checks;
        if (!condition) throw new InvalidOperationException(message);
    }

    static void CheckBottomBarColors()
    {
        var cfg = new Settings
        {
            ThemeAccentColor = "#3366CC",
            ThemeFontColor = "#8E5E43",
            ThemeBarFollowStandard = false,
            ThemeBarColor = "#112233",
            ThemeBarTextFollowTheme = false,
            ThemeBarTextColor = "#445566",
        };
        var custom = PetWindow.ResolveThemeBarColors(cfg);
        Assert(custom.bar == Color.FromArgb(0x11, 0x22, 0x33), "Custom bar color must be used exactly.");
        Assert(custom.text == Color.FromArgb(0x44, 0x55, 0x66), "Custom bar text color must be used exactly.");
        Assert(custom.accent == ColorTranslator.FromHtml("#3366CC"), "Bottom bar accent must still follow the theme accent.");

        cfg.ThemeBarFollowStandard = true;
        var standard = PetWindow.ResolveThemeBarColors(cfg);
        Assert(standard.bar != custom.bar, "Follow-standard mode must ignore the custom bar color.");
        Assert(standard.text != Color.FromArgb(0x44, 0x55, 0x66), "Follow-standard mode must ignore the custom text color.");

        cfg.ThemeFontColor = "#8E5E43";
        cfg.ThemeAdvanced = "{\"cream\":\"#101010\",\"ink\":\"#202020\"}";
        var advanced = PetWindow.ResolveThemeBarColors(cfg);
        Assert(advanced.text == Color.FromArgb(0x20, 0x20, 0x20),
            "Advanced ink override must reach the pet bar text color.");
        Assert(advanced.bar != standard.bar,
            "Advanced cream override must change the standard pet bar background.");

        // Real composer path: the custom color must reach the actual counter bar pixels.
        using var head = ArtTop(Color.FromArgb(210, 70, 130, 240));
        using var body = ArtTop(Color.FromArgb(200, 200, 70, 50));
        var frames = new PetFrames { Head1 = head, Head2 = head, Body1 = body, Body2 = body, Body3 = body };
        var info = new PetComposer.Info
        {
            Clicks = 123456,
            BarColor = custom.bar,
            BarTextColor = custom.text,
            BarAccentColor = custom.accent,
        };
        using var main = new Bitmap(272, 331, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(main, frames, 1, 1, info);
        var barPixel = main.GetPixel(PetComposer.CounterX + 5, PetComposer.InfoY + 16);
        Assert(barPixel.R == 0x11 && barPixel.G == 0x22 && barPixel.B == 0x33,
            $"Main pet bar pixel is {barPixel}, expected #112233.");

        // 底栏下方必须留出预渲染阴影边距，且底栏本体不能跟着 WindowH 一起变高。
        Assert(PetComposer.WindowH == PetComposer.InfoY + PetComposer.CounterH + PetComposer.StripShadowMargin,
            "Pet window height must reserve a transparent margin below the counter bar.");
        using var full = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(full, frames, 1, 1, info);
        int stripBottom = PetComposer.InfoY + PetComposer.CounterH;
        var stripShadow = full.GetPixel(PetComposer.CounterX + PetComposer.CounterW / 2, stripBottom + 2);
        var belowShadow = full.GetPixel(PetComposer.CounterX + PetComposer.CounterW / 2, PetComposer.WindowH - 1);
        Assert(stripShadow.A > 20,
            $"Counter bar must draw a pre-rendered shadow below its bottom edge, got {stripShadow}.");
        Assert(!(belowShadow.R == 0x11 && belowShadow.G == 0x22 && belowShadow.B == 0x33),
            "Counter bar fill must stop at InfoY + CounterH instead of extending into the shadow margin.");

        // Real RemoteCatWindow path: SetTheme must repaint the nickname pill with the same color.
        using var store = new AssetStore();
        var catalog = new Catalog();
        var loader = new PetImageLoader(catalog, store);
        var member = new RoomMember { Nickname = "Theme test" };
        using var remote = new RemoteCatWindow(member, loader, catalog, store);
        SetField(remote, "_frames", frames);
        SetField(remote, "_scale", 1f);
        SetField(remote, "_remoteNameScale", 1.0);
        remote.SetTheme(custom.bar, custom.text);
        using var remoteBitmap = new Bitmap(RemoteCatWindow.W, RemoteCatWindow.H, PixelFormat.Format32bppPArgb);
        remote.ComposeInto(remoteBitmap);
        var pillPixel = remoteBitmap.GetPixel(20, 320);
        Assert(pillPixel.R == 0x11 && pillPixel.G == 0x22 && pillPixel.B == 0x33,
            $"Remote nickname pill pixel is {pillPixel}, expected #112233.");
        var pillShadowPixel = remoteBitmap.GetPixel(100, 343);
        Assert(pillShadowPixel.A > 20,
            $"Remote nickname pill must draw a pre-rendered shadow below its bottom edge, got {pillShadowPixel}.");
        Console.WriteLine("PASS: bottom bar custom color reaches main PetComposer strip and RemoteCatWindow nickname pill.");
    }

    /// <summary>
    /// 底栏按钮图标不能直接使用浅色主题色：派生色必须在实际底栏背景上达到 3:1，
    /// 同时保留主题色相，并覆盖浅色/深色、标准/独立底栏、真实绘制、实时预览和主题预设路径。
    /// </summary>
    /// <summary>官方 1.0.7 设备休眠形态：闭眼帧 + 角色灰度化 + 左上角 Zzz，且缓存路径同步。</summary>
    static void CheckSleepingPetForm()
    {
        using var open = new Bitmap(PetComposer.CatSize, PetComposer.CatSize, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(open)) g.Clear(Color.FromArgb(255, 255, 0, 0));
        using var closed = new Bitmap(PetComposer.CatSize, PetComposer.CatSize, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(closed)) g.Clear(Color.FromArgb(255, 0, 255, 0));
        using var body = new Bitmap(PetComposer.CatSize, PetComposer.CatSize, PixelFormat.Format32bppPArgb);
        var frames = new PetFrames { Head1 = open, Head2 = closed, Body1 = body, Body2 = body, Body3 = body };

        var awakeInfo = new PetComposer.Info { Sleeping = false };
        using var awake = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(awake, frames, 1, 1, awakeInfo);
        var awakePixel = awake.GetPixel(PetComposer.CatX + PetComposer.CatSize / 2, PetComposer.CatY + PetComposer.CatSize / 2);
        Assert(awakePixel.R > 200 && awakePixel.G < 50 && awakePixel.B < 50,
            $"Awake pet must render the open-eye head (red), got {awakePixel}.");

        var sleepInfo = new PetComposer.Info { Sleeping = true, SleepingPhase = 0.25 };
        using var sleep = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(sleep, frames, 1, 1, sleepInfo);
        int pad = (int)PetComposer.SleepingContentPad;
        var sleepPixel = sleep.GetPixel(PetComposer.CatX + pad + PetComposer.CatSize / 2, PetComposer.CatY + PetComposer.CatSize / 2);
        Assert(Math.Abs(sleepPixel.R - sleepPixel.G) < 4 && Math.Abs(sleepPixel.G - sleepPixel.B) < 4,
            $"Sleeping pet character must be grayscale, got {sleepPixel}.");
        Assert(sleepPixel.R > 110 && sleepPixel.R < 190,
            $"Sleeping pet must use the closed-eye head frame before grayscale, got {sleepPixel}.");

        bool zzzFound = false;
        for (int y = PetComposer.CatY; y < Math.Min(sleep.Height, PetComposer.CatY + 55) && !zzzFound; y++)
        for (int x = PetComposer.CatX + pad; x < Math.Min(sleep.Width, PetComposer.CatX + pad + 75); x++)
        {
            var p = sleep.GetPixel(x, y);
            if (p.A > 150 && p.R > 215 && p.G > 215 && p.B > 215)
            {
                zzzFound = true;
                break;
            }
        }
        Assert(zzzFound, "Sleeping pet must draw the Zzz glyphs in the upper-left corner.");

        using var cached = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        using var cache = new PetComposer.FrameCache();
        PetComposer.ComposeInto(cached, frames, 1, 1, awakeInfo, cache);
        PetComposer.ComposeInto(cached, frames, 1, 1, sleepInfo, cache);
        var cachedSleepPixel = cached.GetPixel(PetComposer.CatX + pad + PetComposer.CatSize / 2, PetComposer.CatY + PetComposer.CatSize / 2);
        Assert(Math.Abs(cachedSleepPixel.R - cachedSleepPixel.G) < 4 && cachedSleepPixel.R > 110 && cachedSleepPixel.R < 190,
            "Cached pet composition must also apply the sleeping grayscale/closed-eye form.");

        // 休眠底栏：整块底板灰度化，激活按钮在横条正左侧且保留主题色（浅/深底栏文字对比度达标）。
        var sleepLayout = PetComposer.GetStripLayout(1f, true);
        var button = sleepLayout.ActivateButton;
        Assert(button.Right <= sleepLayout.Bar.X && sleepLayout.Bar.X - button.Right <= 8f && button.X + pad >= 0,
            $"Activate button must sit directly left of the sleeping bar inside the window, button={button}, bar={sleepLayout.Bar}.");
        var buttonColors = PetComposer.ActivateButtonColors(sleepInfo);
        var buttonPixel = sleep.GetPixel((int)Math.Round(button.Right + pad - 6), (int)Math.Round(button.Y + button.Height / 2));
        Assert(Math.Abs(buttonPixel.R - buttonColors.Fill.R) <= 3 && Math.Abs(buttonPixel.G - buttonColors.Fill.G) <= 3
               && Math.Abs(buttonPixel.B - buttonColors.Fill.B) <= 3,
            $"Sleeping bar must draw the activate button fill {buttonColors.Fill}, got {buttonPixel}.");
        Assert(buttonPixel.R > buttonPixel.B + 8,
            $"Activate button must keep the theme accent color instead of being grayscale, got {buttonPixel}.");
        var platePixel = sleep.GetPixel(sleepLayout.Bar.X + pad + 116, sleepLayout.Bar.Y + sleepLayout.Bar.Height / 2);
        Assert(platePixel.A > 200 && Math.Abs(platePixel.R - platePixel.G) < 4 && Math.Abs(platePixel.G - platePixel.B) < 4,
            $"Sleeping bottom plate must be grayscale, got {platePixel}.");
        var barLeftBefore = PetComposer.StripBounds(PetComposer.CounterBounds(1f), 1f);
        Assert(sleepLayout.Bar == barLeftBefore && sleepLayout.Keyboard == PetComposer.KeyboardRect,
            "Sleeping layout must not move the bar/keyboard relative to the character.");
        var lightButton = PetComposer.ActivateButtonColors(new PetComposer.Info
        {
            BarColor = Color.FromArgb(250, 240, 220),
            BarAccentColor = Color.FromArgb(220, 150, 70),
        });
        var darkButton = PetComposer.ActivateButtonColors(new PetComposer.Info
        {
            BarColor = Color.FromArgb(30, 35, 45),
            BarAccentColor = Color.FromArgb(240, 200, 120),
        });
        Assert(KeyboardTheme.ContrastRatio(lightButton.Text, lightButton.Fill) >= 3.0,
            $"Light-theme activate button text contrast is {KeyboardTheme.ContrastRatio(lightButton.Text, lightButton.Fill):F2}.");
        Assert(KeyboardTheme.ContrastRatio(darkButton.Text, darkButton.Fill) >= 3.0,
            $"Dark-theme activate button text contrast is {KeyboardTheme.ContrastRatio(darkButton.Text, darkButton.Fill):F2}.");
        Assert(lightButton.Fill != darkButton.Fill && lightButton.Text != darkButton.Text,
            "Activate button colors must follow the active theme bar/accent.");
        Console.WriteLine("PASS: sleeping pet form uses closed eyes, grayscale character, upper-left Zzz and a theme-aware activate button.");
    }

    static void CheckBarIconContrast()
    {
        var lightCfg = new Settings
        {
            ThemeAccentColor = "#FFF3DC",
            ThemeFontColor = "#8E5E43",
            ThemeBarFollowStandard = false,
            ThemeBarColor = "#FBF4E8",
            ThemeBarTextFollowTheme = false,
            ThemeBarTextColor = "#7A5B40",
        };
        var light = PetWindow.ResolveThemeBarPalette(lightCfg);
        Assert(light.accent == ColorTranslator.FromHtml("#FFF3DC"),
            "User theme accent must not be replaced by the derived icon color.");
        Assert(light.bar == ColorTranslator.FromHtml("#FBF4E8") && light.text == ColorTranslator.FromHtml("#7A5B40"),
            "Independent bottom bar background/text must keep the user values.");
        Assert(KeyboardTheme.ContrastRatio(light.icon, light.bar) >= 3.0,
            $"Light accent icon contrast is {KeyboardTheme.ContrastRatio(light.icon, light.bar):F2}, expected >= 3.0.");
        Assert(KeyboardTheme.ContrastRatio(light.iconMuted, light.bar) >= 3.0,
            $"Light accent muted icon contrast is {KeyboardTheme.ContrastRatio(light.iconMuted, light.bar):F2}, expected >= 3.0.");
        Assert(light.icon.GetBrightness() < light.accent.GetBrightness(),
            "Light theme accent on a light bar must be darkened for the icon.");
        Assert(HueDistance(light.icon, light.accent) <= 10,
            $"Warm icon must keep the theme hue, got {light.icon.GetHue():F1} vs {light.accent.GetHue():F1}.");

        // 标准主题底栏（默认奶油底 + 浅色主题色）同样不能把主题色直接当图标色。
        var standardLightCfg = new Settings { ThemeAccentColor = "#FFF3DC", ThemeFontColor = "#8E5E43" };
        var standardLight = PetWindow.ResolveThemeBarPalette(standardLightCfg);
        Assert(KeyboardTheme.ContrastRatio(standardLight.icon, standardLight.bar) >= 3.0,
            $"Standard light bar icon contrast is {KeyboardTheme.ContrastRatio(standardLight.icon, standardLight.bar):F2}, expected >= 3.0.");
        Assert(standardLight.icon.GetBrightness() < standardLight.accent.GetBrightness(),
            "Standard light bar must darken the light theme accent for icons.");

        // 冷色浅主题同样不能被固定成棕色。
        var coolCfg = new Settings
        {
            ThemeAccentColor = "#DCEBFF",
            ThemeFontColor = "#8E5E43",
            ThemeBarFollowStandard = false,
            ThemeBarColor = "#F5F9FF",
            ThemeBarTextFollowTheme = false,
            ThemeBarTextColor = "#5B6B80",
        };
        var cool = PetWindow.ResolveThemeBarPalette(coolCfg);
        Assert(KeyboardTheme.ContrastRatio(cool.icon, cool.bar) >= 3.0,
            $"Cool light icon contrast is {KeyboardTheme.ContrastRatio(cool.icon, cool.bar):F2}, expected >= 3.0.");
        Assert(cool.icon.B > cool.icon.R,
            "Cool light theme must derive a blue-leaning dark icon, not a fixed brown.");
        Assert(HueDistance(cool.icon, cool.accent) <= 10,
            $"Cool icon must keep the theme hue, got {cool.icon.GetHue():F1} vs {cool.accent.GetHue():F1}.");

        // 深色独立底栏：深色主题色必须向浅色方向提亮，不能继续变暗。
        var darkCfg = new Settings
        {
            ThemeAccentColor = "#223344",
            ThemeFontColor = "#8E5E43",
            ThemeBarFollowStandard = false,
            ThemeBarColor = "#101820",
            ThemeBarTextFollowTheme = false,
            ThemeBarTextColor = "#DCE6F2",
        };
        var dark = PetWindow.ResolveThemeBarPalette(darkCfg);
        Assert(KeyboardTheme.ContrastRatio(dark.icon, dark.bar) >= 3.0,
            $"Dark bar icon contrast is {KeyboardTheme.ContrastRatio(dark.icon, dark.bar):F2}, expected >= 3.0.");
        Assert(dark.icon.GetBrightness() > dark.accent.GetBrightness(),
            "Dark theme color on a dark bar must be lightened for the icon.");
        Assert(HueDistance(dark.icon, dark.accent) <= 10,
            $"Dark-bar icon must keep the theme hue, got {dark.icon.GetHue():F1} vs {dark.accent.GetHue():F1}.");

        // 标准主题底栏被高级 cream 调成深色时同样达标。
        var darkStandardCfg = new Settings
        {
            ThemeAccentColor = "#E7B77C",
            ThemeFontColor = "#8E5E43",
            ThemeBarFollowStandard = true,
            ThemeAdvanced = "{\"cream\":\"#101010\"}",
        };
        var darkStandard = PetWindow.ResolveThemeBarPalette(darkStandardCfg);
        Assert(KeyboardTheme.ContrastRatio(darkStandard.icon, darkStandard.bar) >= 3.0,
            "Dark advanced standard bar must keep the derived icon readable.");

        // 真实合成路径：键盘关闭/开启两种图标都要在底栏像素上达到 3:1。
        using (var offStrip = RenderPetStrip(light.bar, light.text, light.icon, light.iconMuted, keyboardOn: false))
        {
            var barPixel = offStrip.GetPixel(PetComposer.ToolbarX - 4, PetComposer.InfoY + 16);
            Assert(Near(barPixel, light.bar), $"Light bar pixel is {barPixel}, expected {light.bar}.");
            double kb = MaxIconContrast(offStrip, PetComposer.KeyboardRect, light.bar);
            double menu = MaxIconContrast(offStrip, PetComposer.MenuRect, light.bar);
            Assert(kb >= 3.0 && menu >= 3.0,
                $"Composed light bar icons must reach 3:1, got keyboard={kb:F2}, menu={menu:F2}.");
        }
        using (var onStrip = RenderPetStrip(light.bar, light.text, light.icon, light.iconMuted, keyboardOn: true))
        {
            double kb = MaxIconContrast(onStrip, PetComposer.KeyboardRect, light.bar);
            double menu = MaxIconContrast(onStrip, PetComposer.MenuRect, light.bar);
            Assert(kb >= 3.0 && menu >= 3.0,
                $"Composed light bar keyboard-on icons must reach 3:1, got keyboard={kb:F2}, menu={menu:F2}.");
        }
        // 兜底路径：调用方把未处理的浅色主题色直接塞进 Info，绘制端也必须产出可读图标。
        using (var rawStrip = RenderPetStrip(light.bar, light.text, light.accent, Color.Empty, keyboardOn: true))
        {
            double kb = MaxIconContrast(rawStrip, PetComposer.KeyboardRect, light.bar);
            double menu = MaxIconContrast(rawStrip, PetComposer.MenuRect, light.bar);
            Assert(kb >= 3.0 && menu >= 3.0,
                $"Draw-time icon guard must keep raw light accent readable, got keyboard={kb:F2}, menu={menu:F2}.");
        }

        // 实时预览：PreviewTheme 必须走同一套 ResolveThemeBarPalette，并把派生图标色带进预览缓存。
        var previewCfg = new Settings
        {
            ThemeAccentColor = "#FFF3DC",
            ThemeFontColor = "#8E5E43",
            ThemeBarFollowStandard = false,
            ThemeBarColor = "#FBF4E8",
            ThemeBarTextFollowTheme = false,
            ThemeBarTextColor = "#7A5B40",
        };
        var preview = PetWindow.ResolveThemeBarPalette(previewCfg);
        Assert(preview.accent == ColorTranslator.FromHtml("#FFF3DC") && preview.bar == ColorTranslator.FromHtml("#FBF4E8"),
            "Preview must keep the user accent and independent bar color.");
        Assert(KeyboardTheme.ContrastRatio(preview.icon, preview.bar) >= 3.0 &&
               KeyboardTheme.ContrastRatio(preview.iconMuted, preview.bar) >= 3.0,
            "Preview icons must stay readable on the preview bar.");
        using (var previewStrip = RenderPetStrip(preview.bar, preview.text, preview.icon, preview.iconMuted, keyboardOn: false))
        {
            Assert(MaxIconContrast(previewStrip, PetComposer.KeyboardRect, preview.bar) >= 3.0 &&
                   MaxIconContrast(previewStrip, PetComposer.MenuRect, preview.bar) >= 3.0,
                "Preview strip icons must reach 3:1 on the preview bar.");
        }
        string petSource = ReadRepoSource("src", "Pet", "PetWindow.cs");
        Assert(Regex.IsMatch(petSource,
                @"public\s+void\s+PreviewTheme\(Settings\s+preview\)[\s\S]*?ResolveThemeBarPalette\(preview\);[\s\S]*?_themePreview\s*=\s*theme;"),
            "PreviewTheme must resolve the preview palette and store it for BuildInfo.");
        Assert(petSource.Contains("BarAccentColor = barIconColor") &&
               petSource.Contains("BarAccentMutedColor = barIconMutedColor"),
            "BuildInfo must pass the derived icon colors into PetComposer.");

        // 主题预设：应用浅色预设后仍要得到同一套可读图标色。
        string presetFile = Path.Combine(_root, "theme_presets_icon.json");
        var presetCfg = new Settings
        {
            ThemeAccentColor = "#FFF3DC",
            ThemeFontColor = "#8E5E43",
            ThemeBarFollowStandard = false,
            ThemeBarColor = "#FBF4E8",
            ThemeBarTextFollowTheme = false,
            ThemeBarTextColor = "#7A5B40",
        };
        using (var manager = new ThemePresetManager(presetCfg, presetFile))
        {
            var preset = manager.SaveCurrent("Light icon");
            presetCfg.ThemeAccentColor = "#101820";
            presetCfg.ThemeBarColor = "#101820";
            manager.Apply(preset.Id);
            var applied = PetWindow.ResolveThemeBarPalette(presetCfg);
            Assert(applied.accent == ColorTranslator.FromHtml("#FFF3DC") &&
                   applied.bar == ColorTranslator.FromHtml("#FBF4E8"),
                "Applying a theme preset must restore the saved light accent/bar.");
            Assert(KeyboardTheme.ContrastRatio(applied.icon, applied.bar) >= 3.0 &&
                   KeyboardTheme.ContrastRatio(applied.iconMuted, applied.bar) >= 3.0,
                "Theme preset application must keep bar icons readable.");
        }

        Console.WriteLine("PASS: bar icon contrast (light/dark/standard/independent/preset) >= 3:1 with hue preserved.");
        Console.WriteLine("PASS: real PetComposer strip and live PreviewTheme paths draw readable keyboard/menu icons.");
    }

    static void CheckBarVisibilityAndHotkeys()
    {
        // 默认全部关闭；三个底栏快捷键默认必须为空，不能占用任何默认键位。
        var defaults = new Settings();
        Assert(!defaults.HideMainBar && !defaults.HideRemoteBars && !defaults.SeparateBarHotkeys,
            "Bar visibility and separate-hotkey switches must default to false.");
        string[] barActions = { "barToggle", "barToggleMain", "barToggleRemote" };
        foreach (string id in barActions)
        {
            Assert(Hotkeys.Actions.Any(a => a.Id == id), "Missing hotkey action: " + id);
            Assert(Hotkeys.DefaultFor(id) == "", $"Default hotkey for {id} must be empty.");
        }
        var defaultTable = Hotkeys.FromSettings(null);
        foreach (string id in barActions)
            Assert(defaultTable[id] == "", $"FromSettings must leave {id} unbound by default.");

        // 单/双模式只筛选当前启用的动作；另一模式的绑定原样保留。
        var saved = new Dictionary<string, string>
        {
            ["barToggle"] = "Ctrl+Alt+B",
            ["barToggleMain"] = "Ctrl+Alt+M",
            ["barToggleRemote"] = "Ctrl+Alt+R",
        };
        var all = Hotkeys.FromSettings(saved);
        Assert(all["barToggle"] == "Ctrl+Alt+B" && all["barToggleMain"] == "Ctrl+Alt+M" &&
               all["barToggleRemote"] == "Ctrl+Alt+R",
            "FromSettings must preserve all three bar bindings.");
        var single = Hotkeys.ActiveFromSettings(saved, false);
        Assert(single.ContainsKey("barToggle") && !single.ContainsKey("barToggleMain") &&
               !single.ContainsKey("barToggleRemote"),
            "Single mode must register only barToggle.");
        var separate = Hotkeys.ActiveFromSettings(saved, true);
        Assert(!separate.ContainsKey("barToggle") && separate.ContainsKey("barToggleMain") &&
               separate.ContainsKey("barToggleRemote"),
            "Separate mode must register only barToggleMain/barToggleRemote.");

        var merged = Hotkeys.Merge(saved, new Dictionary<string, string> { ["barToggle"] = "Ctrl+Alt+9" });
        var mergedTable = Hotkeys.FromSettings(merged);
        Assert(mergedTable["barToggle"] == "Ctrl+Alt+9" &&
               mergedTable["barToggleMain"] == "Ctrl+Alt+M" &&
               mergedTable["barToggleRemote"] == "Ctrl+Alt+R",
            "Saving one mode's visible rows must not clear the hidden mode bindings.");

        // 只检查当前激活动作：隐藏动作与 barToggle 同键不算冲突。
        var conflictTable = Hotkeys.FromSettings(new Dictionary<string, string>
        {
            ["barToggle"] = "Ctrl+Alt+B",
            ["barToggleMain"] = "Ctrl+Alt+B",
            ["barToggleRemote"] = "Ctrl+Alt+B",
        });
        Assert(Hotkeys.FindConflict(conflictTable, false) == null,
            "Hidden separate-mode bindings must not cause a conflict in single mode.");
        Assert(Hotkeys.FindConflict(conflictTable, true) != null,
            "Duplicate active separate-mode bindings must be rejected.");

        // 设置持久化。
        var cfg = new Settings
        {
            HideMainBar = true,
            HideRemoteBars = true,
            SeparateBarHotkeys = true,
            Hotkeys = new Dictionary<string, string>(saved),
        };
        ConfigStore.Save(cfg);
        var reloaded = ConfigStore.Load();
        Assert(reloaded.HideMainBar && reloaded.HideRemoteBars && reloaded.SeparateBarHotkeys,
            "Bar visibility/separate-hotkey settings must persist through config.json.");
        Assert(reloaded.Hotkeys["barToggleMain"] == "Ctrl+Alt+M" &&
               reloaded.Hotkeys["barToggleRemote"] == "Ctrl+Alt+R",
            "Bar hotkey bindings must persist through config.json.");

        // 主角底栏像素：显示时计数条不透明，隐藏时该区域透明而角色本体仍在。
        using var head = ArtTop(Color.FromArgb(255, 70, 130, 240));
        using var body = ArtTop(Color.FromArgb(255, 200, 70, 50));
        var frames = new PetFrames { Head1 = head, Head2 = head, Body1 = body, Body2 = body, Body3 = body };
        var showInfo = new PetComposer.Info { Clicks = 42, ShowBar = true };
        var hideInfo = new PetComposer.Info { Clicks = 42, ShowBar = false };
        int barX = PetComposer.CounterX + 5, barY = PetComposer.InfoY + 16;
        int catX = PetComposer.CatX + 100, catY = PetComposer.CatY + 10;

        using var mainVisible = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(mainVisible, frames, 1, 1, showInfo);
        Assert(mainVisible.GetPixel(barX, barY).A > 200, "Main bar must be painted when ShowBar=true.");
        Assert(mainVisible.GetPixel(catX, catY).A > 200, "Main character must stay visible with the bar shown.");

        using var mainHidden = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(mainHidden, frames, 1, 1, hideInfo);
        Assert(mainHidden.GetPixel(barX, barY).A < 20, "Main bar area must be transparent when ShowBar=false.");
        Assert(mainHidden.GetPixel(catX, catY).A > 200, "Main character must stay fully visible when the bar is hidden.");

        // 同一个 FrameCache 先画显示、再画隐藏、再画显示：不能复用旧底栏缓存。
        using (var cache = new PetComposer.FrameCache())
        {
            using var first = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
            using var hidden = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
            using var restored = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
            PetComposer.ComposeInto(first, frames, 1, 1, showInfo, cache);
            PetComposer.ComposeInto(hidden, frames, 1, 1, hideInfo, cache);
            PetComposer.ComposeInto(restored, frames, 1, 1, showInfo, cache);
            Assert(first.GetPixel(barX, barY).A > 200, "Cached first frame must show the main bar.");
            Assert(hidden.GetPixel(barX, barY).A < 20,
                "FrameCache must not reuse the visible bar bitmap when ShowBar turns false.");
            Assert(restored.GetPixel(barX, barY).A > 200,
                "FrameCache must redraw the main bar after ShowBar turns true again.");
        }

        // 远程昵称条像素：隐藏时 pill 透明、角色本体保留；缓存 key 必须包含该状态。
        using var store = new AssetStore();
        var catalog = new Catalog();
        var loader = new PetImageLoader(catalog, store);
        var member = new RoomMember { Nickname = "Bar test" };
        using var remote = new RemoteCatWindow(member, loader, catalog, store);
        SetField(remote, "_frames", frames);
        SetField(remote, "_scale", 1f);
        SetField(remote, "_remoteNameScale", 1.0);
        using var remoteVisible = new Bitmap(RemoteCatWindow.W, RemoteCatWindow.H, PixelFormat.Format32bppPArgb);
        remote.ComposeInto(remoteVisible);
        Assert(remoteVisible.GetPixel(20, 320).A > 200, "Remote nickname pill must be painted by default.");
        Assert(remoteVisible.GetPixel(100, 200).A > 200, "Remote character must be visible with the pill shown.");
        Assert(remoteVisible.GetPixel(100, 343).A > 20, "Remote nickname pill must draw its pre-rendered shadow below the bottom edge.");
        var cachedPillShadow = GetField<Bitmap>(remote, "_pillShadow");
        Assert(cachedPillShadow != null, "Remote nickname pill shadow must be cached on the window.");
        using (var remoteShadowAgain = new Bitmap(RemoteCatWindow.W, RemoteCatWindow.H, PixelFormat.Format32bppPArgb))
        {
            remote.ComposeInto(remoteShadowAgain);
            Assert(ReferenceEquals(cachedPillShadow, GetField<Bitmap>(remote, "_pillShadow")),
                "Remote nickname pill shadow must be reused instead of rebuilt every frame.");
        }

        remote.SetBarVisible(false);
        Assert(!remote.BarVisible, "SetBarVisible(false) must update the state.");
        using var remoteHidden = new Bitmap(RemoteCatWindow.W, RemoteCatWindow.H, PixelFormat.Format32bppPArgb);
        remote.ComposeInto(remoteHidden);
        Assert(remoteHidden.GetPixel(20, 320).A < 20, "Remote nickname pill must be transparent when hidden.");
        Assert(remoteHidden.GetPixel(100, 343).A < 20, "Hidden remote nickname bar must not leave its shadow behind.");
        Assert(remoteHidden.GetPixel(100, 200).A > 200, "Remote character must remain visible when the pill is hidden.");

        remote.SetBarVisible(true);
        using var remoteRestored = new Bitmap(RemoteCatWindow.W, RemoteCatWindow.H, PixelFormat.Format32bppPArgb);
        remote.ComposeInto(remoteRestored);
        Assert(remoteRestored.GetPixel(20, 320).A > 200,
            "Remote pill must return after SetBarVisible(true); stale _baseFrameKey cache suspected.");

        Console.WriteLine("PASS: bar visibility defaults, pixels, frame-cache invalidation, persistence and single/separate hotkey filtering.");
    }

    /// <summary>
    /// 桌面键盘右键菜单里鸣潮专属和音游模式必须常驻，点击直接切换 RhythmMode。
    /// </summary>
    static void CheckKeyboardMenuModes()
    {
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        Assert(pet.Contains("(\"wuwa\", Localization.T(\"tray.keyboardWuwa\"", StringComparison.Ordinal) &&
               pet.Contains("(\"rhythm\", Localization.T(\"tray.keyboardRhythm\"", StringComparison.Ordinal),
            "Desktop keyboard context menu must keep both Wuthering Waves and rhythm mode entries (localized labels).");
        Assert(!pet.Contains("subItem.Visible = !_cfg.RhythmMode", StringComparison.Ordinal) &&
               !pet.Contains("subItem.Visible = _cfg.RhythmMode", StringComparison.Ordinal),
            "Desktop keyboard menu must not hide Wuthering Waves/rhythm entries based on RhythmMode.");
        Assert(pet.Contains("if (k == \"wuwa\") _cfg.RhythmMode = false;", StringComparison.Ordinal) &&
               pet.Contains("else if (k == \"rhythm\") _cfg.RhythmMode = true;", StringComparison.Ordinal),
            "Selecting Wuthering Waves/rhythm mode from the menu must update RhythmMode as well as KeyboardMode.");
        Assert(!pet.Contains("mi.Text != \"桌面键盘\"", StringComparison.Ordinal) &&
               pet.Contains("subItem.Tag as string", StringComparison.Ordinal),
            "Keyboard menu checks must use stable Tag ids, not translated menu text.");
        Console.WriteLine("PASS: desktop keyboard menu keeps both 鸣潮专属 and 音游模式 entries.");
    }

    /// <summary>
    /// 登录态异常时计数条必须显示“未登录”而不是点击数；FrameCache 也要把该状态计入 key。
    /// </summary>
    static void CheckLoggedOutStrip()
    {
        using var head = ArtTop(Color.FromArgb(255, 70, 130, 240));
        using var body = ArtTop(Color.FromArgb(255, 200, 70, 50));
        var frames = new PetFrames { Head1 = head, Head2 = head, Body1 = body, Body2 = body, Body3 = body };
        var normal = new PetComposer.Info
        {
            Clicks = 42,
            BarColor = Color.White,
            BarTextColor = Color.Black,
            ShowLoggedOut = false,
        };
        var loggedOut = new PetComposer.Info
        {
            Clicks = 42,
            BarColor = Color.White,
            BarTextColor = Color.Black,
            ShowLoggedOut = true,
            LoggedOutColor = Color.FromArgb(200, 30, 30),
        };
        using var normalBmp = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        using var loggedOutBmp = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(normalBmp, frames, 1, 1, normal);
        PetComposer.ComposeInto(loggedOutBmp, frames, 1, 1, loggedOut);
        var textRect = new Rectangle(PetComposer.CounterX + 18, PetComposer.InfoY,
            PetComposer.CounterW - 18, PetComposer.CounterH);
        Assert(CountDifferentPixels(normalBmp, loggedOutBmp, textRect) > 30,
            "Logged-out strip must visibly replace the click count with the 未登录 label.");

        using var cache = new PetComposer.FrameCache();
        using var cachedNormal = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        using var cachedLoggedOut = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(cachedNormal, frames, 1, 1, normal, cache);
        PetComposer.ComposeInto(cachedLoggedOut, frames, 1, 1, loggedOut, cache);
        Assert(CountDifferentPixels(cachedNormal, cachedLoggedOut, textRect) > 30,
            "FrameCache must invalidate the strip when ShowLoggedOut changes.");
        Console.WriteLine("PASS: logged-out pet strip replaces the count and invalidates the frame cache.");
    }

    static void CheckBarClockColonSetting()
    {
        var defaults = new Settings();
        Assert(!defaults.BarClockNoBlink,
            "Colon blinking must stay enabled by default.");
        var even = new DateTime(2026, 12, 18, 9, 5, 0);
        var odd = new DateTime(2026, 12, 18, 9, 5, 1);
        Assert(PetWindow.FormatClockText(even, false) == "09:05"
                && PetWindow.FormatClockText(odd, false) == "09 05",
            "Default bar clock must blink the colon every other second.");
        Assert(PetWindow.FormatClockText(even, true) == "09:05"
                && PetWindow.FormatClockText(odd, true) == "09:05",
            "Steady colon mode must keep ':' visible on every second.");
        string config = ReadRepoSource("src", "Core", "Config.cs");
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string app = ReadRepoSource("wwwroot", "app.js");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        Assert(config.Contains("public bool BarClockNoBlink { get; set; }", StringComparison.Ordinal)
                && pet.Contains("FormatClockText(localNow, noBlink)", StringComparison.Ordinal)
                && pet.Contains("noBlink == _clockNoBlink", StringComparison.Ordinal)
                && panel.Contains("barClockNoBlink = _app.Cfg.BarClockNoBlink", StringComparison.Ordinal)
                && panel.Contains("case \"barClockNoBlink\":", StringComparison.Ordinal)
                && app.Contains("data-switch=\"barClockNoBlink\"", StringComparison.Ordinal)
                && app.Contains("settings.window.barClockNoBlink.title", StringComparison.Ordinal)
                && Regex.Matches(i18n, Regex.Escape("'settings.window.barClockNoBlink.title'")).Count == 2,
            "Bar clock colon steady switch must persist, apply, render and ship translations.");
        Console.WriteLine("PASS: bar clock colon steady setting and default blink stay wired.");
    }

    static void CheckWidgets()
    {
        const string url = "http://127.0.0.1:8765/widget";
        var cfg = new WidgetConfig
        {
            Url = url, Name = "Test", Enabled = true, Anchor = "bar", Width = 136, Height = 32,
            Refresh = 30, Trigger = "hover", Values = new() { ["color"] = "#445566" }
        };
        var saved = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(new Settings { Widgets = new[] { cfg } }));
        Assert(saved.Widgets.Single().Values["color"] == "#445566", "Widget config must round-trip.");
        Assert(WidgetClient.Local("file:///C:/tmp/widget") == null && WidgetClient.Local("http://example.org/") == null,
            "Only HTTP loopback sources are allowed.");

        static byte[] Png(int width, int height)
        {
            using var image = new Bitmap(width, height);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    image.SetPixel(x, y, Color.FromArgb(x * 7 % 256, y * 11 % 256, (x + y) * 13 % 256));
            using var stream = new MemoryStream();
            image.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
        string original = """
            {"version":1,"name":"Test","refresh":30,
             "views":{"compact":{"anchor":"bar","src":"/bar","width":136,"height":32}},
             "settings":[{"key":"color","label":"Color","type":"color","default":"#112233"}]}
            """;
        string manifestJson = original, query = null;
        byte[] png = Png(136, 32);
        bool conditional = false;
        var handler = new ScriptedHandler(request =>
        {
            if (request.RequestUri.AbsolutePath == "/widget") return JsonResponse(manifestJson);
            if (request.RequestUri.AbsolutePath == "/slow") throw new TaskCanceledException();
            query = request.RequestUri.Query;
            conditional = request.Headers.IfNoneMatch.ToString() == "\"v1\"";
            return conditional ? new HttpResponseMessage(HttpStatusCode.NotModified)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(png), Headers = { ETag = new("\"v1\"") } };
        });
        using var client = new WidgetClient(handler);
        WidgetManifest Manifest(string source = url) => client.ManifestAsync(source, default).GetAwaiter().GetResult();
        JsonNode Preview(WidgetConfig draft, WidgetTheme theme = default) =>
            JsonSerializer.SerializeToNode(client.PreviewAsync(url, draft, theme).GetAwaiter().GetResult());
        static void Reject(Action read, string message)
        {
            bool rejected = false;
            try { read(); } catch (Exception ex) when (WidgetClient.IsSourceError(ex)) { rejected = true; }
            Assert(rejected, message);
        }

        var manifest = Manifest();
        var size = new Size(102, 24);
        var uri = WidgetClient.ImageUri(cfg, manifest, manifest.Views.Compact, size, new WidgetTheme(Color.White, Color.Black, Color.Blue));
        WidgetImage Fetch(WidgetImage old = null, int opacity = 100) => client.ImageAsync(uri, size, opacity, old, default).GetAwaiter().GetResult();
        using var image = Fetch();
        Assert(image.Bitmap.Size == size && query.Contains("setting.color=%23445566") && query.Contains("accent=0000ff"),
            "Render request must carry the selected settings, size and theme.");
        Assert(new[] { new Point(101, 12), new Point(50, 23), new Point(0, 0) }.All(p => image.Bitmap.GetPixel(p.X, p.Y).A == 255),
            "A scaled opaque image must keep opaque edges.");
        Assert(Fetch(image) == null && conditional, "304 must reuse the frame without invalidation.");
        image.ETag = null;
        Assert(Fetch(image) == null && !conditional, "Identical PNGs without an ETag must reuse the frame.");
        using (var translucent = Fetch(opacity: 50))
            Assert(translucent.Bitmap.GetPixel(50, 12).A is 127 or 128, "Custom opacity must affect the decoded image.");
        png = Png(size.Width, size.Height);
        using (var exact = Fetch())
        using (var source = new Bitmap(new MemoryStream(png)))
            Assert(Enumerable.Range(0, size.Height).All(y => Enumerable.Range(0, size.Width)
                    .All(x => exact.Bitmap.GetPixel(x, y).ToArgb() == source.GetPixel(x, y).ToArgb())),
                "An image at the requested size must be shown pixel for pixel.");

        var draft = cfg with { Anchor = "overlay", Width = 100, Height = 28 };
        var preview = Preview(draft, new WidgetTheme(Color.FromArgb(32, 33, 36), Color.White, Color.Blue));
        Assert(preview["background"].GetValue<string>() == "#202124", "Preview must show the image on the bar color it was drawn for.");
        Assert(preview["manifest"]["settings"][0]["type"].GetValue<string>() == "color" && query.Contains("width=100&height=28")
                && query.Contains("setting.color=%23445566") && preview["png"].GetValue<string>().Length > 0,
            "Preview must render the same selected options as the pet.");
        var capped = WidgetClient.ImageUri(cfg, manifest, manifest.Views.Compact, new Size(2160, 1080), default);
        Assert(capped.Query.Contains("width=2048&height=1024"), "High-DPI requests must fit the PNG limit without stretching.");
        var updated = Preview(draft with { Values = new() { ["color"] = "old" } });
        Assert(updated["config"]["values"]["color"].GetValue<string>() == "#112233" && query.Contains("setting.color=%23112233"),
            "Changed settings must use the same default in the editor and the image request.");
        var moved = Preview(draft with { Url = "http://127.0.0.1:8766/widget", Enabled = false });
        Assert(moved["config"].Deserialize<WidgetConfig>(WidgetClient.Json) is
            { Url: url, Name: "Test", Enabled: false, Anchor: "bar", X: 57, Y: 128, Width: 136, Height: 32, Opacity: 100, Refresh: 30, Trigger: "off" },
            "A new address must start from its manifest and stay disabled.");
        Assert(Hotkeys.ActiveFromSettings(null, false)["widgetDetail"] == ""
                && Hotkeys.ActiveFromSettings(new() { ["widgetDetail"] = "Ctrl+Alt+W" }, true)["widgetDetail"] == "Ctrl+Alt+W",
            "Widget shortcut must be opt-in and independent of bar shortcut mode.");

        foreach (string invalid in new[]
        {
            """ "type":"range","max":10,"default":5 """,
            """ "type":"range","min":1,"max":10,"default":"05" """,
            """ "type":"boolean","default":"true" """,
            """ "type":"select","options":["null"],"default":null """
        })
        {
            manifestJson = original.Replace("\"type\":\"color\",\"default\":\"#112233\"", invalid);
            Reject(() => Manifest(), "Invalid setting declaration: " + invalid);
        }
        manifestJson = "\uFEFF" + original.Replace("/bar", "/bar?city=1").Replace(",\"width\":136,\"height\":32", "");
        var local = cfg with { Url = "http://localhost:8765/widget" };
        var simple = Manifest(local.Url);
        Assert(simple.Views.Compact is { Width: 136, Height: 32 }
                && WidgetClient.ImageUri(local, simple, simple.Views.Compact, size, default).Query.StartsWith("?city=1&width=102&"),
            "A bar image may omit its size and keep its own query, and the manifest may start with a BOM.");
        manifestJson = original.Replace("\"anchor\":\"bar\"", "\"anchor\":\"overlay\"");
        Assert(Manifest().Views.Compact is { X: 57, Y: 128 }, "An overlay without a position must sit above the head, centered on the bar.");
        manifestJson = original.Replace("/bar", "http://127.0.0.1:9999/bar");
        Reject(() => Manifest(), "Manifest must not redirect images to another local port.");
        manifestJson = original;
        png = Png(2049, 1);
        Reject(() => Fetch(), "Images wider than 2048 pixels must be rejected.");
        var failed = Preview(draft);
        Assert(failed["png"] == null && failed["error"] != null && failed["config"]["values"]["color"].GetValue<string>() == "#445566",
            "An image failure must keep the settings editable.");
        manifestJson = original.Replace("/bar", "/slow");
        Assert(Preview(draft)["error"].GetValue<string>() == Localization.T("widgets.timeout", "显示模块 10 秒内没有响应"),
            "A timeout must not be reported as an unreachable service.");
        Console.WriteLine("PASS: local widget protocol, settings, conditional requests and image limits.");
    }

    static int CountDifferentPixels(Bitmap left, Bitmap right, Rectangle area)
    {
        int count = 0;
        for (int y = Math.Max(0, area.Top); y < Math.Min(left.Height, area.Bottom); y++)
        {
            for (int x = Math.Max(0, area.Left); x < Math.Min(left.Width, area.Right); x++)
            {
                Color a = left.GetPixel(x, y);
                Color b = right.GetPixel(x, y);
                if (a.A != b.A || Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 24)
                    count++;
            }
        }
        return count;
    }

    static void CheckKeyboardTheme()
    {
        var warmCfg = new Settings { ThemeAccentColor = "#E7B77C", ThemeFontColor = "#8E5E43" };
        var coolCfg = new Settings { ThemeAccentColor = "#3366CC", ThemeFontColor = "#8E5E43" };
        var warm = KeyboardTheme.Resolve(warmCfg);
        var cool = KeyboardTheme.Resolve(coolCfg);
        AssertKeyToolbarContrast(warm, "Warm");
        AssertKeyToolbarContrast(cool, "Cool");
        AssertPadPressedContrast(warm, "Warm");
        AssertPadPressedContrast(cool, "Cool");

        // 浅色主题/低饱和主题：active 不再能直接当按下态，派生色必须仍与本体、扳机槽、摇杆槽有 3:1。
        var paleCfg = new Settings { ThemeAccentColor = "#F4EBDD", ThemeFontColor = "#8E5E43" };
        var pale = KeyboardTheme.Resolve(paleCfg);
        AssertKeyToolbarContrast(pale, "Pale standard");
        AssertPadPressedContrast(pale, "Pale standard");
        Assert(HueDistance(pale.PadPressed, pale.Active) <= 10,
            $"Pale standard pressed state must keep the theme hue, got {pale.PadPressed.GetHue():F1} vs {pale.Active.GetHue():F1}.");
        Assert(pale.PadPressed != pale.Active,
            "Pale standard PadPressed must be derived instead of reusing the too-light active color.");
        Assert(pale.KeyPressed != pale.Active && pale.ToolbarActive != pale.Active,
            "Pale standard key/toolbar pressed states must be derived instead of reusing the too-light active color.");

        var lowSatCfg = new Settings { ThemeAccentColor = "#B8B8B8", ThemeFontColor = "#8E5E43" };
        var lowSat = KeyboardTheme.Resolve(lowSatCfg);
        AssertKeyToolbarContrast(lowSat, "Low-saturation standard");
        AssertPadPressedContrast(lowSat, "Low-saturation standard");

        var paleIndependentCfg = new Settings
        {
            ThemeAccentColor = "#F2E9DD",
            ThemeFontColor = "#8E5E43",
            ThemeBarFollowStandard = false,
            ThemeBarColor = "#F7F3EC",
            ThemeBarTextFollowTheme = false,
            ThemeBarTextColor = "#3F3A34",
        };
        var paleIndependent = KeyboardTheme.Resolve(paleIndependentCfg);
        AssertKeyToolbarContrast(paleIndependent, "Pale independent");
        AssertPadPressedContrast(paleIndependent, "Pale independent");

        var darkIndependentCfg = new Settings
        {
            ThemeAccentColor = "#223344",
            ThemeFontColor = "#8E5E43",
            ThemeBarFollowStandard = false,
            ThemeBarColor = "#101820",
            ThemeBarTextFollowTheme = false,
            ThemeBarTextColor = "#F0F4F8",
        };
        var darkIndependent = KeyboardTheme.Resolve(darkIndependentCfg);
        AssertKeyToolbarContrast(darkIndependent, "Dark independent");
        AssertPadPressedContrast(darkIndependent, "Dark independent");
        Assert(darkIndependent.PadPressed.GetBrightness() > darkIndependent.PadBody.GetBrightness(),
            "Dark independent palette must lighten the pressed state instead of blending into the body.");

        Assert(warm.ToolbarBackground != cool.ToolbarBackground,
            "Toolbar background must follow the theme accent.");
        Assert(warm.ToolbarBorder != cool.ToolbarBorder, "Toolbar border must follow the theme accent.");
        Assert(warm.PlateTop != cool.PlateTop && warm.PlateBottom != cool.PlateBottom,
            "Keyboard plate gradient must follow the theme accent.");
        Assert(warm.KeyTop != cool.KeyTop && warm.KeyPressed != cool.KeyPressed,
            "Keycaps and pressed state must follow the theme accent.");
        Assert(warm.KeyShadow != cool.KeyShadow, "Keycap shadow must follow the theme accent.");
        Assert(warm.PadBody != cool.PadBody && warm.PadOutline != cool.PadOutline,
            "Controller body and outline must follow the theme accent.");
        Assert(warm.PadPressed != cool.PadPressed && warm.PadTriggerTrack != cool.PadTriggerTrack,
            "Controller pressed state and trigger track must follow the theme accent.");
        Assert(warm.LaneNumber != cool.LaneNumber, "Rhythm lane numbers must follow the theme accent.");

        // 文字必须和各自背景保持可读对比度（正常 / 按下 / 工具栏 / 手柄）。
        Assert(KeyboardTheme.ContrastRatio(warm.KeyText, warm.KeyTop) >= 3.0,
            $"Warm key text contrast too low: {KeyboardTheme.ContrastRatio(warm.KeyText, warm.KeyTop):F2}");
        Assert(KeyboardTheme.ContrastRatio(warm.KeyTextPressed, warm.KeyPressed) >= 3.0,
            $"Warm pressed key text contrast too low: {KeyboardTheme.ContrastRatio(warm.KeyTextPressed, warm.KeyPressed):F2}");
        Assert(KeyboardTheme.ContrastRatio(warm.ToolbarText, warm.ToolbarBackground) >= 3.0 &&
               KeyboardTheme.ContrastRatio(warm.ToolbarText, warm.ToolbarActive) >= 3.0,
            "Warm toolbar text must stay readable on normal and active buttons.");
        Assert(KeyboardTheme.ContrastRatio(warm.PadText, warm.PadBody) >= 3.0 &&
               KeyboardTheme.ContrastRatio(warm.PadText, warm.PadPressed) >= 3.0,
            "Warm controller text must stay readable on body and pressed states.");
        Assert(KeyboardTheme.ContrastRatio(cool.KeyText, cool.KeyTop) >= 3.0 &&
               KeyboardTheme.ContrastRatio(cool.PadText, cool.PadBody) >= 3.0,
            "Cool theme text must stay readable.");

        // 高级配色也可能给出深色底板 + 浅色文字，不能因为取色器值而丢可读性。
        var darkCfg = new Settings
        {
            ThemeAccentColor = "#3366CC",
            ThemeFontColor = "#8E5E43",
            ThemeAdvanced = "{\"cream\":\"#101010\",\"cream2\":\"#181818\",\"cream3\":\"#202020\"," +
                            "\"cream4\":\"#282828\",\"ink\":\"#F0F0F0\",\"active\":\"#445566\"," +
                            "\"border\":\"#8899AA\"}",
        };
        var dark = KeyboardTheme.Resolve(darkCfg);
        AssertKeyToolbarContrast(dark, "Dark advanced");
        AssertPadPressedContrast(dark, "Dark advanced");
        Assert(KeyboardTheme.ContrastRatio(dark.KeyText, dark.KeyTop) >= 3.0 &&
               KeyboardTheme.ContrastRatio(dark.KeyTextPressed, dark.KeyPressed) >= 3.0 &&
               KeyboardTheme.ContrastRatio(dark.ToolbarText, dark.ToolbarBackground) >= 3.0 &&
               KeyboardTheme.ContrastRatio(dark.PadText, dark.PadBody) >= 3.0,
            "Dark advanced palette must keep keyboard/controller text readable.");

        // 高级配色必须真正进入调色板，而不是仍用暖橙默认值。
        var advancedCfg = new Settings
        {
            ThemeAccentColor = "#3366CC",
            ThemeFontColor = "#8E5E43",
            ThemeAdvanced = "{\"cream\":\"#101820\",\"cream2\":\"#202830\",\"cream3\":\"#303840\"," +
                            "\"cream4\":\"#F0F4F8\",\"ink\":\"#1A1A1A\",\"inkStrong\":\"#000000\"," +
                            "\"active\":\"#C0D0E0\",\"border\":\"#405060\"}",
        };
        var advanced = KeyboardTheme.Resolve(advancedCfg);
        AssertKeyToolbarContrast(advanced, "Advanced palette");
        AssertPadPressedContrast(advanced, "Advanced palette");
        Assert(advanced.Cream == ColorTranslator.FromHtml("#101820"), "Advanced cream override was ignored.");
        Assert(advanced.Cream2 == ColorTranslator.FromHtml("#202830"), "Advanced cream2 override was ignored.");
        Assert(advanced.Cream3 == ColorTranslator.FromHtml("#303840"), "Advanced cream3 override was ignored.");
        Assert(advanced.Cream4 == ColorTranslator.FromHtml("#F0F4F8"), "Advanced cream4 override was ignored.");
        Assert(advanced.Ink == ColorTranslator.FromHtml("#1A1A1A"), "Advanced ink override was ignored.");
        Assert(advanced.InkStrong == Color.FromArgb(0, 0, 0), "Advanced inkStrong override was ignored.");
        Assert(advanced.Active == ColorTranslator.FromHtml("#C0D0E0"), "Advanced active override was ignored.");
        Assert(advanced.Border == ColorTranslator.FromHtml("#405060"), "Advanced border override was ignored.");

        // 用户填了独立字体色时以用户值为准，不再被 advanced ink 覆盖（与 PetWindow 一致）。
        var customFontCfg = new Settings
        {
            ThemeAccentColor = "#3366CC",
            ThemeFontColor = "#AA3300",
            ThemeAdvanced = "{\"ink\":\"#1A1A1A\"}",
        };
        Assert(KeyboardTheme.Resolve(customFontCfg).Ink == ColorTranslator.FromHtml("#AA3300"),
            "Explicit theme font color must win over advanced ink, matching PetWindow.");

        // 独立底栏配色：所有键盘窗口模式统一使用独立底栏色；跟随标准时回退面板主题。
        var customBarCfg = new Settings
        {
            ThemeAccentColor = "#E7B77C",
            ThemeFontColor = "#8E5E43",
            ThemeBarFollowStandard = false,
            ThemeBarColor = "#3366CC",
            ThemeBarTextFollowTheme = false,
            ThemeBarTextColor = "#DDEEFF",
        };
        var independent = KeyboardTheme.Resolve(customBarCfg);
        AssertKeyToolbarContrast(independent, "Independent custom bar");
        Assert(independent.Bar == ColorTranslator.FromHtml("#3366CC") &&
               independent.Accent == ColorTranslator.FromHtml("#3366CC"),
            "All keyboard window modes must use the independent bottom-bar accent exactly.");
        Assert(independent.Ink == ColorTranslator.FromHtml("#DDEEFF"),
            "All keyboard window modes must use the independent bottom-bar text color.");
        Assert(independent.KeyTop != warm.KeyTop && independent.PadBody != warm.PadBody &&
               independent.ToolbarBackground != warm.ToolbarBackground && independent.LaneNumber != warm.LaneNumber,
            "Independent bottom-bar colors must replace the panel palette for keyboard/rhythm/wuwa/controller.");
        Assert(independent.KeyTop.B > independent.KeyTop.R + 10 &&
               independent.PadBody.B > independent.PadBody.R + 10 &&
               independent.PadOutline.B > independent.PadOutline.R + 10 &&
               independent.PadPressed.B > independent.PadPressed.R + 10 &&
               independent.PadTriggerFill.B > independent.PadTriggerFill.R + 10,
            "Independent keyboard/gamepad body/outline/pressed/trigger must be blue-derived, not warm orange.");

        var followTextCfg = new Settings
        {
            ThemeAccentColor = "#E7B77C",
            ThemeFontColor = "#8E5E43",
            ThemeBarFollowStandard = false,
            ThemeBarColor = "#3366CC",
            ThemeBarTextFollowTheme = true,
            ThemeBarTextColor = "#DDEEFF",
        };
        var followTextPalette = KeyboardTheme.Resolve(followTextCfg);
        AssertKeyToolbarContrast(followTextPalette, "Independent theme-text bar");
        Assert(followTextPalette.Ink == warm.Ink,
            "All modes must follow the theme font when ThemeBarTextFollowTheme is enabled.");
        Assert(KeyboardTheme.ContrastRatio(followTextPalette.PadText, followTextPalette.PadBody) >= 3.0 &&
               KeyboardTheme.ContrastRatio(
                   followTextPalette.PadTextFor(followTextPalette.PadPressedFor(followTextPalette.PadBody)),
                   followTextPalette.PadPressedFor(followTextPalette.PadBody)) >= 3.0,
            "Theme-following text must remain readable on independent bar colors.");
        Assert(KeyboardTheme.ContrastRatio(independent.PadText, independent.PadBody) >= 3.0 &&
               KeyboardTheme.ContrastRatio(
                   independent.PadTextFor(independent.PadPressedFor(independent.PadBody)),
                   independent.PadPressedFor(independent.PadBody)) >= 3.0 &&
               KeyboardTheme.ContrastRatio(independent.PadFaceText, Color.FromArgb(252, 226, 156)) >= 3.0 &&
               KeyboardTheme.ContrastRatio(independent.PadFaceText, Color.FromArgb(214, 233, 248)) >= 3.0 &&
               KeyboardTheme.ContrastRatio(independent.PadFaceText, Color.FromArgb(250, 217, 212)) >= 3.0 &&
               KeyboardTheme.ContrastRatio(independent.PadFaceText, Color.FromArgb(215, 237, 208)) >= 3.0 &&
               KeyboardTheme.ContrastRatio(independent.ToolbarText, independent.ToolbarBackground) >= 3.0 &&
               KeyboardTheme.ContrastRatio(independent.ToolbarText, independent.ToolbarActive) >= 3.0,
            "Independent bottom-bar colors must keep keyboard/gamepad text readable.");

        // 跟随标准时必须回退到面板主题，包括普通键盘和手柄。
        var standardPalette = KeyboardTheme.Resolve(warmCfg);
        Assert(standardPalette.Accent == warm.Accent && standardPalette.KeyTop == warm.KeyTop &&
               standardPalette.PadBody == warm.PadBody && standardPalette.PadOutline == warm.PadOutline,
            "All modes must keep the panel palette when the bottom bar follows the standard theme.");

        // 真实绘制路径：不 Show 窗口，直接 DrawTo 到隔离位图，按像素验证三种模式。
        using var window = new KeyboardWindow();
        window.ApplyTheme(warmCfg);
        SetField(window, "_mode", KeyboardWindow.Mode.Letters);
        Invoke(window, "BuildLayout", KeyboardWindow.Mode.Letters);
        using var warmLetters = RenderKeyboard(window, 145);
        var warmKeyPixel = warmLetters.GetPixel(14, 40);
        Assert(Near(warmKeyPixel, warm.KeyTop), $"Warm letters key pixel is {warmKeyPixel}, expected {warm.KeyTop}.");

        // 底板下方必须有一条预渲染的软阴影，并且同一尺寸/主题下复用缓存。
        int visualHeight = window.LogicalHeightForCapture;
        using var warmShadow = RenderKeyboard(window, visualHeight);
        var shadowPixel = warmShadow.GetPixel(100, visualHeight - 6);
        Assert(shadowPixel.A > 20,
            $"Keyboard plate must draw a pre-rendered shadow below its bottom edge, got {shadowPixel}.");
        var cachedShadow = GetField<Bitmap>(window, "_plateShadow");
        using var warmShadowAgain = RenderKeyboard(window, visualHeight);
        Assert(ReferenceEquals(cachedShadow, GetField<Bitmap>(window, "_plateShadow")),
            "Keyboard plate shadow must be cached instead of rebuilt every frame.");

        window.ApplyTheme(coolCfg);
        using var coolLetters = RenderKeyboard(window, 145);
        var coolKeyPixel = coolLetters.GetPixel(14, 40);
        Assert(!Near(warmKeyPixel, coolKeyPixel),
            $"Letters key must change between themes, got {warmKeyPixel} and {coolKeyPixel}.");
        Assert(Near(coolKeyPixel, cool.KeyTop), $"Cool letters key pixel is {coolKeyPixel}, expected {cool.KeyTop}.");

        var down = GetField<HashSet<string>>(window, "_down");
        down.Add("Q");
        using var pressedLetters = RenderKeyboard(window, 145);
        var pressedKeyPixel = pressedLetters.GetPixel(14, 40);
        Assert(!Near(pressedKeyPixel, coolKeyPixel),
            $"Pressed key must be visibly different from idle, got {pressedKeyPixel} and {coolKeyPixel}.");
        Assert(Near(pressedKeyPixel, cool.KeyPressed),
            $"Pressed key pixel is {pressedKeyPixel}, expected {cool.KeyPressed}.");
        down.Clear();

        // 取色预览：PreviewTheme 立即生效，ClearThemePreview 恢复正式配置。
        window.ApplyTheme(warmCfg);
        window.PreviewTheme(coolCfg);
        using var previewLetters = RenderKeyboard(window, 145);
        Assert(Near(previewLetters.GetPixel(14, 40), cool.KeyTop), "Keyboard preview did not use preview colors.");
        window.ClearThemePreview();
        using var restoredLetters = RenderKeyboard(window, 145);
        Assert(Near(restoredLetters.GetPixel(14, 40), warm.KeyTop), "Clearing preview did not restore formal colors.");

        // 音游：同样按像素验证键帽和轨道文字随主题变化。
        window.ApplyTheme(warmCfg);
        SetField(window, "_mode", KeyboardWindow.Mode.Rhythm);
        Invoke(window, "BuildLayout", KeyboardWindow.Mode.Rhythm);
        using var warmRhythm = RenderKeyboard(window, 110);
        var warmRhythmPixel = warmRhythm.GetPixel(20, 48);
        Assert(Near(warmRhythmPixel, warm.KeyTop), $"Warm rhythm key pixel is {warmRhythmPixel}, expected {warm.KeyTop}.");

        window.ApplyTheme(coolCfg);
        using var coolRhythm = RenderKeyboard(window, 110);
        var coolRhythmPixel = coolRhythm.GetPixel(20, 48);
        Assert(!Near(warmRhythmPixel, coolRhythmPixel),
            $"Rhythm key must change between themes, got {warmRhythmPixel} and {coolRhythmPixel}.");
        Assert(cool.LaneNumber != warm.LaneNumber, "Rhythm lane number color must be theme-derived.");

        // 手柄：不连接也能渲染（这里注入连接状态），验证本体和 ABXY 按下态。
        SetField(window, "_padConnected", true);
        SetField(window, "_padButtons", (ushort)0);
        SetField(window, "_mode", KeyboardWindow.Mode.Controller);
        Invoke(window, "BuildLayout", KeyboardWindow.Mode.Controller);
        window.ApplyTheme(warmCfg);
        using var warmPad = RenderKeyboard(window, 180);
        var warmBodyPixel = warmPad.GetPixel(104, 107);
        Assert(Near(warmBodyPixel, warm.PadBody), $"Warm controller body pixel is {warmBodyPixel}, expected {warm.PadBody}.");
        var warmFacePixel = warmPad.GetPixel(137, 81);

        window.ApplyTheme(coolCfg);
        using var coolPad = RenderKeyboard(window, 180);
        var coolBodyPixel = coolPad.GetPixel(104, 107);
        Assert(!Near(warmBodyPixel, coolBodyPixel),
            $"Controller body must change between themes, got {warmBodyPixel} and {coolBodyPixel}.");
        Assert(Near(coolBodyPixel, cool.PadBody), $"Cool controller body pixel is {coolBodyPixel}, expected {cool.PadBody}.");

        // 浅色主题真实 DrawTo：D-pad、LB、Guide、Back、LS、LT 的按下区域必须实际出现 PadPressed。
        window.ApplyTheme(paleCfg);
        SetField(window, "_padButtons", (ushort)0);
        SetField(window, "_lt", (byte)0);
        Color paleFaceIdle;
        using (var paleIdlePad = RenderKeyboard(window, 180))
            paleFaceIdle = paleIdlePad.GetPixel(137, 81);
        SetField(window, "_padButtons", (ushort)(0x0001 | 0x0100 | 0x0400 | 0x0020 | 0x0040 | 0x1000));
        SetField(window, "_lt", (byte)255);
        using (var palePressedPad = RenderKeyboard(window, 180))
        {
            var regions = new (string Label, Rectangle Rect, Color Pressed)[]
            {
                ("D-pad", new Rectangle(40, 56, 34, 34), pale.PadPressedFor(pale.PadBody)),
                ("LB", new Rectangle(44, 40, 26, 10), pale.PadPressedFor(pale.PadBody)),
                ("Guide", new Rectangle(92, 58, 18, 18), pale.PadPressedFor(pale.PadBody)),
                ("Back", new Rectangle(84, 82, 10, 6), pale.PadPressedFor(pale.Cream2)),
                ("LS", new Rectangle(62, 104, 32, 32), pale.PadPressedFor(pale.PadStickCap)),
                ("LT", new Rectangle(42, 30, 30, 10), pale.PadPressedFor(pale.PadTriggerTrack)),
            };
            foreach (var (label, rect, pressed) in regions)
                Assert(RegionContainsColor(palePressedPad, rect, pressed),
                    $"Pale controller pressed {label} must be drawn with its readable pressed color ({pressed}).");
            var paleFacePressed = palePressedPad.GetPixel(137, 81);
            Assert(!Near(paleFaceIdle, paleFacePressed),
                $"Pale controller A button pressed state must be visible, got {paleFaceIdle} and {paleFacePressed}.");
        }
        SetField(window, "_padButtons", (ushort)0);
        SetField(window, "_lt", (byte)0);

        // 面板暖橙 + 独立底栏蓝：手柄、普通键盘、音游、鸣潮都必须使用蓝色。
        window.ApplyTheme(customBarCfg);
        using var independentPad = RenderKeyboard(window, 180);
        var independentBodyPixel = independentPad.GetPixel(104, 107);
        Assert(!Near(warmBodyPixel, independentBodyPixel),
            $"Independent palette must change the controller body, got {warmBodyPixel} and {independentBodyPixel}.");
        Assert(independentBodyPixel.B > independentBodyPixel.R + 10,
            $"Independent controller body pixel must be blue-derived, got {independentBodyPixel}.");
        Assert(Near(independentBodyPixel, independent.PadBody),
            $"Independent controller body pixel is {independentBodyPixel}, expected {independent.PadBody}.");

        var independentFacePixel = independentPad.GetPixel(137, 81);
        SetField(window, "_padButtons", (ushort)0x1000);
        using var independentPressedPad = RenderKeyboard(window, 180);
        var independentPressedFacePixel = independentPressedPad.GetPixel(137, 81);
        Assert(!Near(independentFacePixel, independentPressedFacePixel),
            $"Independent controller pressed state must be visible, got {independentFacePixel} and {independentPressedFacePixel}.");
        SetField(window, "_padButtons", (ushort)0);

        SetField(window, "_mode", KeyboardWindow.Mode.Letters);
        Invoke(window, "BuildLayout", KeyboardWindow.Mode.Letters);
        using var independentLetters = RenderKeyboard(window, 145);
        var independentKeyPixel = independentLetters.GetPixel(14, 40);
        Assert(Near(independentKeyPixel, independent.KeyTop),
            $"Letters must use the independent bar palette, got {independentKeyPixel}, expected {independent.KeyTop}.");
        Assert(independentKeyPixel.B > independentKeyPixel.R + 10,
            $"Independent letters key pixel must be blue-derived, got {independentKeyPixel}.");

        // 键盘预览：从面板主题拖到独立底栏色，再取消恢复正式面板主题。
        window.ApplyTheme(warmCfg);
        window.PreviewTheme(customBarCfg);
        using var independentPreviewLetters = RenderKeyboard(window, 145);
        Assert(Near(independentPreviewLetters.GetPixel(14, 40), independent.KeyTop),
            "Letters preview did not use the independent bottom-bar palette.");
        window.ClearThemePreview();
        using var independentRestoredLetters = RenderKeyboard(window, 145);
        Assert(Near(independentRestoredLetters.GetPixel(14, 40), warm.KeyTop),
            "Clearing letters preview did not restore the formal panel palette.");

        // 音游独立配色：键帽像素和轨道数字都要走独立底栏色。
        window.ApplyTheme(customBarCfg);
        SetField(window, "_mode", KeyboardWindow.Mode.Rhythm);
        Invoke(window, "BuildLayout", KeyboardWindow.Mode.Rhythm);
        using var independentRhythm = RenderKeyboard(window, 110);
        var independentRhythmPixel = independentRhythm.GetPixel(20, 48);
        Assert(Near(independentRhythmPixel, independent.KeyTop),
            $"Rhythm keys must use the independent bar palette, got {independentRhythmPixel}, expected {independent.KeyTop}.");
        Assert(independentRhythmPixel.B > independentRhythmPixel.R + 10,
            $"Independent rhythm key pixel must be blue-derived, got {independentRhythmPixel}.");

        // 鸣潮专属独立配色。
        SetField(window, "_mode", KeyboardWindow.Mode.Wuwa);
        Invoke(window, "BuildLayout", KeyboardWindow.Mode.Wuwa);
        using var independentWuwa = RenderKeyboard(window, 140);
        var independentWuwaPixel = independentWuwa.GetPixel(16, 40);
        Assert(Near(independentWuwaPixel, independent.KeyTop),
            $"Wuwa keys must use the independent bar palette, got {independentWuwaPixel}, expected {independent.KeyTop}.");
        Assert(independentWuwaPixel.B > independentWuwaPixel.R + 10,
            $"Independent Wuwa key pixel must be blue-derived, got {independentWuwaPixel}.");

        // 手柄预览同样使用独立配色，取消后恢复正式面板主题。
        SetField(window, "_mode", KeyboardWindow.Mode.Controller);
        Invoke(window, "BuildLayout", KeyboardWindow.Mode.Controller);
        window.ApplyTheme(warmCfg);
        window.PreviewTheme(customBarCfg);
        using var previewPad = RenderKeyboard(window, 180);
        Assert(Near(previewPad.GetPixel(104, 107), independent.PadBody),
            "Controller preview did not use the independent bottom-bar palette.");
        window.ClearThemePreview();
        using var restoredPad = RenderKeyboard(window, 180);
        Assert(Near(restoredPad.GetPixel(104, 107), warm.PadBody),
            "Clearing controller preview did not restore the formal panel palette.");

        SetField(window, "_padButtons", (ushort)0x1000);
        using var pressedPad = RenderKeyboard(window, 180);
        var pressedFacePixel = pressedPad.GetPixel(137, 81);
        Assert(!Near(warmFacePixel, pressedFacePixel),
            $"Controller A button pressed state must be visible, got {warmFacePixel} and {pressedFacePixel}.");
        SetField(window, "_padButtons", (ushort)0);

        // 独立浅色底栏：Letters / Wuwa / Rhythm 的按下键帽和工具栏选中态必须实际画出派生按下色。
        window.ApplyTheme(paleIndependentCfg);
        foreach (var (mode, key, height, rect) in new[]
        {
            (KeyboardWindow.Mode.Letters, "Q", 145, new Rectangle(12, 34, 14, 19)),
            (KeyboardWindow.Mode.Wuwa, "Q", 140, new Rectangle(10, 69, 33, 30)),
            (KeyboardWindow.Mode.Rhythm, "D", 110, new Rectangle(10, 36, 42, 42)),
        })
        {
            SetField(window, "_mode", mode);
            Invoke(window, "BuildLayout", mode);
            down.Clear();
            down.Add(key);
            using var pressed = RenderKeyboard(window, height);
            var expected = paleIndependent.KeyPressedFor(paleIndependent.KeyTop);
            Assert(RegionContainsColor(pressed, rect, expected),
                $"{mode} pressed key must use readable KeyPressedFor color ({expected}).");
            Assert(KeyboardTheme.ContrastRatio(expected, paleIndependent.KeyTop) >= 3.0,
                $"{mode} pressed key contrast is {KeyboardTheme.ContrastRatio(expected, paleIndependent.KeyTop):F2}, expected >= 3.0.");
        }
        down.Clear();
        SetField(window, "_mode", KeyboardWindow.Mode.Letters);
        Invoke(window, "BuildLayout", KeyboardWindow.Mode.Letters);
        using (var toolbar = RenderKeyboard(window, 145))
        {
            Assert(RegionContainsColor(toolbar, new Rectangle(2, 2, 44, 18), paleIndependent.ToolbarActive),
                "Toolbar selected background must use the derived ToolbarActive color.");
            Assert(KeyboardTheme.ContrastRatio(paleIndependent.ToolbarActive, paleIndependent.ToolbarBackground) >= 3.0,
                "Toolbar selected state must contrast with the toolbar background.");
        }

        Console.WriteLine("PASS: all modes (letters/wuwa/rhythm/controller) use independent bottom-bar colors; follow-standard falls back to panel palette.");
        Console.WriteLine("PASS: preview/restore and real DrawTo pixels verified for letters/rhythm/wuwa/controller.");
    }

    static Bitmap RenderKeyboard(KeyboardWindow window, int height)
    {
        var bitmap = new Bitmap(200, height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        window.DrawTo(g, new Rectangle(0, 0, 200, height));
        return bitmap;
    }

    static bool Near(Color a, Color b) =>
        Math.Abs(a.R - b.R) <= 8 && Math.Abs(a.G - b.G) <= 8 && Math.Abs(a.B - b.B) <= 8;

    static T GetField<T>(object target, string name)
    {
        var field = target.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (field == null) throw new InvalidOperationException("Field not found: " + name);
        return (T)field.GetValue(target);
    }

    static object Invoke(object target, string name, params object[] args)
    {
        var method = target.GetType().GetMethod(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (method == null) throw new InvalidOperationException("Method not found: " + name);
        return method.Invoke(target, args);
    }

    static Bitmap ArtTop(Color color)
    {
        var image = new Bitmap(200, 200, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(image);
        using var brush = new SolidBrush(color);
        // Only the upper half is opaque so the bottom HUD remains visible for pixel assertions.
        g.FillRectangle(brush, 0, 0, 200, 110);
        return image;
    }

    static Bitmap RenderPetStrip(Color bar, Color text, Color icon, Color iconMuted, bool keyboardOn)
    {
        using var head = ArtTop(Color.FromArgb(210, 70, 130, 240));
        using var body = ArtTop(Color.FromArgb(200, 200, 70, 50));
        var frames = new PetFrames { Head1 = head, Head2 = head, Body1 = body, Body2 = body, Body3 = body };
        var info = new PetComposer.Info
        {
            Clicks = 7,
            KeyboardOn = keyboardOn,
            BarColor = bar,
            BarTextColor = text,
            BarAccentColor = icon,
            BarAccentMutedColor = iconMuted,
        };
        var bitmap = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(bitmap, frames, 1, 1, info);
        return bitmap;
    }

    /// <summary>图标区域里与底栏背景差异最大的像素对比度；抗锯齿边缘不会高于实心描边像素。</summary>
    static double MaxIconContrast(Bitmap bitmap, Rectangle rect, Color background)
    {
        double max = 0;
        for (int y = rect.Top; y < rect.Bottom; y++)
        {
            for (int x = rect.Left; x < rect.Right; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.A < 240 || Near(pixel, background)) continue;
                max = Math.Max(max, KeyboardTheme.ContrastRatio(pixel, background));
            }
        }
        return max;
    }

    static double HueDistance(Color a, Color b)
    {
        double delta = Math.Abs(a.GetHue() - b.GetHue());
        return Math.Min(delta, 360 - delta);
    }

    static void AssertKeyToolbarContrast(KeyboardTheme theme, string label)
    {
        Assert(KeyboardTheme.ContrastRatio(theme.KeyPressed, theme.KeyTop) >= 3.0,
            $"{label}: KeyPressed vs KeyTop contrast is {KeyboardTheme.ContrastRatio(theme.KeyPressed, theme.KeyTop):F2}, expected >= 3.0.");
        var pressedKey = theme.KeyPressedFor(theme.KeyTop);
        Assert(KeyboardTheme.ContrastRatio(pressedKey, theme.KeyTop) >= 3.0,
            $"{label}: KeyPressedFor(KeyTop) contrast is {KeyboardTheme.ContrastRatio(pressedKey, theme.KeyTop):F2}, expected >= 3.0.");
        Assert(KeyboardTheme.ContrastRatio(theme.KeyTextPressedFor(pressedKey), pressedKey) >= 3.0,
            $"{label}: pressed key text must remain readable on the pressed keycap.");
        Assert(KeyboardTheme.ContrastRatio(theme.ToolbarActive, theme.ToolbarBackground) >= 3.0,
            $"{label}: ToolbarActive vs ToolbarBackground contrast is {KeyboardTheme.ContrastRatio(theme.ToolbarActive, theme.ToolbarBackground):F2}, expected >= 3.0.");
        Assert(KeyboardTheme.ContrastRatio(theme.ToolbarTextFor(theme.ToolbarActive), theme.ToolbarActive) >= 3.0 &&
               KeyboardTheme.ContrastRatio(theme.ToolbarTextFor(theme.ToolbarBackground), theme.ToolbarBackground) >= 3.0,
            $"{label}: toolbar text must remain readable on normal and selected backgrounds.");
        foreach (var (name, plate) in new[] { ("plate top", theme.PlateTop), ("plate bottom", theme.PlateBottom) })
        {
            var pressed = theme.KeyPressedFor(plate);
            Assert(KeyboardTheme.ContrastRatio(pressed, plate) >= 3.0,
                $"{label}: KeyPressedFor({name}) contrast is {KeyboardTheme.ContrastRatio(pressed, plate):F2}, expected >= 3.0.");
        }
    }

    static void AssertPadPressedContrast(KeyboardTheme theme, string label)
    {
        Assert(KeyboardTheme.ContrastRatio(theme.PadPressed, theme.PadBody) >= 3.0,
            $"{label}: PadPressed vs body contrast is {KeyboardTheme.ContrastRatio(theme.PadPressed, theme.PadBody):F2}, expected >= 3.0.");
        foreach (var (name, background) in new[]
        {
            ("body", theme.PadBody),
            ("trigger track", theme.PadTriggerTrack),
            ("stick well", theme.PadStickWell),
            ("stick cap", theme.PadStickCap),
            ("unpressed dash", theme.Cream2),
        })
        {
            var pressed = theme.PadPressedFor(background);
            double ratio = KeyboardTheme.ContrastRatio(pressed, background);
            Assert(ratio >= 3.0,
                $"{label}: PadPressedFor({name}) contrast is {ratio:F2}, expected >= 3.0.");
        }
        Assert(KeyboardTheme.ContrastRatio(theme.PadText, theme.PadBody) >= 3.0 &&
               KeyboardTheme.ContrastRatio(theme.PadText, theme.PadTriggerTrack) >= 3.0,
            $"{label}: PadText must remain readable on body and trigger track.");
        var pressedBody = theme.PadPressedFor(theme.PadBody);
        var pressedTrack = theme.PadPressedFor(theme.PadTriggerTrack);
        Assert(KeyboardTheme.ContrastRatio(theme.PadTextFor(pressedBody), pressedBody) >= 3.0 &&
               KeyboardTheme.ContrastRatio(theme.PadTextFor(pressedTrack), pressedTrack) >= 3.0,
            $"{label}: PadTextFor must remain readable on pressed body/trigger.");
        Assert(KeyboardTheme.ContrastRatio(theme.PadTriggerFill, theme.PadTriggerTrack) >= 3.0 &&
               KeyboardTheme.ContrastRatio(theme.PadTriggerFill, pressedTrack) >= 3.0,
            $"{label}: trigger progress fill must contrast with both track and pressed fill.");
        var pressedFaceA = PetWindow.BlendColor(Color.FromArgb(255, 215, 237, 208), theme.PadPressed, 0.45f);
        Assert(KeyboardTheme.ContrastRatio(theme.PadFaceTextFor(pressedFaceA), pressedFaceA) >= 3.0,
            $"{label}: ABXY label must stay readable on the pressed face color.");
    }

    static bool RegionContainsColor(Bitmap bitmap, Rectangle rect, Color target)
    {
        int left = Math.Max(0, rect.Left), top = Math.Max(0, rect.Top);
        int right = Math.Min(bitmap.Width, rect.Right), bottom = Math.Min(bitmap.Height, rect.Bottom);
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                if (Near(bitmap.GetPixel(x, y), target)) return true;
            }
        }
        return false;
    }

    static void CheckAccessoryTransform()
    {
        // 旧配置 [x,y] 必须补齐默认缩放 100 / 旋转 0。
        var legacy = AccessoryTransform.FromArray(new[] { 12, -7 });
        Assert(legacy.X == 12 && legacy.Y == -7 && legacy.ScalePercent == 100 && legacy.RotationDegrees == 0,
            $"Legacy [x,y] accessory offset decoded as {legacy}.");

        // 新配置的越界值统一收敛，0/负数缩放回退到默认值。
        var clamped = AccessoryTransform.FromArray(new[] { 999, -999, 500, -900 });
        Assert(clamped.X == 160 && clamped.Y == -160 && clamped.ScalePercent == 175 && clamped.RotationDegrees == -180,
            $"Accessory transform was not clamped: {clamped}.");
        var legacyOversize = AccessoryTransform.FromArray(new[] { 0, 0, 300, 0 });
        Assert(legacyOversize.ScalePercent == 175,
            $"Legacy 300% scale must clamp to the new symmetric maximum, got {legacyOversize.ScalePercent}%.");
        var invalidScale = AccessoryTransform.FromArray(new[] { 0, 0, 0, 0 });
        Assert(invalidScale.ScalePercent == 100 && invalidScale.RotationDegrees == 0,
            "Zero/negative scale must fall back to 100%.");
        var belowMin = AccessoryTransform.FromArray(new[] { 0, 0, 3, 0 });
        Assert(belowMin.ScalePercent == 25, "Scale below 25% must clamp to 25%.");

        // 原版只把角色皮肤顶层偏移应用到配件层：团团团团转系列（-5, 22）必须下移 22px。
        var series1002 = new AssetEntry { Id = 110, Type = "character_skin", OffsetX = -5, OffsetY = 22 };
        var accessoryEntry = new AssetEntry { Id = 7, Type = "accessory", OffsetX = 1, OffsetY = -3 };
        var resolved = PetImageLoader.ResolveAccessoryOffset(series1002, true, accessoryEntry);
        Assert(Math.Abs(resolved.X - (-5)) < 0.001 && Math.Abs(resolved.Y - 22) < 0.001,
            $"Accessory anchor must use the character skin offset (-5,22), got {resolved}.");
        var noSkin = PetImageLoader.ResolveAccessoryOffset(series1002, false, accessoryEntry);
        Assert(Math.Abs(noSkin.X - 1) < 0.001 && Math.Abs(noSkin.Y - (-3)) < 0.001,
            $"Accessory offset must fall back to the accessory entry when no real character skin frames are available, got {noSkin}.");

        using var clear = new Bitmap(200, 200, PixelFormat.Format32bppPArgb);
        using var dot = new Bitmap(200, 200, PixelFormat.Format32bppPArgb);
        using (var dg = Graphics.FromImage(dot))
        using (var red = new SolidBrush(Color.FromArgb(255, 220, 30, 30)))
            dg.FillRectangle(red, 90, 0, 20, 20);
        var frames = new PetFrames
        {
            Head1 = clear, Head2 = clear,
            Body1 = clear, Body2 = clear, Body3 = clear,
            Accessory = dot,
        };
        var info = new PetComposer.Info { AccScalePercent = 100, AccRotationDegrees = 0 };
        using var upright = new Bitmap(272, 331, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(upright, frames, 1, 1, info);
        var topPixel = upright.GetPixel(PetComposer.CatX + 100, PetComposer.CatY + 10);
        Assert(topPixel.A > 200 && topPixel.R > 150,
            $"Accessory top-center dot missing before rotation: {topPixel}.");

        // 皮肤偏移 22px 时配件必须整体下移，头和身体仍在原位。
        frames.AccOffsetX = -5;
        frames.AccOffsetY = 22;
        var skinInfo = new PetComposer.Info { AccScalePercent = 100, AccRotationDegrees = 0 };
        using var shifted = new Bitmap(272, 331, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(shifted, frames, 1, 1, skinInfo);
        var shiftedOld = shifted.GetPixel(PetComposer.CatX + 95, PetComposer.CatY + 10);
        var shiftedNew = shifted.GetPixel(PetComposer.CatX + 95, PetComposer.CatY + 32);
        Assert(shiftedOld.A < 20,
            $"Accessory must not stay at the old top position when the skin offset moves it down, got {shiftedOld}.");
        Assert(shiftedNew.A > 200 && shiftedNew.R > 150,
            $"Accessory should move down by the skin offset (22px), got {shiftedNew}.");

        // 用户本地微调仍应叠加在皮肤偏移之上：22 - 5 = 17px。
        skinInfo.AccOffsetY = -5;
        using var shiftedUser = new Bitmap(272, 331, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(shiftedUser, frames, 1, 1, skinInfo);
        var userIn = shiftedUser.GetPixel(PetComposer.CatX + 95, PetComposer.CatY + 19);
        var userOut = shiftedUser.GetPixel(PetComposer.CatX + 95, PetComposer.CatY + 40);
        Assert(userIn.A > 200 && userIn.R > 150,
            $"User offset must still compose on top of the skin offset (22 - 5 = 17px), got {userIn}.");
        Assert(userOut.A < 20,
            $"Combined user offset must not leave the accessory at the skin-only position, got {userOut}.");
        Assert(PetComposer.HitTestCat(frames, 1, 1, 95, 32, -5, 22, 100, 0),
            "Hit testing must follow the skin-offset accessory position.");
        frames.AccOffsetX = 0;
        frames.AccOffsetY = 0;

        // 旋转 90° 后同一点应转到右侧；坐标必须随 transform 变化。
        info.AccRotationDegrees = 90;
        using var rotated = new Bitmap(272, 331, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(rotated, frames, 1, 1, info);
        var oldPoint = rotated.GetPixel(PetComposer.CatX + 100, PetComposer.CatY + 10);
        var newPoint = rotated.GetPixel(PetComposer.CatX + 190, PetComposer.CatY + 100);
        Assert(oldPoint.A < 20, $"Original dot position should be empty after 90° rotation, got {oldPoint}.");
        Assert(newPoint.A > 200 && newPoint.R > 150,
            $"Dot should land at the rotated position, got {newPoint}.");

        // FrameCache 必须把缩放/旋转计入 key，否则沿用旧缓存不会重绘。
        using var cachedA = new Bitmap(272, 331, PixelFormat.Format32bppPArgb);
        using var cachedB = new Bitmap(272, 331, PixelFormat.Format32bppPArgb);
        using (var cache = new PetComposer.FrameCache())
        {
            var a = new PetComposer.Info { AccScalePercent = 100, AccRotationDegrees = 0 };
            var b = new PetComposer.Info { AccScalePercent = 50, AccRotationDegrees = 0 };
            PetComposer.ComposeInto(cachedA, frames, 1, 1, a, cache);
            PetComposer.ComposeInto(cachedB, frames, 1, 1, b, cache);
        }
        var cachedEdge = cachedB.GetPixel(PetComposer.CatX + 100, PetComposer.CatY + 10);
        Assert(cachedEdge.A < 20,
            $"FrameCache did not invalidate when scale changed; pixel={cachedEdge}.");

        using var cachedRot = new Bitmap(272, 331, PixelFormat.Format32bppPArgb);
        using (var cache = new PetComposer.FrameCache())
        {
            var r = new PetComposer.Info { AccScalePercent = 100, AccRotationDegrees = 90 };
            PetComposer.ComposeInto(cachedRot, frames, 1, 1, r, cache);
        }
        var cachedRotOld = cachedRot.GetPixel(PetComposer.CatX + 100, PetComposer.CatY + 10);
        var cachedRotNew = cachedRot.GetPixel(PetComposer.CatX + 190, PetComposer.CatY + 100);
        Assert(cachedRotOld.A < 20 && cachedRotNew.A > 200 && cachedRotNew.R > 150,
            $"FrameCache did not invalidate when rotation changed; old={cachedRotOld}, new={cachedRotNew}.");

        // 命中检测要跟随缩放：50% 时 5px 处已超出，60px 处仍应命中。
        using var full = new Bitmap(200, 200, PixelFormat.Format32bppPArgb);
        using (var fg = Graphics.FromImage(full))
        using (var red = new SolidBrush(Color.FromArgb(255, 220, 30, 30)))
            fg.FillRectangle(red, 0, 0, 200, 200);
        frames.Accessory = full;
        Assert(PetComposer.HitTestCat(frames, 1, 1, 100, 100, 0, 0, 100, 0),
            "Unscaled accessory center should hit.");
        Assert(!PetComposer.HitTestCat(frames, 1, 1, 5, 100, 0, 0, 50, 0),
            "50% scaled accessory must not hit its old outer edge.");
        Assert(PetComposer.HitTestCat(frames, 1, 1, 60, 100, 0, 0, 50, 0),
            "50% scaled accessory must hit inside the scaled rect.");

        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        string composer = ReadRepoSource("src", "Pet", "PetComposer.cs");
        string config = ReadRepoSource("src", "Core", "Config.cs");
        string web = ReadRepoSource("wwwroot", "app.js");
        Assert(composer.Contains("ResolveAccessoryOffset(skin, hasSkin, acc)", StringComparison.Ordinal),
            "Pet image loading must apply the character skin offset to the accessory anchor.");
        Assert(pet.Contains("AccessoryKey(characterId, accessoryId)", StringComparison.Ordinal)
                && pet.Contains("characterId + \":\" + accessoryId", StringComparison.Ordinal),
            "Accessory transforms must be keyed by character + accessory.");
        Assert(config.Contains("cfg.CharacterAssetId + \":\" + key", StringComparison.Ordinal),
            "Legacy accessory offsets must migrate to the current character key.");
        Assert(web.Contains("`${char}:${id}`", StringComparison.Ordinal),
            "Preset previews must read character-scoped accessory offsets.");
        Assert(web.Contains("charItem.offsetX", StringComparison.Ordinal)
                && web.Contains("charItem.offsetY", StringComparison.Ordinal),
            "Preset previews must use the character skin offset for the accessory anchor.");
        Console.WriteLine("PASS: accessory transform legacy compatibility, clamping, rendering, cache key and hit testing.");
    }

    static void CheckCompressionAndCache()
    {
        Assert(Paths.ThemeDir == Path.Combine(Paths.CacheDir, "theme"),
            "Theme images must live under %LOCALAPPDATA%/cache/theme.");
        byte[] png = NoisyPng(1600);
        Assert(png.Length > ThemeBackgroundStore.CompressThresholdBytes,
            $"Test PNG should be >4MB, actual {png.Length} bytes.");
        string dataUrl = "data:image/png;base64," + Convert.ToBase64String(png);
        string name = ThemeBackgroundStore.SaveDataUrl(dataUrl);
        string path = Path.Combine(ThemeBackgroundStore.Dir, name);
        Assert(File.Exists(path), "Compressed background file must exist in the theme cache directory.");
        Assert(name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase), "Over-4MB PNG must be transcoded to JPEG.");
        Assert(new FileInfo(path).Length <= ThemeBackgroundStore.CompressThresholdBytes,
            $"Compressed file is {new FileInfo(path).Length} bytes, expected <=4MB.");
        Assert(ThemeBackgroundStore.HasImage(name), "HasImage must resolve the compressed cache file.");
        Assert(ThemeBackgroundStore.DisplayUrl(name).StartsWith("https://wuwatappo.theme/", StringComparison.Ordinal),
            "Virtual-host URL must resolve for compressed cache files.");
        using (var check = Image.FromFile(path))
            Assert(check.Width <= 3840 && check.Height <= 3840, "Compressed image dimensions must be capped at 3840.");
        Console.WriteLine($"PASS: {png.Length / (1024 * 1024)}MB PNG compressed to {new FileInfo(path).Length / 1024}KB at {path}.");

        // Small images keep their format and still land in the same cache directory.
        byte[] small = TinyPng();
        string smallName = ThemeBackgroundStore.SaveDataUrl("data:image/png;base64," + Convert.ToBase64String(small));
        Assert(smallName.EndsWith(".png", StringComparison.OrdinalIgnoreCase), "Small PNG should stay PNG.");
        Assert(File.Exists(Path.Combine(ThemeBackgroundStore.Dir, smallName)), "Small image must be saved in cache.");

        // 系统文件选择器直接选中的图片也必须走同一套校验/压缩/落盘路径。
        string pickSource = Path.Combine(Path.GetTempPath(), "wuwa-theme-pick-" + Guid.NewGuid().ToString("N") + ".png");
        File.WriteAllBytes(pickSource, small);
        try
        {
            string pickedName = ThemeBackgroundStore.SaveFile(pickSource);
            Assert(pickedName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                   && File.Exists(Path.Combine(ThemeBackgroundStore.Dir, pickedName)),
                "SaveFile must save a small PNG into the theme cache.");
        }
        finally { try { File.Delete(pickSource); } catch { } }
        string pickText = Path.Combine(Path.GetTempPath(), "wuwa-theme-pick-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(pickText, "not an image");
        bool rejectedText = false;
        try { ThemeBackgroundStore.SaveFile(pickText); }
        catch (InvalidDataException) { rejectedText = true; }
        finally { try { File.Delete(pickText); } catch { } }
        Assert(rejectedText, "SaveFile must reject non-image extensions.");

        string orphan = ThemeBackgroundStore.SaveDataUrl("data:image/png;base64," + Convert.ToBase64String(TinyPng(2)));
        ThemeBackgroundStore.CleanupOrphans(new[] { smallName });
        Assert(!File.Exists(Path.Combine(ThemeBackgroundStore.Dir, orphan)), "Unreferenced theme file must be cleaned.");
        Assert(File.Exists(Path.Combine(ThemeBackgroundStore.Dir, smallName)), "Referenced theme file must be kept.");

        // Exercise the real theme.image.begin/chunk/commit path with a >4MB PNG payload.
        string uploadId = ThemeBackgroundStore.BeginUpload("image/png");
        string payload = Convert.ToBase64String(png);
        for (int offset = 0; offset < payload.Length; offset += 256 * 1024)
            ThemeBackgroundStore.AppendUpload(uploadId, payload.Substring(offset, Math.Min(256 * 1024, payload.Length - offset)));
        string chunkName = ThemeBackgroundStore.CommitUpload(uploadId);
        string chunkPath = Path.Combine(ThemeBackgroundStore.Dir, chunkName);
        Assert(File.Exists(chunkPath), "Chunk upload must commit to the theme cache.");
        Assert(chunkName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) &&
               new FileInfo(chunkPath).Length <= ThemeBackgroundStore.CompressThresholdBytes,
            "Chunk-uploaded >4MB image must be compressed before landing in the cache.");
        Console.WriteLine("PASS: theme.image chunk upload of >4MB image commits a compressed cache file.");
        Console.WriteLine("PASS: cache cleanup removes unreferenced files and keeps referenced files.");
    }

    static void CheckAtlasAliasResolution()
    {
        // 官方目录重排 id 后，旧图鉴接口的 1583/1584 要映射到新目录 3222/3225 并命中正片。
        var catalog = new Catalog();
        var root = JsonNode.Parse("""
        {
          "accessory": {
            "3223": { "url": "accessory/new-a.png", "offset_x": 0, "offset_y": 0 },
            "3224": { "url": "accessory/new-b.png", "offset_x": 0, "offset_y": 0 }
          },
          "accessory_atlas": {
            "3222": { "height_light_id": 3223, "url": "accessory_atlas/new-a.png" },
            "3225": { "height_light_id": 3224, "url": "accessory_atlas/new-b.png" }
          }
        }
        """);
        Invoke(catalog, "Parse", root);
        Assert(catalog.ResolveAtlasId("accessory_atlas", 1583) == 3222
               && catalog.ResolveAtlasId("accessory_atlas", 1584) == 3225,
            "Legacy atlas accessory ids 1583/1584 must alias to rekeyed catalog ids 3222/3225.");
        Assert(catalog.FindAtlas("accessory_atlas", 1583)?.HeightLightId == 3223
               && catalog.FindAtlas("accessory_atlas", 1584)?.HeightLightId == 3224,
            "Aliased atlas entries must resolve to the new main accessory ids.");
        Assert(catalog.AtlasThumb("accessory_atlas", 1583).EndsWith("accessory_atlas/new-a.png", StringComparison.Ordinal)
               && catalog.AtlasThumb("accessory_atlas", 1584).EndsWith("accessory_atlas/new-b.png", StringComparison.Ordinal),
            "Aliased atlas thumbnails must resolve to the rekeyed CDN images.");
        Assert(catalog.ResolveAtlasId("accessory_atlas", 3222) == 3222,
            "Current atlas ids must resolve unchanged.");
        Assert(catalog.ThumbUrl("accessory", "accessory_1108.png").EndsWith("accessory_atlas/accessory_1108.png", StringComparison.Ordinal),
            "Catalog thumbnail must fall back to asset_name CDN path when the atlas id is missing.");
        Assert(!catalog.IsAtlasUnresolved("accessory_atlas", 1583)
               && !catalog.IsAtlasUnresolved("accessory_atlas", 3222)
               && catalog.IsAtlasUnresolved("accessory_atlas", 1999)
               && catalog.IsAtlasUnresolved("emote_atlas", 1),
            "Atlas ids missing from both the catalog and AtlasIdAliases must be reported as unresolved.");
        string catalogSource = ReadRepoSource("src", "Assets", "Catalog.cs");
        Assert(catalogSource.Contains("图鉴警告：", StringComparison.Ordinal)
               && catalogSource.Contains("else if (IsAtlasUnresolved(type, id))", StringComparison.Ordinal),
            "Loading atlas names must log a warning for rows that no longer match the rekeyed catalog.");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        Assert(panel.Contains("_ownedAssetIdByName.TryGetValue(BagAssetKey(assetName), out long bagId)", StringComparison.Ordinal)
                && panel.Contains("if (string.IsNullOrEmpty(thumb)) thumb = _app.Catalog.ThumbUrl(baseType, assetName);", StringComparison.Ordinal),
            "Atlas loading must match owned items by asset_name and fall back to asset_name thumbnails.");
        Console.WriteLine("PASS: rekeyed official accessory atlas ids resolve, unresolved rows are skipped and reported.");
    }

    static void CheckThemePresetPayloadMapping()
    {
        var preset = new ThemePreset
        {
            Id = "legacy-id-1",
            Name = "说的是",
            AccentColor = "#454C73",
            FontColor = "#3A3D51",
            Advanced = "{\"ink\":\"#3a3d51\"}",
            BarFollowStandard = false,
            BarColor = "",
            BarTextFollowTheme = true,
            BarTextColor = "",
            BackgroundImage = "preset-test.jpg",
            BackgroundOpacity = 1,
            BackgroundBlur = 2,
            CreatedAtMs = 1794590997968,
        };
        var rotation = new ThemeRotationState
        {
            Enabled = true,
            IntervalMinutes = 45,
            CurrentPresetId = preset.Id,
            LastAppliedUtcMs = 1794591003992,
        };

        // 走真实 BootPayload 使用的映射函数和默认 JsonSerializer 路径。
        string json = JsonSerializer.Serialize(new
        {
            themePresets = PanelWindow.MapThemePresets(new[] { preset }),
            themeRotation = PanelWindow.MapThemeRotation(rotation),
        });
        using var doc = JsonDocument.Parse(json);
        var row = doc.RootElement.GetProperty("themePresets")[0];
        string[] expected = {
            "id", "name", "accentColor", "fontColor", "advanced", "barFollowStandard",
            "barColor", "barTextFollowTheme", "barTextColor", "backgroundImage",
            "backgroundImageSet", "backgroundOpacity", "backgroundBlur", "createdAtMs",
        };
        string[] actual = row.EnumerateObject().Select(p => p.Name).ToArray();
        Assert(actual.SequenceEqual(expected),
            "Boot themePresets keys must be camelCase, actual: " + string.Join(",", actual));
        Assert(row.GetProperty("id").GetString() == preset.Id, "Boot id must map from ThemePreset.Id.");
        Assert(row.GetProperty("name").GetString() == preset.Name, "Boot name must map from ThemePreset.Name.");
        Assert(row.GetProperty("createdAtMs").GetInt64() == preset.CreatedAtMs, "Boot createdAtMs must map from CreatedAtMs.");
        Assert(!row.TryGetProperty("Id", out _) && !row.TryGetProperty("Name", out _) &&
               !row.TryGetProperty("CreatedAtMs", out _),
            "Boot themePresets must not emit PascalCase keys.");
        var rot = doc.RootElement.GetProperty("themeRotation");
        Assert(rot.GetProperty("currentPresetId").GetString() == preset.Id, "Boot rotation currentPresetId must stay camelCase.");
        Assert(rot.GetProperty("lastAppliedMs").GetInt64() == rotation.LastAppliedUtcMs, "Boot rotation lastAppliedMs must stay camelCase.");

        // 保存/重命名命令返回的 preset 也复用同一个映射。
        string saveJson = JsonSerializer.Serialize(new { preset = PanelWindow.MapThemePreset(preset) });
        using var saveDoc = JsonDocument.Parse(saveJson);
        var saved = saveDoc.RootElement.GetProperty("preset");
        Assert(saved.GetProperty("id").GetString() == preset.Id && saved.GetProperty("name").GetString() == preset.Name,
            "theme.presets.save/rename response must keep the same camelCase contract.");
        Console.WriteLine("PASS: theme preset boot/save DTO keys are camelCase (id/name/createdAtMs).");
    }

    static void CheckLegacyPresetFile()
    {
        string file = Path.Combine(_root, "theme_presets-legacy.json");
        File.WriteAllText(file, """
        {
          "Schema": 1,
          "Presets": [
            {
              "Id": "legacy-a",
              "Name": "说的是",
              "AccentColor": "#454C73",
              "FontColor": "#3A3D51",
              "Advanced": "",
              "BarFollowStandard": false,
              "BarColor": "",
              "BarTextFollowTheme": true,
              "BarTextColor": "",
              "BackgroundImage": "",
              "BackgroundOpacity": 1,
              "BackgroundBlur": 2,
              "CreatedAtMs": 1794590997968
            },
            {
              "Id": "legacy-b",
              "Name": "是的是的是的",
              "AccentColor": "#454C73",
              "FontColor": "#3A3D51",
              "Advanced": "",
              "BarFollowStandard": false,
              "BarColor": "",
              "BarTextFollowTheme": true,
              "BarTextColor": "",
              "BackgroundImage": "",
              "BackgroundOpacity": 1,
              "BackgroundBlur": 2,
              "CreatedAtMs": 1794591003992
            }
          ],
          "Rotation": { "Enabled": false, "IntervalMinutes": 30, "CurrentPresetId": "", "LastAppliedUtcMs": 0 }
        }
        """);
        var cfg = new Settings();
        using (var manager = new ThemePresetManager(cfg, file))
        {
            Assert(manager.Presets.Count == 2, "Existing PascalCase theme_presets.json must load all presets.");
            Assert(manager.Presets[0].Name == "说的是" && manager.Presets[1].Name == "是的是的是的",
                "Existing preset names must survive loading.");
            Assert(!manager.Delete(""), "Delete with an empty id must fail instead of removing a preset.");
            Assert(manager.Presets.Count == 2, "Empty-id delete must not change the preset list.");
            Assert(manager.Delete("legacy-a"), "Deleting an existing legacy preset must succeed.");
            Assert(manager.Presets.Count == 1 && manager.Presets[0].Id == "legacy-b",
                "Deleted preset must disappear from the in-memory list immediately.");
        }
        string saved = File.ReadAllText(file);
        Assert(!saved.Contains("legacy-a", StringComparison.Ordinal), "Deleted preset id must be removed from theme_presets.json.");
        Assert(saved.Contains("legacy-b", StringComparison.Ordinal), "Unrelated preset must remain in theme_presets.json.");
        using (var restarted = new ThemePresetManager(cfg, file))
        {
            Assert(restarted.Presets.Count == 1 && restarted.Presets[0].Id == "legacy-b",
                "Deleted preset must not reappear after restart.");
            Assert(restarted.Presets[0].Name == "是的是的是的", "Remaining preset name must survive restart.");
        }
        Console.WriteLine("PASS: legacy PascalCase theme_presets.json loads, deletes and stays deleted after restart.");
    }

    static void CheckExternalPresetFile(string source)
    {
        string copy = Path.Combine(_root, "theme_presets-external.json");
        File.Copy(source, copy, true);
        var cfg = new Settings();
        string firstId;
        string firstName;
        int before;
        using (var manager = new ThemePresetManager(cfg, copy))
        {
            before = manager.Presets.Count;
            Assert(before > 0, "External theme preset file must contain at least one preset.");
            firstId = manager.Presets[0].Id;
            firstName = manager.Presets[0].Name;
            Assert(!string.IsNullOrWhiteSpace(firstName), "External preset name must load correctly.");
            Assert(manager.Delete(firstId), "Deleting a preset from the external file copy must succeed.");
        }
        string saved = File.ReadAllText(copy);
        Assert(!saved.Contains(firstId, StringComparison.Ordinal),
            "Deleted external preset id must be removed from the copied file.");
        using (var restarted = new ThemePresetManager(cfg, copy))
        {
            Assert(restarted.Presets.Count == before - 1 && !restarted.Presets.Any(p => p.Id == firstId),
                "Deleted external preset must stay deleted after restart.");
        }
        Console.WriteLine($"PASS: external theme_presets.json copy loaded {before} presets (first: {firstName}) and deleted one persistently.");
    }

    static void CheckPresetsAndRotation()
    {
        string backgroundA = ThemeBackgroundStore.SaveDataUrl("data:image/png;base64," + Convert.ToBase64String(TinyPng(3)));
        string backgroundB = ThemeBackgroundStore.SaveDataUrl("data:image/png;base64," + Convert.ToBase64String(TinyPng(4)));
        var cfg = new Settings
        {
            ThemeAccentColor = "#123456",
            ThemeFontColor = "#654321",
            ThemeAdvanced = "{\"ink\":\"#112233\"}",
            ThemeBarFollowStandard = false,
            ThemeBarColor = "#ABCDEF",
            ThemeBarTextFollowTheme = false,
            ThemeBarTextColor = "#123123",
            ThemeBackgroundImage = backgroundA,
            ThemeBackgroundOpacity = 0.4,
            ThemeBackgroundBlur = 8,
        };
        ConfigStore.Save(cfg);
        var reloadedCfg = ConfigStore.Load();
        Assert(!reloadedCfg.ThemeBarFollowStandard && reloadedCfg.ThemeBarColor == "#ABCDEF" &&
               !reloadedCfg.ThemeBarTextFollowTheme && reloadedCfg.ThemeBarTextColor == "#123123",
            "Bottom-bar independent colors must persist through config.json.");
        string presetFile = Path.Combine(_root, "theme_presets.json");

        ThemePreset presetA;
        string deletedPresetId = "";
        DateTime rotationBase;
        using (var manager = new ThemePresetManager(cfg, presetFile))
        {
            presetA = manager.SaveCurrent("A");
            Assert(presetA.BackgroundImage != backgroundA, "Preset must store an independent copy of the background image.");
            Assert(File.Exists(Path.Combine(ThemeBackgroundStore.Dir, presetA.BackgroundImage)), "Preset image copy must exist.");
            Assert(presetA.AccentColor == "#123456" && presetA.FontColor == "#654321", "Preset must capture accent/font colors.");
            Assert(!presetA.BarFollowStandard && presetA.BarColor == "#ABCDEF" && !presetA.BarTextFollowTheme && presetA.BarTextColor == "#123123",
                "Preset must capture independent bottom-bar settings.");
            Assert(presetA.BackgroundOpacity == 0.4 && presetA.BackgroundBlur == 8, "Preset must capture background opacity/blur.");

            cfg.ThemeAccentColor = "#AA5500";
            cfg.ThemeFontColor = "#223344";
            cfg.ThemeBackgroundImage = backgroundB;
            cfg.ThemeBarFollowStandard = true;
            var presetB = manager.SaveCurrent("B");
            deletedPresetId = presetB.Id;
            Assert(File.Exists(Path.Combine(ThemeBackgroundStore.Dir, presetA.BackgroundImage)),
                "Saving a new preset must not overwrite the previous preset's image.");
            Assert(presetB.BackgroundImage != backgroundB, "Second preset must also own its image copy.");

            manager.Apply(presetA.Id);
            Assert(cfg.ThemeAccentColor == "#123456" && cfg.ThemeFontColor == "#654321", "Apply must restore panel colors.");
            Assert(cfg.ThemeAdvanced == "{\"ink\":\"#112233\"}", "Apply must restore the advanced palette JSON.");
            Assert(cfg.ThemeBarColor == "#ABCDEF" && cfg.ThemeBarTextColor == "#123123" && !cfg.ThemeBarFollowStandard,
                "Apply must restore bottom-bar settings.");
            Assert(cfg.ThemeBackgroundImage == presetA.BackgroundImage, "Apply must restore the preset background image.");
            Assert(cfg.ThemeBackgroundOpacity == 0.4 && cfg.ThemeBackgroundBlur == 8, "Apply must restore background opacity/blur.");
            Assert(!File.Exists(Path.Combine(ThemeBackgroundStore.Dir, backgroundB)),
                "Switching preset must delete the previous current image once it is unreferenced.");
            Assert(File.Exists(Path.Combine(ThemeBackgroundStore.Dir, presetB.BackgroundImage)),
                "The next preset's independent image copy must remain after switching.");

            manager.Rename(presetA.Id, "A renamed");
            Assert(manager.Presets.First(p => p.Id == presetA.Id).Name == "A renamed", "Rename must update the preset name.");
            Assert(manager.Delete(presetB.Id), "Delete must remove the preset.");
            Assert(!File.Exists(Path.Combine(ThemeBackgroundStore.Dir, presetB.BackgroundImage)),
                "Deleting a preset must clean its exclusive image.");
            Assert(File.Exists(Path.Combine(ThemeBackgroundStore.Dir, presetA.BackgroundImage)),
                "Deleting another preset must keep the current/owned image.");

            var presetC = manager.SaveCurrent("C");
            var presetD = manager.SaveCurrent("D");
            manager.SetRotation(true, 1);
            Assert(manager.RotationTimerRunning, "Enabling rotation with presets must start the manager timer.");
            rotationBase = DateTime.UtcNow;
            var t0 = rotationBase;
            Assert(manager.CheckRotation(t0) == null, "Rotation must wait for the configured interval.");
            var first = manager.CheckRotation(t0.AddSeconds(61));
            Assert(first != null && first.Id == presetC.Id, "Rotation must advance from the current preset in list order.");
            var second = manager.CheckRotation(t0.AddSeconds(122));
            Assert(second != null && second.Id == presetD.Id, "Rotation must continue to the next preset.");
            var third = manager.CheckRotation(t0.AddSeconds(183));
            Assert(third != null && third.Id == presetA.Id, "Rotation must wrap to the first preset.");
            Assert(cfg.ThemeBarColor == "#ABCDEF", "Rotated preset must apply bottom-bar settings through the real apply path.");
        }

        string presetJson = File.ReadAllText(presetFile);
        Assert(presetJson.Length < 100_000, "Preset JSON must stay small.");
        Assert(!presetJson.Contains("data:image", StringComparison.OrdinalIgnoreCase), "Preset JSON must not embed image data URLs.");
        string configJson = File.ReadAllText(Paths.ConfigFile);
        Assert(!configJson.Contains("data:image", StringComparison.OrdinalIgnoreCase), "Config must never contain background data URLs.");
        Assert(configJson.Length < 100_000, "Config must stay small after presets/backgrounds.");

        using (var restarted = new ThemePresetManager(cfg, presetFile))
        {
            Assert(restarted.Rotation.Enabled && restarted.Rotation.IntervalMinutes == 1,
                "Rotation settings must survive a manager restart.");
            Assert(restarted.Rotation.CurrentPresetId == presetA.Id, "Current preset id must survive a manager restart.");
            Assert(!restarted.Presets.Any(p => p.Id == deletedPresetId), "Deleted preset must stay deleted after a manager restart.");
            restarted.Start();
            Assert(restarted.RotationTimerRunning, "Restarted manager must re-arm the rotation timer.");
            Assert(restarted.CheckRotation(rotationBase.AddSeconds(200)) == null,
                "Restart must preserve the last rotation time and not fire early.");
            var resumed = restarted.CheckRotation(rotationBase.AddSeconds(245));
            Assert(resumed != null, "Rotation must resume after restart when the interval has elapsed.");
            restarted.SetRotation(false, 1);
            Assert(!restarted.RotationTimerRunning, "Disabling rotation must stop the timer.");
        }

        string panelSource = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string appSource = ReadRepoSource("wwwroot", "app.js");
        Assert(panelSource.Contains("case \"presets.update\"", StringComparison.Ordinal)
                && panelSource.Contains("PutAsync(\"api/frontend/presets\"", StringComparison.Ordinal)
                && appSource.Contains("tryCall('presets.update'", StringComparison.Ordinal)
                && !appSource.Contains("presets.delete', { id: oldId }", StringComparison.Ordinal),
            "Editing a cloud preset must use the official PUT api/frontend/presets instead of delete + recreate.");
        Console.WriteLine("PASS: presets save/apply/rename/delete, independent images, rotation order and restart persistence.");
    }

    static byte[] NoisyPng(int size)
    {
        using var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[size * 4];
            var random = new Random(12345);
            for (int y = 0; y < size; y++)
            {
                random.NextBytes(row);
                for (int x = 3; x < row.Length; x += 4) row[x] = 255;
                Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, row.Length);
            }
        }
        finally { bitmap.UnlockBits(data); }
        using var output = new MemoryStream();
        bitmap.Save(output, ImageFormat.Png);
        return output.ToArray();
    }

    static byte[] TinyPng(int seed = 1)
    {
        using var bitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
            g.Clear(Color.FromArgb(255, 40 + seed, 80 + seed, 120 + seed));
        using var output = new MemoryStream();
        bitmap.Save(output, ImageFormat.Png);
        return output.ToArray();
    }

    static void CheckPresetReorderAndLastDelete()
    {
        string file = Path.Combine(_root, "theme_presets_reorder.json");
        var cfg = new Settings { ThemeAccentColor = "#336699", ThemeFontColor = "#223344" };
        using (var manager = new ThemePresetManager(cfg, file))
        {
            var a = manager.SaveCurrent("A");
            var b = manager.SaveCurrent("B");
            var c = manager.SaveCurrent("C");
            Assert(manager.Presets.Count == 3, "Three presets must be saved before reorder test.");
            Assert(manager.Move(c.Id, -1), "Moving a preset up must succeed.");
            Assert(manager.Presets[1].Id == c.Id, "Up must place the preset one slot earlier.");
            Assert(!manager.Move(a.Id, -1), "Moving the first preset up must be rejected.");
            var overwritten = manager.SaveCurrent("B renamed", b.Id);
            Assert(overwritten.Id == b.Id && manager.Presets.Count == 3,
                "Saving with an existing id must overwrite instead of creating a new preset.");

            manager.Apply(b.Id);
            Assert(manager.Rotation.CurrentPresetId == b.Id, "Applying a preset must mark it current.");
            Assert(manager.ClearCurrentPreset(), "Manual theme changes must be able to clear the current marker.");
            Assert(manager.Rotation.CurrentPresetId == "", "Clearing the current marker must persist.");

            manager.SetRotation(true, 15);
            Assert(manager.RotationTimerRunning, "Rotation must run with presets present.");
            Assert(manager.Delete(a.Id) && manager.Delete(b.Id) && manager.Delete(c.Id), "All presets must delete.");
            Assert(!manager.Rotation.Enabled, "Deleting the last preset must disable rotation.");
            Assert(!manager.RotationTimerRunning, "Deleting the last preset must stop the rotation timer.");
        }
        using (var restarted = new ThemePresetManager(cfg, file))
        {
            Assert(restarted.Presets.Count == 0, "Empty preset list must survive restart.");
            Assert(!restarted.Rotation.Enabled, "Disabled rotation after last delete must survive restart.");
        }
    }

    static void CheckOfficialBaseline()
    {
        var current = new OfficialVersionInfo
        {
            Available = true,
            Version = "1.0.7",
            ForceManualDownload = false,
        };
        Assert(OfficialVersionChecker.Evaluate(current).State == "verified",
            "The compiled 1.0.7 baseline must cover the current official version even without compatibility.json.");
        var official = new OfficialVersionInfo
        {
            Available = true,
            Version = "1.0.8",
            ForceManualDownload = false,
        };
        Assert(OfficialVersionChecker.Evaluate(official).State == "unverified",
            "A newer official version without a remote baseline must remain unverified.");
        var verified = OfficialVersionChecker.Evaluate(official, "1.0.8");
        Assert(verified.State == "verified",
            "Remote protocol.testedOfficial must be able to mark the current official version verified.");
        Assert(verified.TestedVersion == "1.0.8",
            "Remote baseline must be reflected in the effective tested version.");
        var stale = OfficialVersionChecker.Evaluate(current, "1.0.6");
        Assert(stale.State == "verified" && stale.TestedVersion == "1.0.7",
            "A remote baseline below the compiled floor must not downgrade compatibility.");
        var forced = OfficialVersionChecker.Evaluate(new OfficialVersionInfo
        {
            Available = true,
            Version = "1.0.8",
            ForceManualDownload = true,
        }, "1.0.7");
        Assert(forced.State == "forced",
            "A newer forced official version must still block after a remote baseline update.");
        Console.WriteLine("PASS: remote TESTED BASELINE can verify a new official version without lowering the compiled floor.");
    }

    static void CheckCompatibilityGate()
    {
        Assert(CompatibilityGate.BlockedReason(null) == "", "Null compatibility state must not block networking.");
        Assert(CompatibilityGate.BlockedReason(new CompatibilityInfo { Status = "safe" }) == "",
            "Safe compatibility state must allow networking.");
        Assert(CompatibilityGate.BlockedReason(new CompatibilityInfo { Status = "unsafe", Message = "bad" }).Contains("不安全"),
            "Unsafe status must produce a blocking reason.");
        Assert(CompatibilityGate.BlockedReason(new CompatibilityInfo { Status = "maintenance" }).Contains("维护"),
            "Maintenance status must produce a blocking reason.");
        var forced = new CompatibilityInfo
        {
            Status = "safe",
            OfficialCheck = new OfficialCheckStatus { State = "forced", Message = "官方已强制更新" },
        };
        Assert(CompatibilityGate.BlockedReason(forced).Contains("强制更新"), "Forced official update must block networking.");

        var forcedVersioned = new CompatibilityInfo
        {
            Status = "safe",
            OfficialCheck = new OfficialCheckStatus
            {
                State = "forced",
                OfficialVersion = "1.0.5",
                TestedVersion = "1.0.4",
                Message = "官方已强制更新",
            },
        };
        var accepted = new Settings { ForcedOnlineAcceptedVersion = "1.0.5" };
        Assert(CompatibilityGate.BlockedReason(forcedVersioned, accepted) == "",
            "Explicit acceptance of the current forced official version must allow networking.");
        Assert(CompatibilityGate.BlockedReason(forcedVersioned, new Settings { ForcedOnlineAcceptedVersion = "1.0.4" }).Contains("强制更新"),
            "Acceptance of an older official version must not allow the new forced version.");
        var unsafeAccepted = new CompatibilityInfo
        {
            Status = "unsafe",
            OfficialCheck = forcedVersioned.OfficialCheck,
        };
        Assert(CompatibilityGate.BlockedReason(unsafeAccepted, accepted).Contains("不安全"),
            "Unsafe status must remain a hard block even after forced-update acceptance.");
        // 静态 JSON 已移除全局 killSwitch：未知字段被忽略，不能因此产生任何阻断。
        var legacyJson = JsonSerializer.Deserialize<CompatibilityInfo>(
            "{\"schema\":1,\"status\":\"safe\",\"killSwitch\":{\"forceOffline\":true,\"reason\":\"old\"}}");
        Assert(CompatibilityGate.BlockedReason(legacyJson) == "",
            "The removed global killSwitch field must be ignored by the new client.");

        ConfigStore.Save(new Settings { ForcedOnlineAcceptedVersion = " 1.0.5 " });
        Assert(ConfigStore.Load().ForcedOnlineAcceptedVersion == "1.0.5",
            "Forced-online acceptance version must trim and persist across config reload.");
    }

    /// <summary>
    /// 按版本的停机规则（offlineRules）：below/from/to 与 beta 排序、首个命中、无界/非法界忽略；
    /// 只有命中才算“需要更新”，仅“有新版本”不算；命中时官方强更授权不可绕过。
    /// </summary>
    static void CheckOfflineRules()
    {
        var rules = new System.Collections.Generic.List<CompatibilityOfflineRule>
        {
            new() { Id = "empty", Reason = "never" },
            new() { Id = "bad", Below = "x.y", Reason = "never" },
            new() { Id = "range", From = "0.4.5", To = "0.4.6-beta.9", UpdateTo = "0.4.7", Reason = "range" },
            new() { Id = "old", Below = "0.4.3-beta.1", UpdateTo = "0.4.3", Reason = "old" },
        };
        Assert(CompatibilityGate.Match(rules, "0.4.2")?.Id == "old", "Below-rule must match an older version.");
        Assert(CompatibilityGate.Match(rules, "0.4.3-beta.1") == null && CompatibilityGate.Match(rules, "0.4.4") == null,
            "below is exclusive and betas of the same base sort before the release.");
        Assert(CompatibilityGate.Match(rules, "0.4.5")?.Id == "range" && CompatibilityGate.Match(rules, "0.4.6-beta.9")?.Id == "range",
            "from/to range must be inclusive on both ends, beta-aware.");
        Assert(CompatibilityGate.Match(rules, "0.4.6-beta.10") == null && CompatibilityGate.Match(rules, "0.4.7") == null,
            "Versions above to must not match the range rule.");
        Assert(CompatibilityGate.Match(rules, "not-a-version") == null, "Unparseable client version must never match.");
        Assert(CompatibilityGate.Match(null, "0.4.2") == null
               && CompatibilityGate.Match(new System.Collections.Generic.List<CompatibilityOfflineRule>(), "0.4.2") == null,
            "No rules must mean no match.");
        var first = new System.Collections.Generic.List<CompatibilityOfflineRule>
        {
            new() { Id = "first", Below = "0.4.8", UpdateTo = "0.4.8.2" },
            new() { Id = "second", Below = "0.4.8", UpdateTo = "9.9.9" },
        };
        Assert(CompatibilityGate.Match(first, "0.4.7")?.Id == "first", "First matching rule must win.");

        // 现阶段线上唯一规则：低于 0.4.8；0.4.8.x 与 0.4.9 都不命中。
        var live = new System.Collections.Generic.List<CompatibilityOfflineRule>
        {
            new() { Id = "legacy", Below = "0.4.8", UpdateTo = "0.4.8.2", Reason = "legacy zh", ReasonEn = "legacy en", ReasonJa = "legacy ja" },
        };
        Assert(CompatibilityGate.Match(live, "0.4.7")?.Id == "legacy" && CompatibilityGate.Match(live, "0.4.8-beta.3")?.Id == "legacy",
            "0.4.7 and 0.4.8 betas must match the below-0.4.8 rule.");
        Assert(CompatibilityGate.Match(live, "0.4.8") == null && CompatibilityGate.Match(live, "0.4.8.2") == null
               && CompatibilityGate.Match(live, "0.4.9-beta.7") == null,
            "0.4.8, 0.4.8.2 and 0.4.9 builds must not be forced offline.");

        // Evaluate：命中 → UpdateRequired + UpdateTo；未命中 → 不要求更新（哪怕 native.latest 更新）。
        var hit = new CompatibilityInfo { Status = "safe", Native = new CompatibilityNative { Latest = "0.4.8.2" }, OfflineRules = live };
        CompatibilityGate.Evaluate(hit, "0.4.7");
        Assert(hit.UpdateRequired && hit.OfflineRule?.Id == "legacy" && hit.UpdateTo == "0.4.8.2",
            "A matched rule must mark the client update-required with the rule's updateTo.");
        var miss = new CompatibilityInfo { Status = "safe", Native = new CompatibilityNative { Latest = "9.9.9" }, OfflineRules = live };
        CompatibilityGate.Evaluate(miss, "0.4.8.2");
        Assert(!miss.UpdateRequired && miss.OfflineRule == null,
            "A newer release alone must never mark the client update-required (normal updates stay optional).");
        var noTarget = new CompatibilityInfo
        {
            Status = "safe",
            Native = new CompatibilityNative { Latest = "0.5.0" },
            OfflineRules = new System.Collections.Generic.List<CompatibilityOfflineRule> { new() { Below = "0.4.8" } },
        };
        CompatibilityGate.Evaluate(noTarget, "0.4.7");
        Assert(noTarget.UpdateRequired && noTarget.UpdateTo == "0.5.0", "Missing rule.updateTo must fall back to native.latest.");
        CompatibilityGate.Evaluate(null, "0.4.7");

        string blocked = CompatibilityGate.BlockedReason(hit, null, "0.4.7");
        Assert(blocked.Contains("已停止联网") && blocked.Contains("0.4.8.2") && blocked.Contains("0.4.7") && blocked.Contains("legacy"),
            "Blocked reason must name the current version, the target version and the reason: " + blocked);
        Assert(CompatibilityGate.BlockedReason(miss, null, "0.4.8.2") == "", "Unmatched versions must not be blocked.");

        string previousLocale = Localization.Current;
        try
        {
            Localization.SetLocale("en");
            Assert(CompatibilityGate.BlockedReason(hit, null, "0.4.7").Contains("legacy en"), "English UI must show the English rule reason.");
            Localization.SetLocale("ja");
            Assert(CompatibilityGate.BlockedReason(hit, null, "0.4.7").Contains("legacy ja"), "Japanese UI must show the Japanese rule reason.");
            Localization.SetLocale("zh");
            string zh = CompatibilityGate.BlockedReason(hit, null, "0.4.7");
            Assert(zh.Contains("legacy zh") && !zh.Contains("legacy en"), "Chinese UI must show the Chinese rule reason.");
            var partial = new CompatibilityOfflineRule { Below = "0.4.8", Reason = "zh only" };
            Localization.SetLocale("ja");
            Assert(CompatibilityGate.LocalizedReason(partial.Reason, partial.ReasonEn, partial.ReasonJa) == "zh only",
                "Missing translations must fall back to the Chinese reason.");
        }
        finally { Localization.SetLocale(previousLocale); }

        // 命中规则属于硬阻断：官方强更的“自担风险”授权不能绕过；未命中时授权照常生效。
        var ruleHit = new CompatibilityInfo
        {
            Status = "safe",
            OfflineRules = live,
            OfficialCheck = new OfficialCheckStatus { State = "forced", OfficialVersion = "1.0.8" },
        };
        var acceptedForced = new Settings { ForcedOnlineAcceptedVersion = "1.0.8" };
        Assert(CompatibilityGate.BlockedReason(ruleHit, acceptedForced, "0.4.7").Contains("已停止联网"),
            "A matched offline rule must remain a hard block after forced-update acceptance.");
        Assert(CompatibilityGate.BlockedReason(ruleHit, acceptedForced, "0.4.8.2") == "",
            "Forced-update acceptance must still work when no rule matches.");

        string json = JsonSerializer.Serialize(hit);
        Assert(json.Contains("\"updateRequired\":true", StringComparison.Ordinal)
               && json.Contains("\"offlineRule\"", StringComparison.Ordinal)
               && json.Contains("\"updateTo\":\"0.4.8.2\"", StringComparison.Ordinal)
               && json.Contains("\"offlineRules\"", StringComparison.Ordinal),
            "Compatibility payload must expose camelCase updateRequired/offlineRule/updateTo/offlineRules to the panel: " + json);
        var roundTrip = JsonSerializer.Deserialize<CompatibilityInfo>(json);
        Assert(roundTrip?.OfflineRules?.Count == 1 && roundTrip.OfflineRule?.Id == "legacy" && roundTrip.UpdateRequired,
            "Compatibility payload must round-trip rules and the evaluated decision.");
        Console.WriteLine("PASS: offline rules match by version range (beta-aware) and only a match marks the client update-required.");
    }

    /// <summary>命中停机规则的桌宠形态：灰度 + 左侧主题色“更新”按钮 + 底栏强制显示，不闭眼、无 Zzz，缓存路径一致。</summary>
    static void CheckUpdateRequiredPetForm()
    {
        using var open = new Bitmap(PetComposer.CatSize, PetComposer.CatSize, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(open)) g.Clear(Color.FromArgb(255, 255, 0, 0));
        using var closed = new Bitmap(PetComposer.CatSize, PetComposer.CatSize, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(closed)) g.Clear(Color.FromArgb(255, 0, 255, 0));
        using var body = new Bitmap(PetComposer.CatSize, PetComposer.CatSize, PixelFormat.Format32bppPArgb);
        var frames = new PetFrames { Head1 = open, Head2 = closed, Body1 = body, Body2 = body, Body3 = body };
        int pad = (int)PetComposer.SleepingContentPad;

        var info = new PetComposer.Info
        {
            UpdateRequired = true,
            ShowBar = true,
            BarColor = Color.FromArgb(250, 240, 220),
            BarAccentColor = Color.FromArgb(220, 150, 70),
        };
        using var bmp = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(bmp, frames, 1, 1, info);
        var pixel = bmp.GetPixel(PetComposer.CatX + pad + PetComposer.CatSize / 2, PetComposer.CatY + PetComposer.CatSize / 2);
        Assert(Math.Abs(pixel.R - pixel.G) < 4 && Math.Abs(pixel.G - pixel.B) < 4,
            $"Update-required pet character must be grayscale, got {pixel}.");
        // 红色睁眼帧灰度后约 76；绿色闭眼帧约 150。需要更新不闭眼。
        Assert(pixel.R < 100 && pixel.A > 200, $"Update-required pet must keep the open-eye head frame, got {pixel}.");
        bool zzz = false;
        for (int y = PetComposer.CatY; y < Math.Min(bmp.Height, PetComposer.CatY + 55) && !zzz; y++)
            for (int x = PetComposer.CatX + pad; x < Math.Min(bmp.Width, PetComposer.CatX + pad + 75); x++)
            {
                var p = bmp.GetPixel(x, y);
                if (p.A > 150 && p.R > 215 && p.G > 215 && p.B > 215) { zzz = true; break; }
            }
        Assert(!zzz, "Update-required pet must not draw the sleeping Zzz glyphs.");

        var layout = PetComposer.GetStripLayout(1f, true);
        var button = layout.ActivateButton;
        var buttonColors = PetComposer.ActivateButtonColors(info);
        var buttonPixel = bmp.GetPixel((int)Math.Round(button.Right + pad - 6), (int)Math.Round(button.Y + button.Height / 2));
        Assert(Math.Abs(buttonPixel.R - buttonColors.Fill.R) <= 3 && Math.Abs(buttonPixel.G - buttonColors.Fill.G) <= 3
               && Math.Abs(buttonPixel.B - buttonColors.Fill.B) <= 3,
            $"Update-required bar must draw the left button fill {buttonColors.Fill}, got {buttonPixel}.");
        Assert(buttonPixel.R > buttonPixel.B + 8, $"Update button must keep the theme accent color, got {buttonPixel}.");
        var platePixel = bmp.GetPixel(layout.Bar.X + pad + 116, layout.Bar.Y + layout.Bar.Height / 2);
        Assert(platePixel.A > 200 && Math.Abs(platePixel.R - platePixel.G) < 4 && Math.Abs(platePixel.G - platePixel.B) < 4,
            $"Update-required bottom plate must be grayscale, got {platePixel}.");

        // 缓存路径：先画正常帧，再画需要更新帧，必须重新灰度化而不是复用上一帧。
        var normal = new PetComposer.Info { ShowBar = true, Clicks = 5 };
        using var cached = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
        using var cache = new PetComposer.FrameCache();
        PetComposer.ComposeInto(cached, frames, 1, 1, normal, cache);
        var normalPixel = cached.GetPixel(PetComposer.CatX + PetComposer.CatSize / 2, PetComposer.CatY + PetComposer.CatSize / 2);
        Assert(normalPixel.R > 200 && normalPixel.G < 50, $"Normal pet must stay in color, got {normalPixel}.");
        PetComposer.ComposeInto(cached, frames, 1, 1, info, cache);
        var cachedPixel = cached.GetPixel(PetComposer.CatX + pad + PetComposer.CatSize / 2, PetComposer.CatY + PetComposer.CatSize / 2);
        Assert(Math.Abs(cachedPixel.R - cachedPixel.G) < 4 && cachedPixel.R < 100 && cachedPixel.A > 200,
            $"Cached composition must also grayscale and shift for update-required, got {cachedPixel}.");
        PetComposer.ComposeInto(cached, frames, 1, 1, normal, cache);
        var restored = cached.GetPixel(PetComposer.CatX + PetComposer.CatSize / 2, PetComposer.CatY + PetComposer.CatSize / 2);
        Assert(restored.R > 200 && restored.G < 50, $"Leaving update-required must restore the colored pet, got {restored}.");
        Assert(KeyboardTheme.ContrastRatio(buttonColors.Text, buttonColors.Fill) >= 3.0,
            $"Update button text contrast is {KeyboardTheme.ContrastRatio(buttonColors.Text, buttonColors.Fill):F2}.");
        Console.WriteLine("PASS: update-required pet form is grayscale with open eyes, no Zzz and a theme-colored update button.");
    }

    /// <summary>必须更新链路的接线：桌宠状态、面板弹窗守卫、退出命令、文案与静态 JSON / Worker 契约。</summary>
    static void CheckUpdateRequiredWiring()
    {
        string app = ReadRepoSource("wwwroot", "app.js");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        string style = ReadRepoSource("wwwroot", "style.css");
        string appCs = ReadRepoSource("src", "App.cs");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        string composer = ReadRepoSource("src", "Pet", "PetComposer.cs");
        string compatCs = ReadRepoSource("src", "Core", "CompatibilityChecker.cs");
        string nativeEn = ReadRepoSource("wwwroot", "locales", "native-en.json");
        string nativeJa = ReadRepoSource("wwwroot", "locales", "native-ja.json");
        string index = ReadRepoSource("wwwroot", "index.html");

        Assert(app.Contains("function maybeShowUpdateRequired()", StringComparison.Ordinal)
               && app.Contains("'update-required-modal'", StringComparison.Ordinal)
               && app.Contains("function renderUpdateRequiredModal()", StringComparison.Ordinal)
               && app.Contains("host.onclick = null;", StringComparison.Ordinal),
            "Panel must render the must-update modal without backdrop dismissal.");
        Assert(app.Contains("if (state.updateRequiredOpen) return;", StringComparison.Ordinal)
               && app.Contains("if (state.updateRequiredOpen && !className.split(' ').includes('update-required-modal')) return;", StringComparison.Ordinal)
               && app.Contains("function closeUpdateRequiredModal()", StringComparison.Ordinal),
            "closeModal/modal must be guarded while the must-update modal is open.");
        Assert(app.Contains("call('app.exit')", StringComparison.Ordinal)
               && app.Contains("startUpdateRequiredCheck", StringComparison.Ordinal)
               && app.Contains("call('update.download')", StringComparison.Ordinal)
               && app.Contains("call('update.install')", StringComparison.Ordinal),
            "Must-update modal must offer in-place check/download/install and app exit.");
        Assert(!app.Contains("killSwitch", StringComparison.Ordinal) && !app.Contains("forceOffline", StringComparison.Ordinal)
               && app.Contains("c.offlineRules", StringComparison.Ordinal) && app.Contains("offlineRule", StringComparison.Ordinal),
            "Panel must read offlineRules and no longer reference the removed global kill switch.");
        Assert(index.Contains("msg.cmd === 'app.exit'", StringComparison.Ordinal), "Browser preview stub must answer app.exit.");
        Assert(style.Contains(".modal.update-required-modal {", StringComparison.Ordinal), "Must-update modal styles must ship.");
        Assert(!app.Contains("scrollIntoView(", StringComparison.Ordinal), "app.js must never use scrollIntoView.");

        foreach (string key in new[] { "updateRequired.title", "updateRequired.exit", "updateRequired.install", "updateRequired.download", "compat.blockedRule", "compat.ruleHit" })
            Assert(Regex.Matches(i18n, Regex.Escape("'" + key + "'")).Count == 2, "i18n must define " + key + " in en and ja.");
        Assert(!i18n.Contains("'compat.safeMode'", StringComparison.Ordinal) && !i18n.Contains("'compat.blockedSafeMode'", StringComparison.Ordinal),
            "kill-switch-only translations must be removed.");
        foreach (string key in new[] { "pet.needsUpdate", "pet.update", "tray.updateRequired", "notify.updateRequired" })
        {
            Assert(nativeEn.Contains("\"" + key + "\"", StringComparison.Ordinal), "native-en.json must define " + key);
            Assert(nativeJa.Contains("\"" + key + "\"", StringComparison.Ordinal), "native-ja.json must define " + key);
        }

        Assert(appCs.Contains("CompatibilityGate.Evaluate(info);", StringComparison.Ordinal)
               && appCs.Contains("Pet.SetUpdateRequired(", StringComparison.Ordinal)
               && appCs.Contains("Pet.UpdateRequested += OpenPanel;", StringComparison.Ordinal)
               && appCs.Contains("public void ExitFromPanel()", StringComparison.Ordinal)
               && appCs.Contains("OfflineRules = Compatibility.OfflineRules,", StringComparison.Ordinal),
            "App must evaluate rules, drive the pet form, open the panel on request and expose the panel exit.");
        var applyState = Regex.Match(appCs, @"void ApplyUpdateRequiredState\(\)\s*\{(.*?)\n    \}", RegexOptions.Singleline);
        Assert(applyState.Success && !applyState.Groups[1].Value.Contains("OpenPanel("),
            "Detecting update-required must change the pet only and never auto-open the panel.");
        Assert(panel.Contains("case \"app.exit\":", StringComparison.Ordinal) && panel.Contains("_app.ExitFromPanel()", StringComparison.Ordinal),
            "Panel bridge must expose app.exit.");
        Assert(pet.Contains("public void SetUpdateRequired(bool required, string updateTo = \"\")", StringComparison.Ordinal)
               && pet.Contains("public event Action UpdateRequested;", StringComparison.Ordinal)
               && pet.Contains("bool update = barVisible && _updateRequired", StringComparison.Ordinal)
               && pet.Contains("if (zone.Update)", StringComparison.Ordinal)
               && pet.Contains("\"pet.needsUpdate\"", StringComparison.Ordinal)
               && pet.Contains("\"tray.updateRequired\"", StringComparison.Ordinal)
               && pet.Contains("\"notify.updateRequired\"", StringComparison.Ordinal)
               && pet.Contains("ShowBar = !_cfg.HideMainBar || _auth.IsDeviceSleeping || _updateRequired", StringComparison.Ordinal)
               && Regex.IsMatch(pet, @"int desired = _auth\.IsDeviceSleeping \|\| _updateRequired"),
            "Pet window must carry the update-required form, hit zone, menu item and tray balloon.");
        Assert(composer.Contains("public bool UpdateRequired;", StringComparison.Ordinal)
               && composer.Contains("bool gray = info.Sleeping || info.UpdateRequired;", StringComparison.Ordinal)
               && composer.Contains("int effectiveHeadFrame = info.Sleeping ? 2 : headFrame;", StringComparison.Ordinal)
               && composer.Contains("\"pet.update\", \"更新\"", StringComparison.Ordinal)
               && composer.Contains("info.Overlays, info.Sleeping, info.UpdateRequired)", StringComparison.Ordinal)
               && Regex.IsMatch(composer, @"Localization\.Current, info\.Sleeping,\s*info\.UpdateRequired\)"),
            "Composer must share the grayscale layout with sleeping, keep eyes open, and key caches on UpdateRequired.");
        Assert(!compatCs.Contains("KillSwitch", StringComparison.Ordinal) && compatCs.Contains("[JsonPropertyName(\"offlineRules\")]", StringComparison.Ordinal)
               && compatCs.Contains("\"WuwatappoNative/\" + AppUserAgent.Version", StringComparison.Ordinal),
            "Compatibility client must drop the kill switch, read offlineRules and send the full display version.");

        // 静态 JSON / Worker 契约：只有按版本规则，没有全局开关；现阶段唯一规则仍是低于 0.4.8。
        var compatJson = JsonNode.Parse(ReadRepoSource("docs", "compatibility.json")) as JsonObject;
        Assert(compatJson != null && compatJson["offlineRules"] is JsonArray rules && rules.Count >= 1
               && compatJson["killSwitch"] == null && compatJson["legacyOffline"] == null,
            "compatibility.json must carry offlineRules and no global kill switch / legacyOffline.");
        var firstRule = compatJson?["offlineRules"]?[0] as JsonObject;
        Assert(firstRule?["below"]?.GetValue<string>() == "0.4.8" && !string.IsNullOrEmpty(firstRule?["updateTo"]?.GetValue<string>())
               && !string.IsNullOrEmpty(firstRule?["reasonEn"]?.GetValue<string>()) && !string.IsNullOrEmpty(firstRule?["reasonJa"]?.GetValue<string>()),
            "The only live rule must stay below 0.4.8 with updateTo and trilingual reasons.");
        string worker = ReadRepoSource("docs", "_worker.js");
        Assert(worker.Contains("RULES_NATIVE_MIN = [0, 4, 9]", StringComparison.Ordinal)
               && worker.Contains("offlineRules", StringComparison.Ordinal)
               && worker.Contains("forceOffline: true", StringComparison.Ordinal)
               && worker.Contains("legacyOffline", StringComparison.Ordinal),
            "Worker must degrade offlineRules to the legacy kill switch only for pre-0.4.9 clients.");
        // 测试辅助：--compat-url 覆盖 + 本地预览服务；浏览器预览覆盖普通更新横幅并模拟下载进度。
        Assert(compatCs.Contains("\"--compat-url=", StringComparison.Ordinal)
               && compatCs.Contains("public static readonly bool UsesOverrideUrl", StringComparison.Ordinal)
               && appCs.Contains("CompatibilityChecker.UsesOverrideUrl ? 15_000 : 30 * 60 * 1000", StringComparison.Ordinal),
            "A --compat-url test override must shorten the compatibility refresh for local scenario testing.");
        string previewServer = ReadRepoSource("tools", "compat-preview-server.mjs");
        Assert(previewServer.Contains("--force", StringComparison.Ordinal) && previewServer.Contains("'127.0.0.1'", StringComparison.Ordinal)
               && previewServer.Contains("offlineRules", StringComparison.Ordinal),
            "compat-preview-server must serve offlineRules on localhost with a --force switch.");
        Assert(app.Contains("function previewUpdateRelease()", StringComparison.Ordinal)
               && app.Contains("update: mode === 'update' ? previewUpdateRelease() : null", StringComparison.Ordinal)
               && index.Contains("window.__previewUpdateRelease", StringComparison.Ordinal)
               && index.Contains("evt: 'update.progress'", StringComparison.Ordinal),
            "Browser previews must cover the normal update banner and simulate download progress.");
        Console.WriteLine("PASS: must-update wiring (pet form, non-dismissable modal, exit, i18n, JSON/worker contract) is in place.");
    }

    /// <summary>
    /// 测试版更新通道：同一主版本正式版高于测试版；测试版之间按 beta 序号比较；
    /// 带 build metadata 的 InformationalVersion 也必须正确解析。
    /// </summary>
    static void CheckUpdateVersionOrdering()
    {
        Assert(UpdateVersion.TryParse("0.3.1-beta.8+1537560abc", out var beta8),
            "InformationalVersion beta must parse.");
        Assert(beta8.IsBeta && beta8.Text == "0.3.1-beta.8",
            "Parsed beta text must preserve the beta ordinal.");
        Assert(UpdateVersion.TryParse("0.3.1-beta.9", out var beta9) && beta9.CompareTo(beta8) > 0,
            "Next beta must be newer than the current beta.");
        Assert(UpdateVersion.TryParse("0.3.1", out var stable31) && stable31.CompareTo(beta8) > 0,
            "Stable release must be newer than a beta with the same base version.");
        Assert(UpdateVersion.TryParse("0.3.2-beta.1", out var nextBeta) && nextBeta.CompareTo(stable31) > 0,
            "A beta of the next base version must be newer than the previous stable.");
        Assert(UpdateVersion.TryParse("0.3.0", out var stable30) && stable30.CompareTo(beta8) < 0,
            "Older stable must not supersede a current beta.");
        Assert(UpdateChecker.IsBetaVersion("0.3.1-beta.8+abc") &&
               !UpdateChecker.IsBetaVersion("0.3.1+abc"),
            "Update channel must distinguish beta and stable display versions.");
        Assert(UpdateVersion.TryParse("0.4.8.1", out var hotfix481) && hotfix481.Text == "0.4.8.1",
            "Four-part stable version must preserve its revision in display text.");
        Assert(UpdateVersion.TryParse("0.4.8", out var stable48) && hotfix481.CompareTo(stable48) > 0,
            "Four-part hotfix 0.4.8.1 must be newer than 0.4.8.");
        Assert(UpdateVersion.TryParse("0.4.9-beta.1", out var beta49) && beta49.CompareTo(hotfix481) > 0,
            "Next minor beta must be newer than a four-part hotfix.");
        Console.WriteLine("PASS: beta/stable update version ordering and channel detection.");
    }

    /// <summary>
    /// 检查更新失败必须和“没有新版本”区分：限流/网络错误要抛出带用户提示的异常，
    /// 前端因此不会再显示“当前已经是最新版本”。
    /// </summary>
    static void CheckUpdateFailureHandling()
    {
        string previousLocale = Localization.Current;
        Localization.SetLocale("zh");
        try
        {
            Assert(UpdateChecker.IsRateLimited((HttpStatusCode)429, "", null),
                "HTTP 429 must be treated as GitHub rate limiting.");
            Assert(UpdateChecker.IsRateLimited(HttpStatusCode.Forbidden, "", "0"),
                "403 with X-RateLimit-Remaining: 0 must be treated as rate limiting.");
            Assert(UpdateChecker.IsRateLimited(HttpStatusCode.Forbidden, "API rate limit exceeded", null),
                "403 body mentioning rate limit must be treated as rate limiting.");
            Assert(!UpdateChecker.IsRateLimited(HttpStatusCode.Forbidden, "blocked", "42"),
                "A normal 403 must be reported as a network/API failure, not rate limiting.");
            Assert(!UpdateChecker.IsRateLimited(HttpStatusCode.InternalServerError, "", null),
                "5xx responses must be reported as network/API failures.");

            var limited = CaptureUpdateFailure(new HttpResponseMessage((HttpStatusCode)429)
            {
                Content = new StringContent(""),
            });
            Assert(limited != null && limited.Kind == UpdateCheckFailureKind.RateLimited
                    && limited.Message.Contains("请求过于频繁", StringComparison.Ordinal),
                $"429 must surface the rate-limit message, got {limited?.Kind}: {limited?.Message}");

            var unavailable = CaptureUpdateFailure(new HttpResponseMessage(HttpStatusCode.BadGateway)
            {
                Content = new StringContent("bad gateway"),
            });
            Assert(unavailable != null && unavailable.Kind == UpdateCheckFailureKind.Unavailable
                    && unavailable.Message.Contains("Github访问出现异常", StringComparison.Ordinal),
                $"5xx must surface the GitHub access message, got {unavailable?.Kind}: {unavailable?.Message}");

            var malformed = CaptureUpdateFailure(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("not-json"),
            });
            Assert(malformed?.Kind == UpdateCheckFailureKind.Unavailable,
                "Invalid GitHub JSON must fail the check instead of reporting an up-to-date client.");

            string updater = ReadRepoSource("src", "Core", "UpdateChecker.cs");
            Assert(updater.Contains("throw new UpdateCheckException", StringComparison.Ordinal)
                    && updater.Contains("X-RateLimit-Remaining", StringComparison.Ordinal),
                "Update errors must throw a typed exception and inspect GitHub rate-limit headers.");
        }
        finally
        {
            Localization.SetLocale(previousLocale);
        }
        Console.WriteLine("PASS: GitHub update failures distinguish rate limiting from network errors.");
    }

    static UpdateCheckException CaptureUpdateFailure(HttpResponseMessage response)
    {
        try
        {
            _ = UpdateChecker.ReadReleasesAsync(response).GetAwaiter().GetResult();
            return null;
        }
        catch (UpdateCheckException ex)
        {
            return ex;
        }
        finally
        {
            response.Dispose();
        }
    }

    static void CheckBundleCacheCleanup()
    {
        string root = Path.Combine(Path.GetTempPath(), "wuwa-bundle-" + Guid.NewGuid().ToString("N"));
        string app = Path.Combine(root, ".net", "WuwatappoNative");
        string current = Path.Combine(app, "current-hash");
        string old1 = Path.Combine(app, "old-hash-1");
        string old2 = Path.Combine(app, "old-hash-2");
        try
        {
            Directory.CreateDirectory(current);
            Directory.CreateDirectory(old1);
            Directory.CreateDirectory(old2);
            File.WriteAllText(Path.Combine(old1, "payload.bin"), "x");
            File.WriteAllText(Path.Combine(app, "keep.txt"), "x");

            Assert(BundleCacheCleaner.CleanupObsoleteExtractions(current + Path.DirectorySeparatorChar) == 2,
                "Only sibling bundle extraction directories may be deleted.");
            Assert(Directory.Exists(current) && !Directory.Exists(old1) && !Directory.Exists(old2),
                "The current extraction directory must be preserved while old ones are removed.");
            Assert(File.Exists(Path.Combine(app, "keep.txt")),
                "Files outside extraction hash directories must be preserved.");
            Assert(BundleCacheCleaner.CleanupObsoleteExtractions(Path.Combine(root, "bin")) == 0,
                "Non-single-file directories must not be scanned.");
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
        Console.WriteLine("PASS: single-file bundle extraction cleanup removes stale version directories.");
    }

    static void CheckUpdateCacheCleanup()
    {
        string dir = CreateUpdateCacheCase("old",
            "WuwatappoNative-0.3.5-Setup.exe",
            "WuwatappoNative-0.3.6-Setup.exe",
            "notes.txt",
            "other.exe");
        Assert(UpdateCacheCleaner.CleanupObsoleteInstallers(dir, "0.3.7") == 2,
            "All older Setup packages must be deleted.");
        Assert(!File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.5-Setup.exe")) &&
               !File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.6-Setup.exe")),
            "Older Setup packages must be gone.");
        Assert(File.Exists(Path.Combine(dir, "notes.txt")) && File.Exists(Path.Combine(dir, "other.exe")),
            "Unrelated files must be preserved.");

        dir = CreateUpdateCacheCase("mixed",
            "WuwatappoNative-0.3.6-Setup.exe",
            "WuwatappoNative-0.3.7-Setup.exe");
        Assert(UpdateCacheCleaner.CleanupObsoleteInstallers(dir, "0.3.7") == 1 &&
               !File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.6-Setup.exe")) &&
               File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.7-Setup.exe")),
            "An older Setup must still be deleted when the current-version Setup is present.");

        dir = CreateUpdateCacheCase("newer",
            "WuwatappoNative-0.3.6-Setup.exe",
            "WuwatappoNative-0.3.8-Setup.exe");
        Assert(UpdateCacheCleaner.CleanupObsoleteInstallers(dir, "0.3.7") == 1 &&
               !File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.6-Setup.exe")) &&
               File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.8-Setup.exe")),
            "An older Setup must be deleted while a newer Setup is preserved.");

        dir = CreateUpdateCacheCase("beta-old", "WuwatappoNative-0.3.7-beta.9-Setup.exe");
        Assert(UpdateCacheCleaner.CleanupObsoleteInstallers(dir, "0.3.7-beta.10") == 1 &&
               !File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.7-beta.9-Setup.exe")),
            "An older beta Setup must be deleted for a newer beta.");

        dir = CreateUpdateCacheCase("beta-mixed",
            "WuwatappoNative-0.3.7-beta.9-Setup.exe",
            "WuwatappoNative-0.3.7-beta.10-Setup.exe");
        Assert(UpdateCacheCleaner.CleanupObsoleteInstallers(dir, "0.3.7-beta.10") == 1 &&
               !File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.7-beta.9-Setup.exe")) &&
               File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.7-beta.10-Setup.exe")),
            "An older beta Setup must be deleted while the current beta Setup is preserved.");

        dir = CreateUpdateCacheCase("stable-over-beta", "WuwatappoNative-0.3.7-beta.99-Setup.exe");
        Assert(UpdateCacheCleaner.CleanupObsoleteInstallers(dir, "0.3.7") == 1,
            "A beta Setup must be deleted after the stable release of the same base version.");

        dir = CreateUpdateCacheCase("unknown-version",
            "WuwatappoNative-0.3.6-Setup.exe",
            "WuwatappoNative-latest-Setup.exe");
        Assert(UpdateCacheCleaner.CleanupObsoleteInstallers(dir, "0.3.7") == 1 &&
               !File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.6-Setup.exe")) &&
               File.Exists(Path.Combine(dir, "WuwatappoNative-latest-Setup.exe")),
            "An unparseable Setup filename must be preserved without blocking older cleanup.");

        dir = CreateUpdateCacheCase("portable-old",
            "other.exe",
            "WuwatappoNative-0.3.6-portable.zip",
            "WuwatappoNative-0.3.7-portable.zip",
            "WuwatappoNative-0.3.6-other.zip");
        Assert(UpdateCacheCleaner.CleanupObsoleteInstallers(dir, "0.3.7") == 1 &&
               !File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.6-portable.zip")) &&
               File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.7-portable.zip")) &&
               File.Exists(Path.Combine(dir, "other.exe")) &&
               File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.6-other.zip")),
            "Older portable packages must be deleted while current packages and unrelated files are kept.");

        dir = CreateUpdateCacheCase("stale-downloads",
            "WuwatappoNative-0.3.7-portable.zip.part",
            "notes.part",
            "other.part");
        Directory.CreateDirectory(Path.Combine(dir, "portable-stage-old"));
        File.WriteAllText(Path.Combine(dir, "portable-stage-old", "WuwatappoNative.exe"), "test");
        Directory.CreateDirectory(Path.Combine(dir, "unrelated-dir"));
        Assert(UpdateCacheCleaner.CleanupStaleDownloads(dir) == 4 &&
               !Directory.Exists(Path.Combine(dir, "portable-stage-old")) &&
               Directory.Exists(Path.Combine(dir, "unrelated-dir")) &&
               !File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.7-portable.zip.part")),
            "Stale .part files and portable-stage directories must be cleaned without touching unrelated folders.");

        dir = CreateUpdateCacheCase("invalid-current", "WuwatappoNative-0.3.6-Setup.exe");
        Assert(UpdateCacheCleaner.CleanupObsoleteInstallers(dir, "unknown") == 0 &&
               File.Exists(Path.Combine(dir, "WuwatappoNative-0.3.6-Setup.exe")),
            "An unparseable current version must leave the cache untouched.");

        string program = ReadRepoSource("src", "Program.cs");
        Assert(program.Contains("CleanupObsoleteUpdatePackages();", StringComparison.Ordinal) &&
               program.Contains("UpdateCacheCleaner.CleanupObsoleteInstallers(Paths.UpdatesDir, current)", StringComparison.Ordinal) &&
               program.Contains("UpdateCacheCleaner.CleanupStaleDownloads(Paths.UpdatesDir)", StringComparison.Ordinal),
            "Startup must invoke the update-cache cleanup after the single-instance gate.");

        Console.WriteLine("PASS: obsolete update packages are removed while current, newer and unknown packages are kept.");
    }

    static void CheckPortableUpdateSafety()
    {
        // 安装版/便携版识别：注册表安装目录或目录内有 unins*.exe 即安装版，其余按便携版。
        string installedDir = Path.Combine(_root, "installed-mode");
        Directory.CreateDirectory(installedDir);
        string installedExe = Path.Combine(installedDir, "WuwatappoNative.exe");
        File.WriteAllText(installedExe, "test");
        Assert(InstallModeDetector.Detect(installedExe, new[] { installedDir.ToUpperInvariant() + "\\" }) == UpdateInstallKind.Installed,
            "An exe under the registered InstallLocation must be treated as installed.");

        string uninstallerDir = Path.Combine(_root, "uninstaller-mode");
        Directory.CreateDirectory(uninstallerDir);
        string uninstallerExe = Path.Combine(uninstallerDir, "WuwatappoNative.exe");
        File.WriteAllText(uninstallerExe, "test");
        Assert(InstallModeDetector.Detect(uninstallerExe, Array.Empty<string>()) == UpdateInstallKind.Portable,
            "A directory without uninstaller or registry entry starts as portable.");
        File.WriteAllText(Path.Combine(uninstallerDir, "unins000.exe"), "test");
        Assert(InstallModeDetector.Detect(uninstallerExe, Array.Empty<string>()) == UpdateInstallKind.Installed,
            "A directory containing unins*.exe must be treated as installed.");

        string portableDir = Path.Combine(_root, "portable-mode");
        Directory.CreateDirectory(portableDir);
        string portableExe = Path.Combine(portableDir, "WuwatappoNative.exe");
        File.WriteAllText(portableExe, "test");
        Assert(InstallModeDetector.Detect(portableExe, new[] { installedDir }) == UpdateInstallKind.Portable,
            "An exe outside any install location without uninstaller must be treated as portable.");
        Assert(InstallModeDetector.Detect("", null) == UpdateInstallKind.Installed,
            "An unknown exe path must fall back to installed mode for safety.");
        Assert(InstallModeDetector.IsDirectoryWritable(portableDir) &&
               !InstallModeDetector.IsDirectoryWritable(Path.Combine(_root, "missing-dir")),
            "Writable probing must only succeed for existing writable directories.");

        // 资产选择：便携版只认本程序 *-portable.zip，安装版只认 Setup。
        var assets = new System.Collections.Generic.List<ReleaseAsset>
        {
            new ReleaseAsset { Name = "WuwatappoNative-0.4.9.1-Setup.exe", Url = "https://example.invalid/setup" },
            new ReleaseAsset { Name = "WuwatappoNative-0.4.9.1-portable.zip", Url = "https://example.invalid/portable" },
            new ReleaseAsset { Name = "WuwatappoNativeTokenExtractor-1.1.2-x64.zip", Url = "https://example.invalid/token" },
            new ReleaseAsset { Name = "other-portable.zip", Url = "https://example.invalid/other" },
        };
        Assert(UpdateChecker.SelectPortable(assets)?.Name == "WuwatappoNative-0.4.9.1-portable.zip",
            "Portable asset selection must only pick the app's own *-portable.zip.");
        Assert(UpdateChecker.SelectInstaller(assets)?.Name == "WuwatappoNative-0.4.9.1-Setup.exe",
            "Installer asset selection must keep picking Setup.exe.");
        Assert(UpdateChecker.SelectPortable(new System.Collections.Generic.List<ReleaseAsset> {
                   new ReleaseAsset { Name = "WuwatappoNative-0.4.9.1-Setup.exe", Url = "https://example.invalid/setup" }
               }) == null,
            "Portable selection must never fall back to a Setup installer.");

        // 便携包解包只接受根目录唯一的 WuwatappoNative.exe，带路径或重复项一律拒绝。
        string zipDir = Path.Combine(_root, "portable-zips");
        Directory.CreateDirectory(zipDir);
        string goodZip = Path.Combine(zipDir, "good.zip");
        using (var archive = System.IO.Compression.ZipFile.Open(goodZip, System.IO.Compression.ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(archive.CreateEntry("WuwatappoNative.exe").Open());
            writer.Write("exe");
        }
        using (var archive = System.IO.Compression.ZipFile.OpenRead(goodZip))
        {
            var entry = PortableUpdatePackage.FindPayloadEntry(archive);
            Assert(entry != null && entry.FullName == "WuwatappoNative.exe",
                "A portable zip with the root WuwatappoNative.exe must be accepted.");
        }

        string nestedZip = Path.Combine(zipDir, "nested.zip");
        using (var archive = System.IO.Compression.ZipFile.Open(nestedZip, System.IO.Compression.ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(archive.CreateEntry("sub/WuwatappoNative.exe").Open());
            writer.Write("exe");
        }
        using (var archive = System.IO.Compression.ZipFile.OpenRead(nestedZip))
        {
            Assert(PortableUpdatePackage.FindPayloadEntry(archive) == null,
                "A nested WuwatappoNative.exe must not be accepted as the payload.");
        }

        string duplicateZip = Path.Combine(zipDir, "duplicate.zip");
        using (var archive = System.IO.Compression.ZipFile.Open(duplicateZip, System.IO.Compression.ZipArchiveMode.Create))
        {
            using (var writer = new StreamWriter(archive.CreateEntry("WuwatappoNative.exe").Open())) writer.Write("a");
            using (var writer = new StreamWriter(archive.CreateEntry("WuwatappoNative.exe").Open())) writer.Write("b");
        }
        bool duplicateRejected = false;
        try
        {
            using var archive = System.IO.Compression.ZipFile.OpenRead(duplicateZip);
            PortableUpdatePackage.FindPayloadEntry(archive);
        }
        catch (UpdateDownloadException) { duplicateRejected = true; }
        Assert(duplicateRejected, "A portable zip with duplicate payload entries must be rejected.");

        Assert(PortableUpdatePackage.TryParseFileVersion("0.4.10.3", out var parsedVersion) &&
               parsedVersion == new Version(0, 4, 10, 3) &&
               !PortableUpdatePackage.TryParseFileVersion("unknown", out _),
            "File version parsing must handle numeric versions and reject invalid input.");

        // 自替换助手的安全护栏：目标必须是同名程序且版本更高，绝不替换其他文件或链接。
        string helperSelf = Path.Combine(portableDir, "WuwatappoNative.exe");
        bool wrongNameRejected = false;
        try { PortableUpdateApplier.ValidateTarget(helperSelf, Path.Combine(installedDir, "other.exe")); }
        catch (InvalidOperationException) { wrongNameRejected = true; }
        Assert(wrongNameRejected, "The portable applier must reject targets that are not WuwatappoNative.exe.");

        bool sameDirRejected = false;
        try { PortableUpdateApplier.ValidateTarget(helperSelf, Path.Combine(portableDir, "WuwatappoNative.exe")); }
        catch (InvalidOperationException) { sameDirRejected = true; }
        Assert(sameDirRejected, "The portable applier must reject a target in the same directory as the staged helper.");

        bool sameVersionRejected = false;
        try { PortableUpdateApplier.ValidateTarget(helperSelf, installedExe); }
        catch (InvalidOperationException) { sameVersionRejected = true; }
        Assert(sameVersionRejected, "The portable applier must reject replacing with a non-higher version or invalid app metadata.");

        // 接线：前端按 install.mode 选资产并给出便携版文案；原生层按模式下载/安装。
        string app = ReadRepoSource("wwwroot", "app.js");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string program = ReadRepoSource("src", "Program.cs");
        Assert(app.Contains("function isPortableInstall()", StringComparison.Ordinal) &&
               app.Contains("function updateAssetFor(u)", StringComparison.Ordinal) &&
               app.Contains("u.portable || u.Portable", StringComparison.Ordinal) &&
               app.Contains("call('update.reveal')", StringComparison.Ordinal),
            "The panel must select the portable asset for portable builds and offer manual reveal.");
        foreach (string key in new[] { "update.portableSize", "update.noPortable", "update.revealPackage", "update.portableConfirm", "updateRequired.portableConfirm" })
            Assert(Regex.Matches(i18n, Regex.Escape("'" + key + "'")).Count == 2, "i18n must define " + key + " in en and ja.");
        Assert(panel.Contains("InstallModeDetector.Current == UpdateInstallKind.Portable", StringComparison.Ordinal) &&
               panel.Contains("PortableUpdatePackage.ExtractStagedExe(_updateDownloadPath, targetExe)", StringComparison.Ordinal) &&
               panel.Contains("PortableUpdateApplier.Launch(stagedExe, targetExe)", StringComparison.Ordinal) &&
               panel.Contains("install = new", StringComparison.Ordinal) &&
               panel.Contains("case \"update.reveal\":", StringComparison.Ordinal),
            "PanelWindow must branch update download/install by install mode and expose reveal.");
        Assert(program.Contains("PortableUpdateApplier.IsApplyInvocation(args)", StringComparison.Ordinal) &&
               program.IndexOf("PortableUpdateApplier.IsApplyInvocation(args)", StringComparison.Ordinal) <
               program.IndexOf("SingleInstance.Acquire()", StringComparison.Ordinal),
            "The apply-update helper must run before the single-instance gate.");

        Console.WriteLine("PASS: portable/installed detection, portable asset selection, staged zip validation and self-replace guards.");
    }

    static string CreateUpdateCacheCase(string name, params string[] files)
    {
        string dir = Path.Combine(_root, "update-cache-" + name);
        Directory.CreateDirectory(dir);
        foreach (string file in files)
            File.WriteAllText(Path.Combine(dir, file), "test");
        return dir;
    }

    static void CheckReleaseNotesLocalization()
    {
        string notes = string.Join("\n", new[]
        {
            "<!-- lang:zh -->",
            "## 更新内容",
            "- 中文内容",
            "<!-- /lang:zh -->",
            "<!-- lang:en -->",
            "## What's new",
            "- English content",
            "<!-- /lang:en -->",
            "<!-- lang:ja -->",
            "## 更新内容",
            "- 日本語の内容",
            "<!-- /lang:ja -->",
        });

        string zh = ReleaseNotesLocalizer.Select(notes, "zh");
        string en = ReleaseNotesLocalizer.Select(notes, "en-US");
        string ja = ReleaseNotesLocalizer.Select(notes, "ja-JP");
        Assert(zh.Contains("中文内容", StringComparison.Ordinal) &&
               !zh.Contains("English content", StringComparison.Ordinal) &&
               !zh.Contains("日本語の内容", StringComparison.Ordinal),
            "Chinese users must only receive the Chinese release-note section.");
        Assert(en.Contains("English content", StringComparison.Ordinal) &&
               !en.Contains("中文内容", StringComparison.Ordinal) &&
               !en.Contains("日本語の内容", StringComparison.Ordinal),
            "English users must only receive the English release-note section.");
        Assert(ja.Contains("日本語の内容", StringComparison.Ordinal) &&
               !ja.Contains("中文内容", StringComparison.Ordinal) &&
               !ja.Contains("English content", StringComparison.Ordinal),
            "Japanese users must only receive the Japanese release-note section.");
        Assert(ReleaseNotesLocalizer.Select("## 旧格式\n- 旧内容", "zh").Contains("旧内容", StringComparison.Ordinal),
            "Legacy Chinese release notes must remain readable in the Chinese UI.");
        Assert(ReleaseNotesLocalizer.Select("## 旧格式\n- 旧内容", "en") == "",
            "Legacy Chinese-only release notes must not leak into English UI.");
        Assert(ReleaseNotesLocalizer.Select("<!-- lang:zh -->\n中文兜底\n<!-- /lang:zh -->", "en") == "",
            "A missing language section must stay empty instead of showing another language.");
        Console.WriteLine("PASS: multilingual release notes select only the configured language.");
    }

    static void CheckControllerProtocolExtensionWiring()
    {
        string config = ReadRepoSource("src", "Core", "Config.cs");
        string app = ReadRepoSource("src", "App.cs");
        string program = ReadRepoSource("src", "Program.cs");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string keyboard = ReadRepoSource("src", "Pet", "KeyboardWindow.cs");
        string bridge = ReadRepoSource("src", "Pet", "WinMmPadBridge.cs");
        string web = ReadRepoSource("wwwroot", "app.js");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");

        Assert(config.Contains("ControllerProtocolExtension", StringComparison.Ordinal),
            "Settings must persist ControllerProtocolExtension.");
        Assert(panel.Contains("controllerProtocolExtension", StringComparison.Ordinal) &&
               panel.Contains("ControllerProtocolExtension", StringComparison.Ordinal),
            "Panel boot and settings.set must carry the controller protocol extension.");
        Assert(app.Contains("SetControllerProtocolExtension", StringComparison.Ordinal),
            "App must apply the controller protocol extension to the keyboard window.");
        Assert(program.Contains("--controller-bridge", StringComparison.Ordinal) &&
               program.Contains("ControllerBridgeHost.Run", StringComparison.Ordinal),
            "The app must expose an isolated controller-bridge child-process mode.");
        Assert(keyboard.Contains("_controllerBridge.TryRead", StringComparison.Ordinal) &&
               keyboard.Contains("_controllerProtocolExtension", StringComparison.Ordinal) &&
               keyboard.Contains("!connected && _controllerProtocolExtension", StringComparison.Ordinal),
            "Keyboard polling must consume the isolated WinMM bridge only when no XInput controller is connected.");
        Assert(bridge.Contains("joyGetPosEx", StringComparison.Ordinal) &&
               bridge.Contains("PovCentered", StringComparison.Ordinal),
            "WinMM bridge must poll joyGetPosEx and translate D-pad POV.");
        Assert(web.Contains("controllerProtocolExtension", StringComparison.Ordinal) &&
               web.Contains("手柄协议扩展", StringComparison.Ordinal),
            "Settings UI must expose the controller protocol extension switch.");
        Assert(i18n.Contains("settings.keyboard.controllerProtocol.title", StringComparison.Ordinal),
            "English/Japanese dictionaries must translate the controller protocol extension.");
        Console.WriteLine("PASS: controller protocol extension is wired through settings, WinMM polling and UI.");
    }

    /// <summary>
    /// 登录态基础契约：没有 token 是未登录；有 token 但尚未确认时不能放行账号请求；
    /// ApiClient 门禁必须在落网之前拒绝，避免运行中 401 继续刷账号接口。
    /// </summary>
    static void CheckAuthStateBasics()
    {
        var loggedOut = new AuthService(new Settings { Token = "" });
        try
        {
            Assert(!loggedOut.HasToken && !loggedOut.IsLoggedIn && !loggedOut.CanUseOnline,
                "Empty token must start logged out and offline.");
            Assert(loggedOut.State == AuthState.LoggedOut && loggedOut.ShowLoggedOutOnPet,
                "Empty token must show the unified 未登录 state on the pet.");
        }
        finally { loggedOut.Api.Dispose(); }

        var checking = new AuthService(new Settings { Token = "dummy-token" });
        try
        {
            Assert(checking.HasToken && checking.IsLoggedIn && !checking.CanUseOnline,
                "A stored token starts in checking state and must not allow account requests yet.");
            Assert(checking.State == AuthState.Checking && !checking.ShowLoggedOutOnPet,
                "Checking state must not flash the pet into 未登录.");
            bool gateBlocked = false;
            try { checking.Api.GetAsync("api/frontend/rooms").GetAwaiter().GetResult(); }
            catch (ApiException ex) { gateBlocked = ex.Message.Contains("正在确认", StringComparison.Ordinal); }
            Assert(gateBlocked, "AuthService gate must reject account requests while checking.");
        }
        finally { checking.Api.Dispose(); }

        using var api = new ApiClient("auth-gate-test");
        api.Gate = path => path.StartsWith("api/frontend/", StringComparison.OrdinalIgnoreCase)
            ? "账号功能已暂停"
            : null;
        bool blocked = false;
        try { api.GetAsync("api/frontend/user/me").GetAwaiter().GetResult(); }
        catch (ApiException ex) { blocked = ex.Message == "账号功能已暂停"; }
        Assert(blocked, "ApiClient gate must reject account requests before hitting the network.");
        // 登录态失效必须马上推给面板；否则页面会保留旧 loggedIn 状态，点“重新登录”看起来没反应。
        string appSource = ReadRepoSource("src", "App.cs");
        int authStateStart = appSource.IndexOf("Auth.StateChanged +=", StringComparison.Ordinal);
        int authStateEnd = appSource.IndexOf("Room.ClicksChanged +=", authStateStart, StringComparison.Ordinal);
        Assert(authStateStart >= 0 && authStateEnd > authStateStart,
            "Auth.StateChanged handler must be locatable.");
        string authStateBody = appSource.Substring(authStateStart, authStateEnd - authStateStart);
        Assert(authStateBody.Contains("PushAuth()", StringComparison.Ordinal) &&
               authStateBody.Contains("PushRoom()", StringComparison.Ordinal),
            "Auth.StateChanged must push auth and room state so the UI can leave the stale logged-in page.");
        Console.WriteLine("PASS: auth state basics and API gate reject account requests while paused.");
    }

    /// <summary>
    /// 业务错误码必须统一成中文，不能把 room is full / room not exist 等原始英文直接展示给用户。
    /// </summary>
    static void CheckBusinessErrorMessages()
    {
        var cases = new (int Code, string Expected)[]
        {
            (10001, "参数无效，请确认 UID 与验证码都是数字"),
            (10002, "登录已失效，请重新登录"),
            (10007, "请求被服务器拒绝，请稍后重试"),
            (10034, "验证码已失效，请重新获取"),
            (10035, "验证码不正确或已过期"),
            (20017, "当前角色不能使用该表情"),
            (50002, "收集物合成失败，请稍后再试"),
            (50005, "收集物不存在"),
            (50006, "尚未拥有该收集物"),
            (60003, "兑换码已使用"),
            (60004, "兑换码无效"),
            (70003, "客户端点击数异常，请刷新后重试"),
            (70004, "暂无可开启的宝箱"),
            (70005, "可用点击数不足"),
            (70006, "宝箱冷却中，请稍后再试"),
            (80003, "仍在其他房间中，请先退出当前房间"),
            (80004, "房间号不能为空"),
            (80007, "房间不存在或已解散"),
            (80008, "房间已满"),
            (80010, "加入房间失败，请稍后再试"),
            (80018, "离开房间失败，请稍后再试"),
            (80022, "点击数据异常，请刷新后重试"),
            (80025, "暂无可加入的公开房间，请稍后再试"),
            (80026, "加入房间过于频繁，请稍后再试"),
            (90002, "账号已在其他设备登录"),
            (90003, "设备已休眠，请先激活设备"),
            (12001, "已达设备登录上限，请先移除一台设备"),
            (12002, "当前设备处于非活跃状态，请先激活设备"),
            (12003, "设备不存在或已退出"),
            (12004, "该设备已激活"),
            (12005, "设备标识请求异常"),
            (12006, "临时凭证请求超时，请尝试重新登录"),
            (12007, "设备状态校验失败，请重试"),
            (12008, "设备状态校验失败，请重试"),
        };
        foreach (var (code, expected) in cases)
        {
            string actual = ApiClient.DescribeCode(code, "room is full");
            Assert(actual == expected, $"Code {code} should map to Chinese '{expected}', got '{actual}'.");
            Assert(ApiClient.HasChinese(actual), $"Code {code} message must contain Chinese.");
        }
        Assert(ApiClient.DescribeCode(99999, "unknown server error") == "请求失败（99999）",
            "Unknown English server messages must not leak to the UI.");
        Assert(ApiClient.DescribeCode(99999, "服务器忙") == "服务器忙",
            "Unknown Chinese server messages should be preserved.");
        Assert(ApiClient.DescribeHttpStatus(401) == "登录已失效，请重新登录",
            "HTTP 401 must be mapped to Chinese.");
        Assert(ApiClient.DescribeHttpStatus(403) == "服务器拒绝了请求，请稍后重试",
            "HTTP 403 must not be mapped to a definitive login-invalid message.");
        Assert(ApiClient.DescribeHttpStatus(503) == "服务器暂时不可用，请稍后再试",
            "HTTP 503 must be mapped to Chinese.");

        // 401/10002/10003 才是明确失效；HTTP 403 先按临时拒绝处理。
        Assert(AuthService.IsDefinitiveInvalid(new ApiException(401, "unauthorized", null, 401)),
            "HTTP 401 must be a definitive invalid credential.");
        Assert(AuthService.IsDefinitiveInvalid(new ApiException(10002, "invalid token", null, 403)),
            "Business code 10002 with HTTP 403 must still be definitive invalid.");
        Assert(!AuthService.IsDefinitiveInvalid(new ApiException(403, "forbidden", null, 403)),
            "Plain HTTP 403 must not be treated as a definitive invalid credential.");
        Assert(AuthService.IsForbiddenFailure(new ApiException(403, "forbidden", null, 403)),
            "Plain HTTP 403 must be classified as a transient forbidden failure.");
        Assert(!AuthService.IsForbiddenFailure(new ApiException(10002, "invalid token", null, 403)),
            "Business code 10002 must not be classified as transient forbidden.");
        // 10007 是普通业务拒绝：可重试，但不能通知登录态监听者，更不能把账号判成 Invalid。
        Assert(!ApiClient.ShouldRaiseRequestFailed(403, 10007, true),
            "HTTP 403 with business code 10007 must not raise RequestFailed/login-invalid.");
        Assert(ApiClient.ShouldRaiseRequestFailed(403, 0, false),
            "Plain HTTP 403 must still let AuthService probe the session.");
        Assert(ApiClient.ShouldRaiseRequestFailed(403, 10002, true),
            "HTTP 403 with business code 10002 must still be an auth failure.");
        Assert(ApiClient.ShouldRaiseRequestFailed(401, 0, false),
            "HTTP 401 must always be an auth failure.");
        Assert(!AuthService.IsDefinitiveInvalid(new ApiException(10007, "denied", null, 403)),
            "Business code 10007 must never be treated as a definitive invalid credential.");
        Console.WriteLine("PASS: business error codes and HTTP statuses are mapped to user-facing Chinese.");
    }

    /// <summary>官方 1.0.7 设备会话：设备标识生成/持久化、设备列表严格解析、激活/移除响应校验与静态接线。</summary>
    static void CheckDeviceSession()
    {
        string devicePath = Paths.LoginDeviceFile;
        if (File.Exists(devicePath)) File.Delete(devicePath);
        LoginDeviceStore.ResetForTests();
        var first = LoginDeviceStore.LoadOrCreate();
        Assert(first.DeviceId.Length == 32 && first.DeviceId.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')),
            "Generated device_id must be a 32-char lowercase hex GUID.");
        Assert(first.Platform == "windows", "Login device platform must be windows.");
        Assert(first.DeviceName.Length > 0 && first.DeviceName.Length <= 32, "Device name must be non-empty and <= 32 chars.");
        Assert(File.Exists(devicePath), "Login device identity must be persisted to its own file.");
        Assert(LoginDeviceStore.LoadOrCreate().DeviceId == first.DeviceId, "Cached device identity must be stable.");
        LoginDeviceStore.ResetForTests();
        Assert(LoginDeviceStore.LoadOrCreate().DeviceId == first.DeviceId, "Persisted device identity must survive reload.");
        string ascii = "  " + new string('a', 40) + "  ";
        Assert(LoginDeviceStore.TruncateField(ascii) == new string('a', 32), "Device fields must be trimmed and truncated to 32 chars.");
        string emoji = string.Concat(Enumerable.Repeat("😀", 40));
        Assert(LoginDeviceStore.TruncateField(emoji) == string.Concat(Enumerable.Repeat("😀", 32)),
            "Device field truncation must count Unicode code points, not UTF-16 units.");
        File.WriteAllText(devicePath, "{broken-json");
        LoginDeviceStore.ResetForTests();
        var recovered = LoginDeviceStore.LoadOrCreate();
        Assert(recovered.DeviceId.Length == 32 && recovered.DeviceId != first.DeviceId && recovered.DeviceName.Length > 0,
            "Corrupt login_device.json must regenerate a usable identity.");
        LoginDeviceStore.ResetForTests();

        // 设备列表严格解析：无效行跳过、类型错误回退默认。
        var parsed = DeviceLimitPayload.Parse(JsonNode.Parse("""
        {
          "devices": [
            { "device_id": "  dev-a  ", "device_name": " PC ", "platform": "windows", "last_active_at": 1760000000000 },
            { "device_id": "   ", "device_name": "bad" },
            { "device_id": "dev-b", "device_name": 123, "platform": "windows", "last_active_at": "1760" },
            { "device_id": "dev-c", "last_active_at": 0 }
          ],
          "count": "3",
          "limit": -2,
          "active_device_id": 5,
          "pending_device_id": "dev-p",
          "kick_ticket": "tk",
          "kick_expire_at": 1760000300000
        }
        """));
        Assert(parsed != null && parsed.Devices.Count == 3, "Device list parser must skip rows with empty device_id.");
        Assert(parsed.Devices[0].DeviceId == "dev-a" && parsed.Devices[0].LastActiveAt == 1760000000000L,
            "Device id must be trimmed and valid timestamps preserved.");
        Assert(parsed.Devices[1].DeviceName == "" && parsed.Devices[1].LastActiveAt == null,
            "Non-string device_name falls back to empty and non-number timestamps are ignored.");
        Assert(parsed.Devices[2].LastActiveAt == null, "Zero timestamp must be treated as missing.");
        Assert(parsed.Count == 3 && parsed.Limit == null && parsed.ActiveDeviceId == "",
            "Invalid count falls back to device count; invalid limit/active id fall back to null/empty.");
        Assert(parsed.PendingDeviceId == "dev-p" && parsed.KickTicket == "tk" && parsed.KickExpireAt == 1760000300000L,
            "Pending device and kick ticket fields must parse.");
        var strict = DeviceLimitPayload.Parse(JsonNode.Parse("""
        { "devices": [{ "device_id": "dev-a" }], "count": 1, "limit": 2, "active_device_id": "dev-a" }
        """));
        Assert(strict != null && strict.Count == 1 && strict.Limit == 2 && strict.ActiveDeviceId == "dev-a",
            "Valid count/limit/active_device_id must be preserved.");
        Assert(DeviceLimitPayload.Parse(JsonNode.Parse("""{ "devices": [{ "device_id": "" }] }""")) == null,
            "A list whose rows are all invalid must be rejected.");
        Assert(DeviceLimitPayload.Parse(JsonNode.Parse("""{ "devices": [] }""")) == null,
            "Empty device list must be rejected like official parseLoginDeviceLimit.");
        Assert(DeviceLimitPayload.Parse(JsonNode.Parse("""{ "nope": true }""")) == null,
            "Non-device payload must be rejected.");
        var trimmed = DeviceLimitPayload.Parse(JsonNode.Parse("""
        { "devices": [{ "device_id": " dev-a ", "device_name": " PC ", "platform": " windows " }], "active_device_id": " dev-a ", "kick_ticket": " tk " }
        """));
        Assert(trimmed != null && trimmed.Devices[0].DeviceId == "dev-a" && trimmed.Devices[0].DeviceName == "PC"
               && trimmed.Devices[0].Platform == "windows" && trimmed.ActiveDeviceId == "dev-a" && trimmed.KickTicket == "tk",
            "Device list strings must be trimmed like official readText.");

        long now = 1_760_000_000_000L;
        string validActivate = """{ "token": "tok", "is_active": 1, "device_id": "dev-a", "active_device_id": "dev-a", "expire_time": 1760000010000 }""";
        Assert(DeviceSessionRules.TryValidateActivate(JsonNode.Parse(validActivate), "tok", now, out long exp, out _) && exp == 1760000010000L,
            "Valid activate response must pass strict validation.");
        Assert(!DeviceSessionRules.TryValidateActivate(JsonNode.Parse(validActivate), "other", now, out _, out _),
            "Activate response with mismatched token must fail.");
        Assert(!DeviceSessionRules.TryValidateActivate(JsonNode.Parse("""{ "token": "tok", "is_active": 0, "device_id": "dev-a", "active_device_id": "dev-a", "expire_time": 1760000010000 }"""), "tok", now, out _, out _),
            "Activate response with is_active != 1 must fail.");
        Assert(!DeviceSessionRules.TryValidateActivate(JsonNode.Parse("""{ "token": "tok", "is_active": 1, "device_id": "dev-a", "active_device_id": "dev-b", "expire_time": 1760000010000 }"""), "tok", now, out _, out _),
            "Activate response with device_id != active_device_id must fail.");
        Assert(!DeviceSessionRules.TryValidateActivate(JsonNode.Parse("""{ "token": "tok", "is_active": 1, "device_id": "dev-a", "active_device_id": "dev-a", "expire_time": 1759999990000 }"""), "tok", now, out _, out _),
            "Expired activate response must fail.");
        Assert(!DeviceSessionRules.TryValidateActivate(JsonNode.Parse("""{ "token": "tok", "is_active": "1", "device_id": "dev-a", "active_device_id": "dev-a", "expire_time": 1760000010000 }"""), "tok", now, out _, out _),
            "String is_active must not be accepted as a number.");

        string validRemove = """{ "is_active": 1, "device_id": "dev-p", "active_device_id": "dev-p", "expire_time": 1760000010000 }""";
        Assert(DeviceSessionRules.TryValidateRemoval(JsonNode.Parse(validRemove), "tk", "dev-p", now, out long rexp, out _) && rexp == 1760000010000L,
            "Valid kick_ticket remove response must pass validation.");
        Assert(DeviceSessionRules.TryValidateRemoval(JsonNode.Parse("""{ "is_active": 1, "device_id": "dev-p", "active_device_id": "dev-p", "expire_time": 1760000010000, "token": null }"""), "tk", "dev-p", now, out _, out _),
            "Remove response with null token is allowed.");
        Assert(DeviceSessionRules.TryValidateRemoval(JsonNode.Parse("""{ "is_active": 1, "device_id": "dev-p", "active_device_id": "dev-p", "expire_time": 1760000010000, "token": "tk" }"""), "tk", "dev-p", now, out _, out _),
            "Remove response with token equal to kick_ticket is allowed.");
        Assert(!DeviceSessionRules.TryValidateRemoval(JsonNode.Parse("""{ "is_active": 1, "device_id": "dev-p", "active_device_id": "dev-p", "expire_time": 1760000010000, "token": "" }"""), "tk", "dev-p", now, out _, out _),
            "Empty-string token is not treated as missing.");
        Assert(!DeviceSessionRules.TryValidateRemoval(JsonNode.Parse("""{ "is_active": 1, "device_id": "dev-p", "active_device_id": "dev-p", "expire_time": 1760000010000, "token": "other" }"""), "tk", "dev-p", now, out _, out _),
            "Remove response token mismatch must fail.");
        Assert(!DeviceSessionRules.TryValidateRemoval(JsonNode.Parse("""{ "is_active": 1, "device_id": "dev-x", "active_device_id": "dev-x", "expire_time": 1760000010000 }"""), "tk", "dev-p", now, out _, out _),
            "Remove response device_id must match pending_device_id when present.");
        Assert(!DeviceSessionRules.TryValidateRemoval(JsonNode.Parse(validRemove), "tk", "dev-p", 1760000020000L, out _, out _),
            "Expired ticket removal response must fail.");
        Assert(DeviceSessionRules.ListShowsActiveDevice(strict, "dev-a", true) &&
               !DeviceSessionRules.ListShowsActiveDevice(strict, "dev-b", true) &&
               DeviceSessionRules.ListShowsActiveDevice(strict, "dev-b", false) &&
               !DeviceSessionRules.ListShowsActiveDevice(DeviceLimitPayload.Parse(JsonNode.Parse("""{ "devices": [], "active_device_id": "legacy" }""")), "", false),
            "Legacy active_device_id must never count as active.");

        Assert(RoomManager.TryAcceptClickReconcile("c1", "c2", 150, 100, 100, out _) == false,
            "cr reconcile must require unchanged cuid.");
        Assert(RoomManager.TryAcceptClickReconcile("c1", "c1", 100, 100, 100, out _) == false,
            "cr reconcile total must be greater than sent num.");
        Assert(RoomManager.TryAcceptClickReconcile("c1", "c1", 150, 100, 151, out _) == false,
            "cr reconcile total must not be below local server total.");
        Assert(RoomManager.TryAcceptClickReconcile("c1", "c1", 9007199254740992L, 100, 100, out _) == false,
            "cr reconcile must reject non-safe integer totals.");
        Assert(RoomManager.TryAcceptClickReconcile("c1", "c1", 150, 100, 100, out long accepted) && accepted == 150,
            "Valid cr reconcile total must be accepted.");

        string auth = ReadRepoSource("src", "Net", "AuthService.cs");
        Assert(auth.Contains("device_id = device.DeviceId", StringComparison.Ordinal)
               && auth.Contains("device_name = device.DeviceName", StringComparison.Ordinal)
               && auth.Contains("platform = device.Platform", StringComparison.Ordinal),
            "Login/uid-login requests must carry device_id/device_name/platform.");
        Assert(auth.Contains("api/frontend/user/devices/activate", StringComparison.Ordinal)
               && auth.Contains("api/frontend/user/devices/update", StringComparison.Ordinal)
               && auth.Contains("api/frontend/user/devices/remove", StringComparison.Ordinal)
               && auth.Contains("\"legacy\"", StringComparison.Ordinal),
            "AuthService must implement device activate/update/remove and legacy migration.");
        string room = ReadRepoSource("src", "Net", "RoomManager.cs");
        Assert(room.Contains("code == 90003", StringComparison.Ordinal)
               && room.Contains("ReportDeviceSleepingAsync", StringComparison.Ordinal)
               && room.Contains("TryAcceptClickReconcile", StringComparison.Ordinal),
            "RoomManager must handle fd 90003 sleeping and cr 80022 reconciliation.");
        int sleepIndex = room.IndexOf("if (code == 90003)", StringComparison.Ordinal);
        int takeoverIndex = room.IndexOf("ReportSessionTakenOverAsync(\"房间 fd 90002\")", StringComparison.Ordinal);
        Assert(sleepIndex > 0 && takeoverIndex > sleepIndex, "fd 90003 must be handled separately from 90002 takeover.");
        string app = ReadRepoSource("wwwroot", "app.js");
        Assert(!app.Contains("scrollIntoView(", StringComparison.Ordinal), "Frontend must not use scrollIntoView.");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        Assert(app.Contains("String(d.getFullYear()).padStart(4, '0')", StringComparison.Ordinal)
               && app.Contains("<div class=\"device-meta\">${esc(deviceLastActiveText(d.lastActiveAt))}</div>", StringComparison.Ordinal)
               && !app.Contains("devices.loginTime", StringComparison.Ordinal)
               && !i18n.Contains("devices.loginTime", StringComparison.Ordinal),
            "Device list must render only the official YYYY-MM-DD HH:mm:ss time like official DeviceLimit.");
        string en = ReadRepoSource("wwwroot", "locales", "native-en.json");
        string ja = ReadRepoSource("wwwroot", "locales", "native-ja.json");
        foreach (string key in new[] { "api.code.12001", "api.code.12006", "api.code.90003", "auth.pause.sleeping", "auth.msg.sleeping", "notify.deviceSleeping", "room.forcedSleeping" })
        {
            Assert(en.Contains("\"" + key + "\"", StringComparison.Ordinal), "native-en.json must define " + key);
            Assert(ja.Contains("\"" + key + "\"", StringComparison.Ordinal), "native-ja.json must define " + key);
        }
        var catalog = new Catalog();
        string absoluteAsset = "https://kurowuwabuddy2602.test.modiarts.com/character/31e0c826.png";
        Assert(catalog.CdnUrl(absoluteAsset) == absoluteAsset,
            "Absolute catalog asset URLs must not be prefixed with AssetsHost.");
        Assert(catalog.CdnUrl("//cdn.example.com/a.png") == "https://cdn.example.com/a.png",
            "Protocol-relative catalog asset URLs must keep a single scheme.");
        Console.WriteLine("PASS: official 1.0.7 device identity, device list parsing, session validation and wiring.");
    }

    /// <summary>
    /// 公告牌保留服务器下发的全部有效公告（含已读），未读队列只用于顶部公告卡片；
    /// 标记已读不能把公告从公告牌里删掉。
    /// </summary>
    static void CheckAnnouncementBoard()
    {
        var cfg = new Settings { ReadAnnouncementIds = new List<string> { "read-1" } };
        var service = new AnnouncementService(cfg);
        var items = new List<AnnouncementItem>
        {
            new() { Id = "read-1", Title = "已读公告", Body = "a", Severity = "info", PublishedAt = "2026-11-01T00:00:00Z" },
            new() { Id = "unread-1", Title = "未读公告", Body = "b", Severity = "warning", PublishedAt = "2026-11-02T00:00:00Z" },
        };

        var board = (List<AnnouncementItem>)Invoke(service, "Filter", items);
        Assert(board.Count == 2 && board.Any(a => a.Id == "read-1"),
            "Announcement board must keep read items delivered by the server.");
        var unread = (List<AnnouncementItem>)Invoke(service, "UnreadOnly", board);
        Assert(unread.Count == 1 && unread[0].Id == "unread-1",
            "Unread queue must exclude read announcements.");

        SetField(service, "_board", board);
        SetField(service, "_visible", new List<AnnouncementItem>(unread));
        var remaining = service.MarkRead("unread-1");
        Assert(remaining.Count == 0, "MarkRead must return the remaining unread queue.");
        Assert(service.All.Count == 2 && service.All.Any(a => a.Id == "unread-1"),
            "MarkRead must keep the announcement on the board after it becomes read.");
        Console.WriteLine("PASS: announcement board keeps all server items while the unread queue only shows unread ones.");
    }

    /// <summary>
    /// 登录态暂停不能主动退房：OnAuthStateChanged 只能关闭 socket/停止自动重连，
    /// 不能调用 LeaveAsync/EmitLeaveAsync，尤其不能给房主房间发 rl。
    /// </summary>
    static void CheckAuthPauseDoesNotLeaveRoom()
    {
        string roomManager = ReadRepoSource("src", "Net", "RoomManager.cs");
        int start = roomManager.IndexOf("void OnAuthStateChanged()", StringComparison.Ordinal);
        int end = roomManager.IndexOf("void EnsureNetworkAllowed()", StringComparison.Ordinal);
        Assert(start >= 0 && end > start, "RoomManager.OnAuthStateChanged must exist.");
        string block = roomManager.Substring(start, end - start);
        Assert(!block.Contains("LeaveAsync", StringComparison.Ordinal) &&
               !block.Contains("EmitLeaveAsync", StringComparison.Ordinal),
            "Auth pause must not call LeaveAsync or send rl.");
        Assert(block.Contains("AuthState.Checking", StringComparison.Ordinal) &&
               block.Contains("AuthState.NetworkUnknown", StringComparison.Ordinal),
            "Checking/network states must not proactively close an existing room socket.");
        Console.WriteLine("PASS: auth pause never sends an explicit room leave; host room remains reconnectable.");
    }

    /// <summary>面板靠 res.busy/count/message/processed 判断自动升阶结果，桥接 JSON 必须是 camelCase。</summary>
    static void CheckAutoSynthResultPayload()
    {
        var result = new WuwatappoNative.AutoSynthResult
        {
            Success = true,
            Busy = false,
            Count = 2,
            Processed = 3,
            AssetIds = new List<long> { 101, 102 },
            Message = "ok",
            NoWork = true,
            Cancelled = true,
        };
        string json = JsonSerializer.Serialize(result);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        foreach (string name in new[] { "success", "busy", "count", "processed", "assetIds", "message" })
            Assert(root.TryGetProperty(name, out _), $"AutoSynthResult JSON must contain camelCase field '{name}': {json}");
        Assert(root.GetProperty("count").GetInt32() == 2 && root.GetProperty("processed").GetInt32() == 3,
            "AutoSynthResult count/processed values must survive bridge serialization.");
        // 内部退避标志不能泄漏到桥接 JSON，否则前端 schema 会多出意外字段。
        Assert(!root.TryGetProperty("noWork", out _), "AutoSynthResult JSON must not expose internal NoWork flag: " + json);
        Assert(!root.TryGetProperty("cancelled", out _), "AutoSynthResult JSON must not expose internal Cancelled flag: " + json);
        Assert(!root.TryGetProperty("gateBlocked", out _), "AutoSynthResult JSON must not expose internal GateBlocked flag: " + json);
        Assert(result.NoWork && result.Cancelled, "Internal flags must still be usable by backoff decisions.");
        Console.WriteLine("PASS: AutoSynthResult bridge payload uses camelCase success/busy/count/processed/message/assetIds.");
    }

    /// <summary>空成功（NoWork）不能清失败冷却；Busy/门禁拦截/取消不推进冷却。</summary>
    static void CheckAutoSynthBackoffPolicy()
    {
        Assert(AutoSynthBackoffPolicy.Decide(new WuwatappoNative.AutoSynthResult { Success = true }) == AutoSynthBackoffAction.Reset,
            "A real successful auto-synth run must reset the failure backoff.");
        Assert(AutoSynthBackoffPolicy.Decide(new WuwatappoNative.AutoSynthResult { Success = true, NoWork = true }) == AutoSynthBackoffAction.None,
            "No-work success (empty bag or no materials) must not reset the failure backoff.");
        Assert(AutoSynthBackoffPolicy.Decide(new WuwatappoNative.AutoSynthResult { Busy = true }) == AutoSynthBackoffAction.None,
            "Busy result must not advance the failure backoff.");
        Assert(AutoSynthBackoffPolicy.Decide(new WuwatappoNative.AutoSynthResult { GateBlocked = true }) == AutoSynthBackoffAction.None,
            "Gate-blocked result must not advance the failure backoff.");
        Assert(AutoSynthBackoffPolicy.Decide(new WuwatappoNative.AutoSynthResult { Cancelled = true }) == AutoSynthBackoffAction.None,
            "Cancelled result must not advance the failure backoff.");
        Assert(AutoSynthBackoffPolicy.Decide(new WuwatappoNative.AutoSynthResult { Message = "403" }) == AutoSynthBackoffAction.RecordFailure,
            "A real failure must advance the failure backoff.");

        // 失败后紧跟一次空成功：冷却必须保持，不能被“空扫描成功”清零。
        long now = 7_000_000;
        var state = new RetryBackoff(RetryBackoff.AutoSynthSchedule);
        Assert(state.RecordFailure(now) == 60 && state.Failures == 1, "First auto-synth failure must start a 60s cooldown.");
        Assert(state.IsCoolingDown(now + 59_999), "Auto-synth cooldown must survive a following no-work scan.");
        Assert(AutoSynthBackoffPolicy.Decide(new WuwatappoNative.AutoSynthResult { Success = true, NoWork = true }) == AutoSynthBackoffAction.None,
            "No-work scan must leave the 60s cooldown in place.");
        Console.WriteLine("PASS: no-work auto-synth scans neither reset nor advance the failure backoff.");
    }

    /// <summary>bags/list 只读重试：最多 3 次、间隔 1s/2s；仅网络/超时/10007/HTTP403 可重试。</summary>
    static void CheckBagFetchPolicy()
    {
        Assert(BagFetchPolicy.MaxAttempts == 3, "bags/list must retry at most 3 attempts total.");
        Assert(BagFetchPolicy.RetryDelayMs(1) == 1000 && BagFetchPolicy.RetryDelayMs(2) == 2000 &&
               BagFetchPolicy.RetryDelayMs(3) == 0,
            "bags/list retry delays must be 1s then 2s.");

        Assert(BagFetchPolicy.IsRetryable(new ApiException(10007, "denied", "rid-1", 403)),
            "Business code 10007 must be retryable for the read-only bags/list request.");
        Assert(BagFetchPolicy.IsRetryable(new ApiException(403, "forbidden", null, 403)),
            "Plain HTTP 403 must be retryable for the read-only bags/list request.");
        Assert(BagFetchPolicy.IsRetryable(new HttpRequestException("connection reset")),
            "Connection reset must be retryable for bags/list.");
        Assert(BagFetchPolicy.IsRetryable(new TaskCanceledException("timeout")),
            "HttpClient timeout must be retryable for bags/list.");
        Assert(!BagFetchPolicy.IsRetryable(new ApiException(10002, "invalid token", null, 403)),
            "Login-invalid errors must not be retried by bags/list.");
        Assert(!BagFetchPolicy.IsRetryable(new InvalidOperationException("bug")),
            "Unknown exceptions must not be retried by bags/list.");
        Assert(BagFetchPolicy.IsRetryable(new HttpRequestException("reset"), 1) &&
               !BagFetchPolicy.IsRetryable(new HttpRequestException("reset"), 3),
            "bags/list retries must stop after the third attempt.");
        Console.WriteLine("PASS: bags/list read retry policy is 3 attempts with 1s/2s backoff and excludes auth errors.");
    }

    /// <summary>点击上报（30/60/120/300 封顶）与自动升阶（1/2/5/10/30 分钟封顶）退避档位及成功重置。</summary>
    static void CheckRetryBackoff()
    {
        int[] click = RetryBackoff.ClickRejectSchedule;
        Assert(RetryBackoff.DelaySeconds(0, click) == 0, "No failure must mean no click backoff.");
        Assert(RetryBackoff.DelaySeconds(1, click) == 30, "First click rejection must back off 30s.");
        Assert(RetryBackoff.DelaySeconds(2, click) == 60, "Second click rejection must back off 60s.");
        Assert(RetryBackoff.DelaySeconds(3, click) == 120, "Third click rejection must back off 120s.");
        Assert(RetryBackoff.DelaySeconds(4, click) == 300, "Fourth click rejection must back off 300s.");
        Assert(RetryBackoff.DelaySeconds(9, click) == 300, "Click backoff must stay capped at 300s.");

        int[] synth = RetryBackoff.AutoSynthSchedule;
        Assert(RetryBackoff.DelaySeconds(1, synth) == 60, "First auto-synth failure must back off 1 minute.");
        Assert(RetryBackoff.DelaySeconds(2, synth) == 120, "Second auto-synth failure must back off 2 minutes.");
        Assert(RetryBackoff.DelaySeconds(3, synth) == 300, "Third auto-synth failure must back off 5 minutes.");
        Assert(RetryBackoff.DelaySeconds(4, synth) == 600, "Fourth auto-synth failure must back off 10 minutes.");
        Assert(RetryBackoff.DelaySeconds(5, synth) == 1800, "Fifth auto-synth failure must back off 30 minutes.");
        Assert(RetryBackoff.DelaySeconds(12, synth) == 1800, "Auto-synth backoff must stay capped at 30 minutes.");

        long now = 1_000_000;
        var state = new RetryBackoff(click);
        Assert(!state.IsCoolingDown(now), "New retry state must not be cooling down.");
        Assert(state.RecordFailure(now) == 30 && state.Failures == 1, "First recorded failure must start a 30s cooldown.");
        Assert(state.IsCoolingDown(now + 29_999), "Failure cooldown must still be active after 29.999s.");
        Assert(!state.IsCoolingDown(now + 30_000), "Failure cooldown must end at 30s.");
        Assert(state.RecordFailure(now + 30_000) == 60 && state.Failures == 2, "Second recorded failure must use the 60s step.");
        state.Reset();
        Assert(state.Failures == 0, "Success reset must clear the failure count.");
        Assert(!state.IsCoolingDown(now + 30_000), "Success reset must clear the cooldown.");
        Console.WriteLine("PASS: retry backoff click 30/60/120/300 cap, auto-synth 1/2/5/10/30min cap, reset clears state.");
    }

    static void CheckChestCooldownPolicy()
    {
        long now = 1_000_000_000;
        Assert(ChestCooldownPolicy.Compute(now, 0) == TimeSpan.FromMinutes(30),
            "Chest cooldown must be at least 30 minutes when no server timestamp is available.");
        Assert(ChestCooldownPolicy.Compute(now, now + 10 * 60_000) == TimeSpan.FromMinutes(30),
            "Chest cooldown must not be shorter than 30 minutes.");
        Assert(ChestCooldownPolicy.Compute(now, now + 45 * 60_000) == TimeSpan.FromMinutes(45) + TimeSpan.FromSeconds(5),
            "Chest cooldown must follow a longer server timestamp plus the safety margin.");
        Assert(ChestCooldownPolicy.Compute(0, now + 45 * 60_000) == TimeSpan.FromMinutes(30),
            "Invalid server time must fall back to 30 minutes.");
        Assert(ChestCooldownPolicy.Compute(now, now + 99 * 60 * 60_000) == TimeSpan.FromHours(6),
            "Chest cooldown must be capped to avoid a bad server timestamp blocking forever.");
        // 官方把 0/缺失的宝箱时间戳视为“未生成但已可开启”：按钮常显可点击，绘制宝箱按钮而不是 --:-- 气泡。
        Assert(PetComposer.ChestReady(0, now) && PetComposer.ChestReady(-1, now),
            "Zero/negative chest timestamp must be treated as ready to generate/open.");
        Assert(PetComposer.ChestVisible(0, now, alwaysShow: false, hovering: false),
            "Ungenerated chest button must be visible without hover when AlwaysShowChest is off.");
        DateTime utcNow = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
        Assert(ChestCooldownPolicy.IsAutoDue(0, now, DateTime.MinValue, utcNow)
               && ChestCooldownPolicy.IsAutoDue(-1, now, DateTime.MinValue, utcNow),
            "Auto chest must treat zero/missing chest timestamps as due.");
        Assert(!ChestCooldownPolicy.IsAutoDue(0, now, utcNow.AddSeconds(60), utcNow),
            "Auto chest must respect local backoff for an ungenerated chest.");
        Assert(ChestCooldownPolicy.IsAutoDue(now + 1_000, now, utcNow.AddMinutes(30), utcNow.AddSeconds(60)),
            "Positive chest timestamps must still use server expiry rather than local success cooldown.");
        Assert(!PetComposer.ChestVisible(now + 60_000, now, alwaysShow: false, hovering: false)
               && PetComposer.ChestVisible(now + 60_000, now, alwaysShow: true, hovering: false)
               && PetComposer.ChestVisible(now + 60_000, now, alwaysShow: false, hovering: true),
            "Future chest timestamps must remain controlled by AlwaysShowChest/hover.");
        using (var button = new Bitmap(84, 60, PixelFormat.Format32bppPArgb))
        {
            using (var g = Graphics.FromImage(button)) g.Clear(Color.FromArgb(255, 255, 0, 255));
            using var head = ArtTop(Color.FromArgb(200, 80, 120, 220));
            using var body = ArtTop(Color.FromArgb(200, 180, 90, 60));
            var frames = new PetFrames { Head1 = head, Head2 = head, Body1 = body, Body2 = body, Body3 = body };
            var info = new PetComposer.Info
            {
                ShowChestLeft = true,
                ChestLeftTs = 0,
                NowMs = now,
                ChestButton = button,
            };
            using var bmp = new Bitmap(PetComposer.WindowW, PetComposer.WindowH, PixelFormat.Format32bppPArgb);
            PetComposer.ComposeInto(bmp, frames, 1, 1, info);
            var center = new Point(PetComposer.ChestLeftRect.X + PetComposer.ChestLeftRect.Width / 2,
                PetComposer.ChestLeftRect.Y + PetComposer.ChestLeftRect.Height / 2);
            var pixel = bmp.GetPixel(center.X, center.Y);
            Assert(pixel.R > 220 && pixel.G < 40 && pixel.B > 220,
                $"Ungenerated chest must draw the ready chest button art, got {pixel}.");
        }
        Console.WriteLine("PASS: chest 70006 cooldown is 30min floor, follows server timestamp and caps at 6h; ungenerated chest is shown as ready.");
    }

    static void CheckClickLedgerAndChestFixes()
    {
        var ledger = new ClickLedger
        {
            Cuid = "ledger-test",
            Region = "cn",
            Cumulative = 1964128,
            Pending = 10000,
        };
        ClickLedgerStore.Save(ledger);
        var loaded = ClickLedgerStore.Load("ledger-test", "cn");
        Assert(loaded.Cumulative == 1964128 && loaded.Pending == 10000,
            "Click ledger must persist cumulative gross and pending clicks.");
        var otherRegion = ClickLedgerStore.Load("ledger-test", "global");
        Assert(otherRegion.Cumulative == 0 && otherRegion.Pending == 0,
            "Click ledger must be isolated by region.");

        string room = ReadRepoSource("src", "Net", "RoomManager.cs");
        Assert(room.Contains("ClickLedgerStore", StringComparison.Ordinal)
                && room.Contains("SaveClickLedger", StringComparison.Ordinal)
                && room.Contains("PendingClicks", StringComparison.Ordinal),
            "RoomManager must persist and expose the click ledger.");
        Assert(room.Contains("_serverConsume = Math.Max(_serverConsume, consume)", StringComparison.Ordinal),
            "Server click consume must be monotonic so late user/me cannot roll back a chest.");
        string app = ReadRepoSource("src", "App.cs");
        Assert(app.Contains("IsChestCooling", StringComparison.Ordinal)
                && app.Contains("consume <= 0", StringComparison.Ordinal),
            "Manual chest opens must check local cooldown and reject invalid click_consume.");
        string auth = ReadRepoSource("src", "Net", "AuthService.cs");
        Assert(auth.Contains("ServerNowMs + 30L * 60 * 1000", StringComparison.Ordinal)
                && auth.Contains("MergeChestTimestamps", StringComparison.Ordinal),
            "Chest timestamps must start a 30min local cooldown and merge monotonically.");

        Console.WriteLine("PASS: click ledger persistence, monotonic consume and chest cooldown guards.");
    }

    /// <summary>
    /// 日志保留：7 个自然日内（含今天）保留，8/15 天前删除，当前文件永不删除。
    /// 使用临时目录，绝不触碰真实 %LOCALAPPDATA%。
    /// </summary>
    static void CheckLogRetention()
    {
        string dir = Path.Combine(Path.GetTempPath(), "wuwa-log-retention-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var now = DateTime.UtcNow;
            string[] prefixes = { "app", "synth", "diag" };
            string[] extensions = { ".log", ".jsonl", ".log" };
            var kept = new List<string>();
            var removed = new List<string>();
            for (int i = 0; i < prefixes.Length; i++)
            {
                kept.Add(CreateLogFile(dir, $"{prefixes[i]}-{now:yyyy-MM-dd}{extensions[i]}", now.AddMinutes(-5)));
                kept.Add(CreateLogFile(dir, $"{prefixes[i]}-{now.AddDays(-3):yyyy-MM-dd}{extensions[i]}", now.AddDays(-3)));
                removed.Add(CreateLogFile(dir, $"{prefixes[i]}-{now.AddDays(-8):yyyy-MM-dd}{extensions[i]}", now.AddDays(-8)));
                removed.Add(CreateLogFile(dir, $"{prefixes[i]}-{now.AddDays(-15):yyyy-MM-dd}{extensions[i]}", now.AddDays(-15)));
            }
            // 分卷也按同一规则清理。
            string oldVolume = CreateLogFile(dir, $"app-{now.AddDays(-8):yyyy-MM-dd}.1.log", now.AddDays(-8));
            string newVolume = CreateLogFile(dir, $"app-{now.AddDays(-2):yyyy-MM-dd}.1.log", now.AddDays(-2));
            removed.Add(oldVolume);
            kept.Add(newVolume);
            // 非日志文件不应被清理。
            string note = CreateLogFile(dir, "notes.txt", now.AddDays(-30));

            int deleted = Log.CleanupOldLogs(dir, now);
            Assert(deleted == removed.Count, $"Expected {removed.Count} old log files deleted, got {deleted}.");
            foreach (string path in kept)
                Assert(File.Exists(path), "Log within 7 natural days must be kept: " + Path.GetFileName(path));
            foreach (string path in removed)
                Assert(!File.Exists(path), "Log older than 7 natural days must be deleted: " + Path.GetFileName(path));
            Assert(File.Exists(note), "Cleanup must only touch known log file patterns.");
            Console.WriteLine("PASS: log retention keeps 7 natural days, deletes older app/synth/diag files and volumes.");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    static string CreateLogFile(string dir, string name, DateTime lastWriteUtc)
    {
        string path = Path.Combine(dir, name);
        File.WriteAllText(path, "log");
        File.SetLastWriteTimeUtc(path, lastWriteUtc);
        return path;
    }

    /// <summary>旧版根目录 log.txt 启动时迁移；超过保留期直接删除。</summary>
    static void CheckLegacyLogMigration()
    {
        string root = Path.Combine(Path.GetTempPath(), "wuwa-log-migrate-" + Guid.NewGuid().ToString("N"));
        string logs = Path.Combine(root, "logs");
        Directory.CreateDirectory(logs);
        var now = DateTime.UtcNow;
        try
        {
            string legacy = Path.Combine(root, "log.txt");
            File.WriteAllText(legacy, "legacy-line");
            File.SetLastWriteTimeUtc(legacy, now.AddDays(-2));
            string migrated = Log.MigrateLegacyLog(root, logs, now);
            Assert(!string.IsNullOrEmpty(migrated) && File.Exists(migrated),
                "Recent legacy log.txt must be migrated into logs/app-<date>.log.");
            Assert(!File.Exists(legacy), "Legacy log.txt must be removed after migration.");
            Assert(File.ReadAllText(migrated).Contains("legacy-line"), "Migrated log content must be preserved.");

            File.WriteAllText(legacy, "too-old");
            File.SetLastWriteTimeUtc(legacy, now.AddDays(-8));
            string expired = Log.MigrateLegacyLog(root, logs, now);
            Assert(expired == null && !File.Exists(legacy),
                "Legacy log older than 7 natural days must be deleted instead of migrated.");
            Console.WriteLine("PASS: legacy log.txt migration preserves recent contents and drops expired files.");
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }

    /// <summary>
    /// 自动升阶快照必须包含操作、素材、每轮请求/响应和结果，且绝不包含凭据字段名。
    /// </summary>
    static void CheckSynthesisSnapshotSerialization()
    {
        var cfg = new Settings { AutoSynthUp = true };
        var snapshot = SynthesisLog.StartAuto(manual: false, cfg);
        snapshot.Bag.Total = 1;
        snapshot.Bag.Items.Add(new AutoSynthesisItemSnapshot
        {
            AssetId = 1001,
            Name = "测试素材",
            Type = "accessory",
            Rarity = "common",
            Quantity = 12,
            Usable = 11,
        });
        snapshot.Rounds.Add(new AutoSynthesisRoundSnapshot
        {
            Round = 1,
            GroupKey = "accessory|common",
            ConsumedAssetIds = new List<long> { 1001 },
            Materials = new List<AutoSynthesisMaterialSnapshot>
            {
                new() { AssetId = 1001, Quantity = 10 },
            },
            RetryCount = 1,
            RequestElapsedMs = 123,
            ResponseAssetId = 2002,
            ResponseAssetType = "accessory",
            ResponseRarity = "uncommon",
            ResponseName = "测试产物",
        });
        snapshot.Result.Success = true;
        snapshot.Result.Processed = 1;
        snapshot.Result.Count = 1;
        snapshot.Result.AssetIds = new List<long> { 2002 };
        snapshot.Result.Message = "ok";
        snapshot.Result.ElapsedMs = 456;
        snapshot.Result.Phase = "bag_list";
        snapshot.Result.Path = "api/frontend/bags/list";
        snapshot.Result.Attempts = 3;
        snapshot.Result.HttpStatus = 403;
        snapshot.Result.Code = 10007;
        snapshot.Result.RequestId = "req-10007";
        snapshot.Result.Error = "phase=bag_list failed";

        string json = SynthesisLog.Serialize(snapshot);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert(root.TryGetProperty("schemaVersion", out _), "Snapshot must contain schemaVersion.");
        Assert(root.GetProperty("operationId").GetString()?.Length > 0, "Snapshot must contain operationId.");
        Assert(root.GetProperty("trigger").GetString() == "auto", "Snapshot trigger must be auto.");
        Assert(root.GetProperty("rounds").GetArrayLength() == 1, "Snapshot must contain rounds.");
        var resultElement = root.GetProperty("result");
        Assert(resultElement.GetProperty("assetIds")[0].GetInt64() == 2002,
            "Snapshot result must contain result assetIds.");
        Assert(resultElement.GetProperty("phase").GetString() == "bag_list" &&
               resultElement.GetProperty("path").GetString() == "api/frontend/bags/list",
            "Snapshot result must record the failed phase/path for bag_list.");
        Assert(resultElement.GetProperty("attempts").GetInt32() == 3 &&
               resultElement.GetProperty("httpStatus").GetInt32() == 403 &&
               resultElement.GetProperty("code").GetInt32() == 10007 &&
               resultElement.GetProperty("requestId").GetString() == "req-10007",
            "Snapshot result must record attempts/httpStatus/code/requestId for bag_list failures.");
        Assert(resultElement.GetProperty("error").GetString() == "phase=bag_list failed",
            "Snapshot result must record Result.Error even when processed == 0.");

        var item = root.GetProperty("bag").GetProperty("items")[0];
        Assert(item.GetProperty("assetId").GetInt64() == 1001 &&
               item.GetProperty("name").GetString() == "测试素材" &&
               item.GetProperty("quantity").GetInt64() == 12,
            "Snapshot bag item must contain assetId/name/quantity.");
        var round = root.GetProperty("rounds")[0];
        Assert(round.GetProperty("materials")[0].GetProperty("assetId").GetInt64() == 1001 &&
               round.GetProperty("materials")[0].GetProperty("quantity").GetInt32() == 10,
            "Snapshot round must contain each consumed material and quantity.");

        AssertNoForbiddenCredentialProperties(root, json);
        Console.WriteLine("PASS: synthesis snapshot contains operation/bag/round/result data and no credential field names.");
    }

    static void AssertNoForbiddenCredentialProperties(JsonElement element, string json)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                string name = property.Name.ToLowerInvariant();
                Assert(name != "token" && name != "cookie" && name != "authorization",
                    $"Synthesis snapshot must not contain credential field '{property.Name}': {json}");
                AssertNoForbiddenCredentialProperties(property.Value, json);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                AssertNoForbiddenCredentialProperties(item, json);
        }
    }

    /// <summary>
    /// 窗口层级兜底：主桌宠必须在所有联机桌宠上方，桌宠窗口必须全部置顶且连续；
    /// 另外要识别“样式位还在但普通窗口压在桌宠组上方”的假置顶。
    /// </summary>
    static void CheckPetZOrderGuard()
    {
        var main = new IntPtr(1);
        var r1 = new IntPtr(2);
        var r2 = new IntPtr(3);
        var other = new IntPtr(9);
        var cloaked = new IntPtr(10);
        var shell = new IntPtr(11);
        var pets = new[] { main, r1, r2 };
        bool topmost(IntPtr _) => true;

        var healthy = new[] { other, main, r1, r2 };
        Assert(PetZOrderGuard.Check(pets, healthy, topmost, requireContiguous: true) == PetZOrderProblem.None,
            "Healthy topmost group below an unrelated topmost window must pass.");

        var remoteAboveMain = new[] { r1, main, r2 };
        Assert(PetZOrderGuard.Check(pets, remoteAboveMain, topmost, requireContiguous: true) == PetZOrderProblem.MainNotAboveRemotes,
            "Main pet above remotes must be enforced.");

        var split = new[] { main, other, r1, r2 };
        Assert(PetZOrderGuard.Check(pets, split, topmost, requireContiguous: true) == PetZOrderProblem.NotContiguous,
            "A third-party window between pet windows must trigger a restack.");

        // 任务栏/输入法/托盘等豁免窗口夹在桌宠中间不应触发 NotContiguous。
        var exemptBetween = new[] { main, shell, r1, r2 };
        Assert(PetZOrderGuard.Check(pets, exemptBetween, topmost, requireContiguous: true,
                isExemptWindow: h => h == shell, hasMainPet: true, isOwnWindow: _ => false)
            == PetZOrderProblem.None,
            "Exempt shell/IME windows between pets must not trigger NotContiguous.");

        // 本进程窗口（键盘 UI/面板）夹在桌宠中间同样不应触发。
        var ownBetween = new[] { main, other, r1, r2 };
        Assert(PetZOrderGuard.Check(pets, ownBetween, topmost, requireContiguous: true,
                isExemptWindow: _ => false, hasMainPet: true, isOwnWindow: h => h == other)
            == PetZOrderProblem.None,
            "Own-process windows between pets must not trigger NotContiguous.");

        // 非豁免的第三方窗口夹在中间仍然必须重排。
        Assert(PetZOrderGuard.Check(pets, split, topmost, requireContiguous: true,
                isExemptWindow: _ => false, hasMainPet: true, isOwnWindow: _ => false)
            == PetZOrderProblem.NotContiguous,
            "A non-exempt third-party window between pets must still trigger NotContiguous.");

        Assert(PetZOrderGuard.Check(pets, healthy, _ => false, requireContiguous: true) == PetZOrderProblem.NotTopMost,
            "A pet that lost WS_EX_TOPMOST must trigger a restack.");

        var missing = new[] { main, r1 };
        Assert(PetZOrderGuard.Check(pets, missing, topmost, requireContiguous: true) == PetZOrderProblem.MissingWindow,
            "A missing pet window must trigger a restack.");

        Assert(PetZOrderGuard.Check(pets, new[] { main, other, r1, r2 }, topmost, requireContiguous: false) == PetZOrderProblem.None,
            "When topmost is disabled, only main-above-remotes ordering is required.");

        // 假置顶：13 个桌宠全部带 WS_EX_TOPMOST、组内连续，但上方有一个普通（非 topmost）外部窗口，
        // 例如 Photos / explorer / Photoshop 压在 topmost 桌宠组上方。
        Func<IntPtr, bool> onlyPetsTopMost = h => h == main || h == r1 || h == r2;
        var fakeTopmost = new[] { other, main, r1, r2 };
        Assert(PetZOrderGuard.Check(pets, fakeTopmost, onlyPetsTopMost, requireContiguous: true,
                isExemptWindow: _ => false, hasMainPet: true, isOwnWindow: _ => false)
            == PetZOrderProblem.PetsBelowNonTopMost,
            "A normal non-topmost window above a contiguous topmost pet group is fake topmost.");

        // 上方只有 DWM cloaked 窗口（其它虚拟桌面/不可见 UWP）不应误报。
        var cloakedAbove = new[] { cloaked, main, r1, r2 };
        Assert(PetZOrderGuard.Check(pets, cloakedAbove, onlyPetsTopMost, requireContiguous: true,
                isExemptWindow: h => h == cloaked, hasMainPet: true, isOwnWindow: _ => false)
            == PetZOrderProblem.None,
            "A cloaked window above the pet group must not be treated as fake topmost.");

        // 上方只有任务栏/WorkerW 等 shell 窗口不应误报。
        var shellAbove = new[] { shell, main, r1, r2 };
        Assert(PetZOrderGuard.Check(pets, shellAbove, onlyPetsTopMost, requireContiguous: true,
                isExemptWindow: h => h == shell, hasMainPet: true, isOwnWindow: _ => false)
            == PetZOrderProblem.None,
            "Shell/system windows above the pet group must not be treated as fake topmost.");

        // 本进程自己的窗口（键盘 UI/面板）同样不算外部普通窗口。
        Assert(PetZOrderGuard.Check(pets, fakeTopmost, onlyPetsTopMost, requireContiguous: true,
                isExemptWindow: _ => false, hasMainPet: true, isOwnWindow: h => h == other)
            == PetZOrderProblem.None,
            "Own-process windows above the pet group must not be treated as fake topmost.");

        // OBS 隐藏主桌宠时 pets 里没有 main，不能把第一个联机角色误当主桌宠。
        var remotesOnly = new[] { r1, r2 };
        Assert(PetZOrderGuard.Check(remotesOnly, new[] { r2, r1 }, topmost, requireContiguous: true,
                hasMainPet: false) == PetZOrderProblem.None,
            "Without a main pet, remote order must not be reported as MainNotAboveRemotes.");
        Assert(PetZOrderGuard.Check(remotesOnly, new[] { r2, r1 }, topmost, requireContiguous: true,
                hasMainPet: true) == PetZOrderProblem.MainNotAboveRemotes,
            "With a main pet, the same order must still be reported as MainNotAboveRemotes.");

        // 静态检查：RestackPetWindows 必须两段式摘除/恢复 TOPMOST，并把 hasMainPet 传给 Guard。
        string petSource = ReadRepoSource("src", "Pet", "PetWindow.cs");
        int restackStart = petSource.IndexOf("void RestackPetWindows(bool force)", StringComparison.Ordinal);
        Assert(restackStart >= 0, "RestackPetWindows must exist.");
        int restackEnd = petSource.IndexOf("static bool HasTopMostStyle", restackStart, StringComparison.Ordinal);
        Assert(restackEnd > restackStart, "RestackPetWindows source segment must be locatable.");
        string restackBody = petSource.Substring(restackStart, restackEnd - restackStart);
        Assert(restackBody.Contains("SetWindowPos(hwnd, HwndNoTopMost", StringComparison.Ordinal)
                && restackBody.Contains("SetWindowPos(hwnd, HwndTopMost", StringComparison.Ordinal),
            "RestackPetWindows must use the two-phase HWND_NOTOPMOST -> HWND_TOPMOST repair.");
        Assert(restackBody.Contains("hasMainPet: mainVisible", StringComparison.Ordinal),
            "RestackPetWindows must pass hasMainPet from the actual main-window visibility.");
        Assert(restackBody.Contains("IsWindowVisible(Handle)", StringComparison.Ordinal),
            "RestackPetWindows must keep guarding remotes when the OBS-hidden main window is not visible.");
        Assert(petSource.Contains("clickThrough = _cfg.ClickThrough", StringComparison.Ordinal)
                && petSource.Contains("petsBelowNormalWindows", StringComparison.Ordinal),
            "Z-order snapshot must expose clickThrough and petsBelowNormalWindows.");

        Assert(restackBody.Contains("IsPetDragActive", StringComparison.Ordinal)
                && restackBody.Contains("_zOrderRestackPending", StringComparison.Ordinal),
            "RestackPetWindows must defer repairs while a pet drag is active.");
        Assert(petSource.Contains("FlushPendingZOrderRestack()", StringComparison.Ordinal)
                && petSource.Contains("_zOrderRestackTimer", StringComparison.Ordinal),
            "Pet drag end must flush pending z-order repairs through the debounce timer.");

        Console.WriteLine("PASS: pet z-order guard catches non-topmost, split, main-behind-remote and fake-topmost states.");
    }

    /// <summary>
    /// 多屏环境不能依赖测试机的真实显示器，这里静态检查所有自动排序入口的屏幕来源：
    /// 托盘/排列方向/面板重置排序都必须落到 ConfiguredScreen()，显式 targetScreen 仍优先。
    /// </summary>
    static void CheckCatOrderScreenSelection()
    {
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        Assert(Regex.IsMatch(pet, @"public\s+void\s+ResetCatOrder\(\)\s*=>\s*ResetCatOrder\(ConfiguredScreen\(\)\);"),
            "Parameterless ResetCatOrder must sort on ConfiguredScreen().");
        Assert(!pet.Contains("ResetCatOrder(null)", StringComparison.Ordinal),
            "ResetCatOrder must not pass null and fall back to the main pet's current screen.");
        Assert(Regex.IsMatch(pet, @"var\s+wa\s*=\s*\(targetScreen\s*\?\?\s*ConfiguredScreen\(\)\)\.WorkingArea;"),
            "ResetCatOrder(Screen) must fall back to ConfiguredScreen(), not the current screen.");
        Assert(Regex.IsMatch(pet, @"public\s+void\s+SetCatLayout\([^)]*\)\s*\{[^{}]*ResetCatOrder\(\);", RegexOptions.Singleline),
            "SetCatLayout must reorder through the parameterless ResetCatOrder().");
        Assert(Regex.IsMatch(pet, @"layoutItems[\s\S]*?_companionCats\.TryGetValue\(item\.Id[\s\S]*?CompanionPositions\[item\.Key\]"),
            "ResetCatOrder must lay out custom companions together with real remote members.");
        Assert(pet.Contains("mainLargerThanRemote", StringComparison.Ordinal)
                && pet.Contains("blockTop - gap", StringComparison.Ordinal)
                && pet.Contains("blockLeft - gap", StringComparison.Ordinal),
            "A large main pet must be kept outside the other pets' rows/columns.");
        Assert(pet.Contains("!companion.Hidden", StringComparison.Ordinal)
                && pet.Contains("HideOtherPets", StringComparison.Ordinal),
            "ResetCatOrder must skip hidden companions and respect the global hide-other-pets switch.");

        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        Assert(Regex.IsMatch(panel, @"case\s+""room\.resetOrder"":\s*_app\.Pet\.BeginInvoke\(new Action\(_app\.Pet\.ResetCatOrder\)\);"),
            "Panel reset-order command must use the parameterless ResetCatOrder() overload.");
    }

    /// <summary>
    /// Ctrl 多选桌宠四项行为：Ctrl+A 条件与主角保留策略、起拖死区、整组贴边偏移，
    /// 以及 PetWindow 是否走统一的纯逻辑入口（静态源码检查）。
    /// </summary>
    static void CheckPetMultiSelectBehavior()
    {
        // Ctrl+A 必须已有选中；只认 Ctrl，Alt/Shift 不参与。
        Assert(PetSelectionLogic.ShouldSelectAllOnCtrlA(0x41, true, false, false, 1),
            "Ctrl+A must select all when at least one pet is selected.");
        Assert(PetSelectionLogic.ShouldSelectAllOnCtrlA(0x41, true, false, false, 3),
            "Ctrl+A must stay active with multiple selected pets.");
        Assert(!PetSelectionLogic.ShouldSelectAllOnCtrlA(0x41, true, false, false, 0),
            "Ctrl+A must do nothing when no pet is selected.");
        Assert(!PetSelectionLogic.ShouldSelectAllOnCtrlA(0x41, false, false, false, 2),
            "A without Ctrl must not select all pets.");
        Assert(!PetSelectionLogic.ShouldSelectAllOnCtrlA(0x41, true, true, false, 2),
            "Ctrl+Alt+A must not select all pets.");
        Assert(!PetSelectionLogic.ShouldSelectAllOnCtrlA(0x41, true, false, true, 2),
            "Ctrl+Shift+A must not select all pets.");
        Assert(!PetSelectionLogic.ShouldSelectAllOnCtrlA(0x42, true, false, false, 2),
            "Only the A key may select all pets.");

        // Ctrl+A 加所有桌宠（真实成员 + 自定义伙伴），主角原来选中就保留、原来没选就不主动加。
        var keepMain = PetSelectionLogic.BuildCtrlASelection(true, new long[] { 2, 3, 2 });
        Assert(keepMain.SelfSelected && keepMain.CatIds.SequenceEqual(new long[] { 2, 3 }),
            "Ctrl+A must preserve a self-selected main pet and select all remotes.");
        var noMain = PetSelectionLogic.BuildCtrlASelection(false, new long[] { 2, 3 });
        Assert(!noMain.SelfSelected && noMain.CatIds.SequenceEqual(new long[] { 2, 3 }),
            "Ctrl+A must not add the main pet when it was not selected.");
        var withCompanions = PetSelectionLogic.BuildCtrlASelection(false, new long[] { 2, -1000, 3, -1000, -1001 });
        Assert(!withCompanions.SelfSelected && withCompanions.CatIds.SequenceEqual(new long[] { 2, -1000, 3, -1001 }),
            "Ctrl+A must include negative synthetic companion ids and keep them distinct.");
        var onlyMain = PetSelectionLogic.BuildCtrlASelection(true, Array.Empty<long>());
        Assert(onlyMain.SelfSelected && onlyMain.CatIds.Length == 0,
            "Ctrl+A triggered while only the main pet is selected must keep it selected.");

        // 起拖死区：宽高分别判断，达到/超过都算，负方向同样正确。
        var drag = new Size(4, 4);
        Assert(!PetSelectionLogic.ExceedsDragThreshold(new Point(100, 100), new Point(103, 103), drag),
            "3px of jitter must stay inside the 4px drag dead zone.");
        Assert(PetSelectionLogic.ExceedsDragThreshold(new Point(100, 100), new Point(104, 100), drag),
            "Exactly 4px horizontally must start the drag.");
        Assert(PetSelectionLogic.ExceedsDragThreshold(new Point(100, 100), new Point(100, 96), drag),
            "Negative vertical movement beyond the threshold must start the drag.");
        Assert(PetSelectionLogic.ExceedsDragThreshold(new Point(100, 100), new Point(96, 100), drag),
            "Negative horizontal movement beyond the threshold must start the drag.");
        Assert(PetSelectionLogic.ExceedsDragThreshold(new Point(100, 100), new Point(101, 100), new Size(0, 0)),
            "Degenerate DragSize must fall back to at least 1px.");

        var wa = new Rectangle(0, 0, 1000, 800);
        AssertSnap(PetSelectionLogic.ComputeGroupSnapDelta(new Rectangle(3, 300, 200, 200), wa, 10),
            -3, 0, "left edge");
        AssertSnap(PetSelectionLogic.ComputeGroupSnapDelta(new Rectangle(797, 300, 200, 200), wa, 10),
            3, 0, "right edge");
        AssertSnap(PetSelectionLogic.ComputeGroupSnapDelta(new Rectangle(300, 3, 200, 200), wa, 10),
            0, -3, "top edge");
        AssertSnap(PetSelectionLogic.ComputeGroupSnapDelta(new Rectangle(300, 597, 200, 200), wa, 10),
            0, 3, "bottom edge");
        AssertSnap(PetSelectionLogic.ComputeGroupSnapDelta(new Rectangle(300, 300, 200, 200), wa, 10),
            0, 0, "no nearby edge");
        AssertSnap(PetSelectionLogic.ComputeGroupSnapDelta(new Rectangle(3, 300, 996, 200), wa, 10),
            1, 0, "nearer right side");

        // 负坐标多屏工作区、组比工作区宽/高时该轴不吸附。
        var negativeScreen = new Rectangle(-1920, -200, 1920, 1080);
        AssertSnap(PetSelectionLogic.ComputeGroupSnapDelta(new Rectangle(-1917, 300, 200, 200), negativeScreen, 10),
            -3, 0, "negative-origin left edge");
        AssertSnap(PetSelectionLogic.ComputeGroupSnapDelta(new Rectangle(-1915, 300, 2000, 200), negativeScreen, 10),
            0, 0, "group wider than working area");
        AssertSnap(PetSelectionLogic.ComputeGroupSnapDelta(new Rectangle(300, -195, 200, 1200), negativeScreen, 10),
            0, 0, "group taller than working area");

        // PetWindow 必须使用系统 DragSize、统一组吸附 helper，并在自己的 UI 线程清选中。
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        Assert(pet.Contains("SystemInformation.DragSize", StringComparison.Ordinal),
            "PetWindow must use SystemInformation.DragSize for the group drag dead zone.");
        Assert(pet.Contains("PetSelectionLogic.ComputeGroupSnapDelta", StringComparison.Ordinal),
            "PetWindow must snap a group through the shared ComputeGroupSnapDelta helper.");
        Assert(pet.Contains("PetSelectionLogic.ShouldSelectAllOnCtrlA", StringComparison.Ordinal) &&
               pet.Contains("GetForegroundWindow", StringComparison.Ordinal),
            "Ctrl+A must be gated by the shared helper and foreground-process check.");
        Assert(pet.Contains("ClearSelectionOnOutsideClick", StringComparison.Ordinal),
            "Outside-click selection clearing must be wired through ClearSelectionOnOutsideClick().");
        string selectAllBody = Regex.Match(pet, @"void\s+SelectAllRemoteCats\(\)[\s\S]*?\n    \}").Value;
        Assert(selectAllBody.Contains("BuildCtrlASelection", StringComparison.Ordinal) &&
               selectAllBody.Contains("_companionCats.Keys", StringComparison.Ordinal) &&
               !selectAllBody.Contains("ClearSelection", StringComparison.Ordinal),
            "SelectAllRemoteCats must select real members and companions without clearing the main pet.");

        Assert(pet.Contains("bool TryGetPetWindow(long id, out RemoteCatWindow cat)", StringComparison.Ordinal) &&
               pet.Contains("_selectedCatIds.Count(id => TryGetPetWindow(id, out _))", StringComparison.Ordinal),
            "Selection helpers must resolve both real members and custom companions.");
        Assert(pet.Contains("cat.DragMoved += OnCatDragMoved;", StringComparison.Ordinal) &&
               pet.Contains("cat.DragStarted += OnCatDragStarted;", StringComparison.Ordinal) &&
               pet.Contains("cat.DragEnded += OnCatDragEnded;", StringComparison.Ordinal),
            "Custom companions must use the same drag event pipeline as real members.");
        Assert(pet.Contains("SavePetPosition(pet.Id, pet.Cat, custom: false)", StringComparison.Ordinal) &&
               pet.Contains("SavePetPosition(id, cat, custom: true)", StringComparison.Ordinal) &&
               pet.Contains("CompanionCustomPositions", StringComparison.Ordinal),
            "Group/overlap moves must persist companion positions without writing synthetic ids into member state.");
        Assert(pet.Contains("AllPetWindows()", StringComparison.Ordinal) &&
               pet.Contains("_companionCats.Keys", StringComparison.Ordinal),
            "PetWindow must iterate companions in cross-pet operations.");

        Console.WriteLine("PASS: Ctrl multi-select (Ctrl+A preserves main selection, drag dead zone, group snapping, outside-click clear).");
    }

    static void CheckPetGridLogic()
    {
        var cell = PetGridLogic.CellSize(new Size(200, 211), 8);
        Assert(cell.Width == 208 && cell.Height == 219,
            "Grid cells must grow with the configured gap.");
        var noGap = PetGridLogic.CellSize(new Size(200, 200), 0);
        Assert(noGap.Width == 200 && noGap.Height == 200,
            "Zero grid spacing must make adjacent cells touch the selection box exactly.");

        var wa = new Rectangle(0, 0, 1000, 800);
        var topLeft = PetGridLogic.SnapVisibleRect(new Rectangle(0, 0, 200, 211), wa, cell, 130);
        Assert(topLeft == new Point(0, -130),
            "The first grid cell must start at the top-left of the working area and subtract the bubble headroom.");

        var secondColumn = PetGridLogic.SnapVisibleRect(new Rectangle(210, 10, 200, 211), wa, cell, 130);
        Assert(secondColumn == new Point(208, -130),
            "A pet just past the first cell width must snap to the second column.");

        var bottomRight = PetGridLogic.SnapVisibleRect(new Rectangle(790, 590, 200, 211), wa, cell, 130);
        Assert(bottomRight == new Point(624, 308),
            "Grid snapping must clamp to the last fully visible column and row.");

        var leftScreen = new Rectangle(-1920, 0, 1920, 1080);
        var negative = PetGridLogic.SnapVisibleRect(new Rectangle(-1920, 0, 200, 211), leftScreen, cell, 130);
        Assert(negative == new Point(-1920, -130),
            "Multi-monitor work areas with negative origins must keep the grid anchored on that screen.");

        var blocked = PetGridLogic.SnapVisibleRect(
            new Rectangle(0, 0, 200, 211), wa, cell, 130,
            new[] { new Rectangle(0, 0, 200, 211) });
        Assert(blocked == new Point(208, -130),
            "An occupied grid cell must fall through to the nearest free cell.");

        var rightAligned = PetGridLogic.SnapVisibleRect(
            new Rectangle(800, 0, 200, 211), wa, cell, 130, null, alignRight: true);
        Assert(rightAligned == new Point(800, -130),
            "Right-aligned grids must anchor the first column at the right edge.");
        var rightNearLeft = PetGridLogic.SnapVisibleRect(
            new Rectangle(0, 0, 200, 211), wa, cell, 130, null, alignRight: true);
        Assert(rightNearLeft == new Point(176, -130),
            "Right-aligned grids must still clamp to the last fully visible column on the left.");

        Assert(PetGridLogic.ColumnLeft(wa, 200, 208, 0, true) == 800 &&
               PetGridLogic.ColumnLeft(wa, 200, 208, 1, true) == 592 &&
               PetGridLogic.ColumnLeft(wa, 200, 208, 0, false) == 0,
            "Auto-fill columns must count from the configured left/right grid anchor.");
        Assert(PetGridLogic.ColumnLeft(wa, 200, 208, 99, false) == 624,
            "Auto-fill columns must clamp to the last fully visible column.");
        Assert(PetGridLogic.ColumnIndex(new Rectangle(800, 0, 200, 211), wa, 208, true) == 0 &&
               PetGridLogic.ColumnIndex(new Rectangle(592, 0, 200, 211), wa, 208, true) == 1 &&
               PetGridLogic.ColumnIndex(new Rectangle(208, 0, 200, 211), wa, 208, false) == 1,
            "Auto-fill must order pets by distance from the anchor so the remaining order is preserved.");

        var tall = new Rectangle(0, 0, 1000, 1776);
        Point Target(List<(int Index, Point VisibleTopLeft)> layout, int index)
            => layout.First(item => item.Index == index).VisibleTopLeft;

        // Windows 桌面自动排列：从顶部开始逐列向下填满，列放不下就换下一列。
        var overflowColumn = PetGridLogic.PackColumns(
            new[]
            {
                new Rectangle(800, 0, 200, 200),
                new Rectangle(800, 208, 200, 200),
                new Rectangle(800, 416, 200, 200),
                new Rectangle(800, 624, 200, 200),
                new Rectangle(800, 832, 200, 200),
            },
            wa, new Size(208, 208), true);
        Assert(overflowColumn.Count == 5 &&
               overflowColumn.Count(item => item.VisibleTopLeft.X == 800) == 3 &&
               overflowColumn.Count(item => item.VisibleTopLeft.X == 592) == 2 &&
               Target(overflowColumn, 3) == new Point(592, 0) &&
               Target(overflowColumn, 4) == new Point(592, 208),
            "Auto-fill must fill a column from the top, then continue in the next column toward the anchor.");

        // 满列拖动：第一列 8 只，最后一只移到第二列；第二列顶部补回第一列，整体保持紧凑。
        var fullColumnBoxes = new List<Rectangle>();
        for (int row = 0; row < 8; row++) fullColumnBoxes.Add(new Rectangle(800, row * 208, 200, 200));
        for (int row = 0; row < 7; row++) fullColumnBoxes.Add(new Rectangle(592, row * 208, 200, 200));
        fullColumnBoxes[7] = new Rectangle(592, 7 * 208, 200, 200);
        var fullColumn = PetGridLogic.PackColumns(
            fullColumnBoxes, tall, new Size(208, 208), true);
        Assert(Target(fullColumn, 8) == new Point(800, 7 * 208),
            "Moving the bottom pet out of a full column must pull the next column's top into the free slot.");
        Assert(Target(fullColumn, 7) == new Point(592, 6 * 208) &&
               fullColumn.Count(item => item.VisibleTopLeft.X == 800) == 8 &&
               fullColumn.Count(item => item.VisibleTopLeft.X == 592) == 7,
            "The moved pet must land at the bottom of the second column, with no empty column left behind.");

        // 不允许空列：把一只拖到第三列，但前面列还有位置时会自动排回前面的列。
        var noEmptyColumn = PetGridLogic.PackColumns(
            new[]
            {
                new Rectangle(800, 0, 200, 200),
                new Rectangle(800, 208, 200, 200),
                new Rectangle(176, 416, 200, 200),
            },
            wa, new Size(208, 208), true);
        Assert(noEmptyColumn.Count(item => item.VisibleTopLeft.X == 176) == 0 &&
               noEmptyColumn.Count(item => item.VisibleTopLeft.X == 800) == 3,
            "Windows-style auto-arrange must never leave an empty column while a later column has pets.");

        var leftAnchored = PetGridLogic.PackColumns(
            new[]
            {
                new Rectangle(0, 0, 200, 200),
                new Rectangle(0, 208, 200, 200),
                new Rectangle(0, 416, 200, 200),
                new Rectangle(0, 624, 200, 200),
                new Rectangle(0, 832, 200, 200),
            },
            wa, new Size(208, 208), false);
        Assert(leftAnchored.Count(item => item.VisibleTopLeft.X == 0) == 3 &&
               leftAnchored.Count(item => item.VisibleTopLeft.X == 208) == 2,
            "The only difference from Windows is the configurable left/right grid anchor.");

        var clampedTop = PetGridLogic.PackColumns(
            new[] { new Rectangle(800, 832, 200, 200) },
            wa, new Size(208, 208), true);
        Assert(clampedTop.Count == 1 && clampedTop[0].VisibleTopLeft == new Point(800, 0),
            "A pet dropped near the bottom must snap back into the top-anchored Windows arrangement.");

        var blockedPack = PetGridLogic.PackColumns(
            new[]
            {
                new Rectangle(800, 0, 200, 200),
                new Rectangle(800, 208, 200, 200),
            },
            wa, new Size(208, 208), true,
            blockers: new[] { new Rectangle(800, 0, 200, 200) });
        Assert(blockedPack.Count == 2 &&
               blockedPack.All(item => item.VisibleTopLeft != new Point(800, 0)),
            "Auto-fill must skip the cell blocked by the main pet instead of stacking onto it.");

        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        string config = ReadRepoSource("src", "Core", "Config.cs");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string web = ReadRepoSource("wwwroot", "app.js");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        Assert(config.Contains("AlignPetsToGrid", StringComparison.Ordinal) &&
               config.Contains("GridAlignRight", StringComparison.Ordinal) &&
               pet.Contains("SnapPetsToGrid", StringComparison.Ordinal) &&
               pet.Contains("AlignPetsToGrid", StringComparison.Ordinal) &&
               pet.Contains("GridAlignRight", StringComparison.Ordinal) &&
               pet.Contains("SetGridAlignment", StringComparison.Ordinal),
            "Grid alignment and its left/right anchor must be persisted and applied by PetWindow.");
        Assert(panel.Contains("alignPetsToGrid", StringComparison.Ordinal) &&
               web.Contains("data-switch=\"alignPetsToGrid\"", StringComparison.Ordinal) &&
               i18n.Contains("settings.window.alignGrid.title", StringComparison.Ordinal),
            "The settings page must expose the grid-alignment switch.");
        Assert(config.Contains("GridSpacing", StringComparison.Ordinal) &&
               pet.Contains("CatGridRect", StringComparison.Ordinal) &&
               pet.Contains("_cfg.GridSpacing", StringComparison.Ordinal) &&
               panel.Contains("gridSpacing", StringComparison.Ordinal) &&
               web.Contains("setGridSpacing", StringComparison.Ordinal) &&
               i18n.Contains("settings.window.gridSpacing.title", StringComparison.Ordinal),
            "Grid cells must use the uniform selection-box size with a configurable spacing.");
        Assert(pet.Contains("tray.mainAlignGrid", StringComparison.Ordinal) &&
               pet.Contains("_alignGridItem", StringComparison.Ordinal) &&
               pet.Contains("ToggleMainGridAlignment", StringComparison.Ordinal),
            "The main pet tray menu must expose a main-specific grid-alignment toggle.");
        Assert(config.Contains("GridAutoFill", StringComparison.Ordinal) &&
               pet.Contains("AutoFillGridGaps", StringComparison.Ordinal) &&
               pet.Contains("_cfg.GridAutoFill", StringComparison.Ordinal) &&
               pet.Contains("QueueAutoFillGridGaps", StringComparison.Ordinal) &&
               panel.Contains("gridAutoFill", StringComparison.Ordinal),
            "Grid auto-fill must persist, apply on member removal and be exposed through boot/settings.set.");
        string onPetMoved = Regex.Match(pet, @"void OnPetMoved\(long id, Point _\)[\s\S]*?\n    \}").Value;
        string placementRules = Regex.Match(pet, @"void ApplyPlacementRules\(\)[\s\S]*?\n    \}").Value;
        Assert(pet.Contains("PackColumns", StringComparison.Ordinal) &&
               onPetMoved.Contains("AutoFillGridGaps", StringComparison.Ordinal) &&
               placementRules.Contains("AutoFillGridGaps", StringComparison.Ordinal),
            "Auto-fill must repack like Windows desktop auto-arrange after any drag or layout change.");
        string remote = ReadRepoSource("src", "Pet", "RemoteCatWindow.cs");
        string nativeEn = ReadRepoSource("wwwroot", "locales", "native-en.json");
        Assert(remote.Contains("remote.positionStrategy", StringComparison.Ordinal) &&
               remote.Contains("PositionStrategyRequested", StringComparison.Ordinal) &&
               remote.Contains("remote.positionAutoFill", StringComparison.Ordinal) &&
               pet.Contains("PositionStrategyRequested += SetGridAutoFill", StringComparison.Ordinal) &&
               pet.Contains("void SetGridAutoFill(bool enabled)", StringComparison.Ordinal) &&
               nativeEn.Contains("remote.positionStrategy", StringComparison.Ordinal),
            "The remote pet context menu must expose keep-slot and auto-fill position strategy entries.");
        Assert(web.Contains("id=\"setGridPosition\"", StringComparison.Ordinal) &&
               web.Contains("data-grid-position=\"fill\"", StringComparison.Ordinal) &&
               web.Contains("gridAutoFill", StringComparison.Ordinal) &&
               i18n.Contains("settings.window.gridPosition.title", StringComparison.Ordinal),
            "The settings page must expose the keep-slot/auto-fill position strategy.");
        Assert(web.Contains("id=\"roomPositionSettingsBtn\"", StringComparison.Ordinal) &&
               web.Contains("openPositionStrategySettings", StringComparison.Ordinal) &&
               web.Contains("flashSettingsRow", StringComparison.Ordinal) &&
               i18n.Contains("room.positionStrategy.open", StringComparison.Ordinal),
            "The multiplayer page must link to the pet position group and highlight it.");
        Assert(web.Contains("settings-fold-gameMode", StringComparison.Ordinal) &&
               web.Contains("data-page=\"window\"", StringComparison.Ordinal) &&
               web.Contains("gameRuleItem", StringComparison.Ordinal),
            "The game-mode block and its process rules must move into the Pet & window page's fold.");

        Console.WriteLine("PASS: grid cells use the uniform selection box and the main pet has a dedicated tray toggle.");
    }

    static void CheckPetLayoutPlacement()
    {
        // 昵称条底边必须按实际绘制公式计算：基础高度 32 的一半此前漏算，导致拖到底部时下沉 16px。
        double bar1 = RemoteCatWindow.BarBottomFraction(1.0);
        Assert(Math.Abs(bar1 - 211.0 / 200.0) < 0.0001,
            "Visible nickname bar bottom must match the drawn 32px pill bottom.");
        Assert(RemoteCatWindow.H == RemoteCatWindow.StageH + RemoteCatWindow.NameBarShadowMargin &&
               RemoteCatWindow.NameBarShadowMargin == 10,
            "Remote window must reserve a 10px transparent margin below the nickname bar for its shadow.");
        Assert(Math.Abs(RemoteCatWindow.Headroom + RemoteCatWindow.CatSize * bar1 - RemoteCatWindow.StageH) < 0.0001,
            "Bar-visible visible bottom must align with the remote stage bottom, not the shadow margin.");
        double pill2 = Math.Max(32.0, 13.5 * 2.0 * 1.35);
        double rawBar2 = Math.Min(
            (double)RemoteCatWindow.StageH,
            RemoteCatWindow.Headroom + 179.0 + (pill2 + 32.0) / 2.0);
        double expectedBar2 = (rawBar2 - RemoteCatWindow.Headroom) / 200.0;
        Assert(Math.Abs(RemoteCatWindow.BarBottomFraction(2.0) - expectedBar2) < 0.0001 &&
               RemoteCatWindow.BarBottomFraction(2.0) <= RemoteCatWindow.CatH / (double)RemoteCatWindow.CatSize + 0.0001,
            "Scaled nickname bar bottom must follow the same formula as drawing and clamp to the visible stage bottom.");
        Assert(Math.Abs(RemoteCatWindow.VisibleBottomFraction(true, 0.8946, 1.0) - bar1) < 0.0001 &&
               Math.Abs(RemoteCatWindow.VisibleBottomFraction(false, 0.8946, 1.0) - 0.8946) < 0.0001,
            "Bar visible must use the pill bottom; bar hidden must use the body alpha bottom.");
        Assert(PetLayoutLogic.Gap(1f) == 10 && PetLayoutLogic.Gap(0.5f) == 6,
            "Horizontal/vertical layout must share one gap rule with a minimum of 6px.");

        var wa = new Rectangle(0, 0, 1000, 800);
        int gap = PetLayoutLogic.Gap(1f);
        var sizes = new[]
        {
            new Size(200, 211),
            new Size(200, 211),
            new Size(200, 211),
        };
        var horizontal = PetLayoutLogic.ArrangeHorizontal(wa, sizes, 130, gap, 600, wa.Bottom);
        Assert(horizontal.Count == 3 &&
               horizontal[0] == new Point(400, 459) &&
               horizontal[1] == new Point(190, 459) &&
               horizontal[2] == new Point(400, 238),
            "Horizontal ordering must fill right-to-left at the taskbar baseline, then wrap upward.");

        // 模拟“主角隐藏底栏”后重置排序：主角色可见底部贴任务栏，其他角色仍按昵称条底部贴任务栏，
        // 不能按主角身体矩形推导而整体下沉到任务栏中部。
        var mainBarHidden = new Rectangle(wa.Right - 231, wa.Bottom - 179, 200, 179);
        var existingRemote = new Rectangle(wa.Right - 441, wa.Bottom - 211, 200, 211);
        var nextAfterHiddenBar = PetLayoutLogic.NextHorizontal(
            wa, 200, 130, 211, 211, new[] { mainBarHidden, existingRemote }, gap);
        Assert(nextAfterHiddenBar == new Point(wa.Right - 651, wa.Bottom - 341),
            "New horizontal pets must append left of existing pets and keep the taskbar baseline even when the main bar is hidden.");

        // 重置排序后的槽位与新角色默认落点必须一致：新角色接到最左侧，而不是误判整排已满后跳到上一行。
        int mainLeft = wa.Right - 231;
        int rightEdge = mainLeft - gap;
        var reset = PetLayoutLogic.ArrangeHorizontal(wa, new[] { new Size(200, 211), new Size(200, 211) }, 130, gap, rightEdge, wa.Bottom);
        var occupied = new[]
        {
            new Rectangle(mainLeft, wa.Bottom - 211, 200, 211),
            new Rectangle(reset[0].X, reset[0].Y + 130, 200, 211),
            new Rectangle(reset[1].X, reset[1].Y + 130, 200, 211),
        };
        var appended = PetLayoutLogic.NextHorizontal(wa, 200, 130, 211, 211, occupied, gap);
        Assert(reset[0] == new Point(rightEdge - 200, wa.Bottom - 341) &&
               reset[1] == new Point(rightEdge - 410, wa.Bottom - 341) &&
               appended == new Point(reset[1].X - 210, wa.Bottom - 341),
            "New pets must continue the reset row on the left instead of spawning in an upper row.");

        // 纵向同样按可见高度推进；第一列排满后换到左侧下一列，从顶部向下。
        int mainTop = wa.Bottom - 331 + 120;
        var vertical = PetLayoutLogic.ArrangeVertical(wa, sizes, 130, gap, wa.Right, mainTop - gap);
        Assert(vertical.Count == 3 &&
               vertical[0] == new Point(800, 238) &&
               vertical[1] == new Point(800, 17) &&
               vertical[2] == new Point(590, -130),
            "Vertical ordering must stack upward above the main pet, then continue from the top of the next column.");
        var verticalOccupied = new[]
        {
            new Rectangle(mainLeft, mainTop, 200, 211),
            new Rectangle(800, vertical[0].Y + 130, 200, 211),
            new Rectangle(800, vertical[1].Y + 130, 200, 211),
        };
        var nextVertical = PetLayoutLogic.NextVertical(wa, 200, 130, 211, verticalOccupied, gap);
        Assert(nextVertical == vertical[2],
            "New vertical pets must fill the next free slot with the same geometry as reset ordering.");

        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        string remote = ReadRepoSource("src", "Pet", "RemoteCatWindow.cs");
        string logic = ReadRepoSource("src", "Pet", "PetLayoutLogic.cs");
        Assert(remote.Contains("NameBarHeight", StringComparison.Ordinal) &&
               remote.Contains("BarBottomFraction", StringComparison.Ordinal) &&
               remote.Contains("(pillH + NameBarBaseHeight) / 2.0", StringComparison.Ordinal) &&
               remote.Contains("VisibleBottomFraction(_barVisible, BodyVisibleBottomFraction(), _remoteNameScale)", StringComparison.Ordinal),
            "Remote nickname bar geometry must be shared between drawing and bottom snapping.");
        string resetOrder = Regex.Match(pet, @"public\s+void\s+ResetCatOrder\(Screen targetScreen\)[\s\S]*?\n    \}").Value;
        Assert(resetOrder.Contains("PetLayoutLogic.ArrangeHorizontal", StringComparison.Ordinal) &&
               resetOrder.Contains("PetLayoutLogic.ArrangeVertical", StringComparison.Ordinal) &&
               resetOrder.Contains("mainBarHiddenAtBottom", StringComparison.Ordinal) &&
               !resetOrder.Contains("mainCatBottom", StringComparison.Ordinal),
            "Reset ordering must use shared visible-bottom geometry and must not derive remote rows from the main window box.");
        string defaultPoint = Regex.Match(pet, @"Point\s+DefaultCatPoint\(RemoteCatWindow cat\)[\s\S]*?\n    \}").Value;
        Assert(defaultPoint.Contains("PetLayoutLogic.NextHorizontal", StringComparison.Ordinal) &&
               defaultPoint.Contains("PetLayoutLogic.NextVertical", StringComparison.Ordinal) &&
               pet.Contains("PlaceNewCat(id, cat)", StringComparison.Ordinal) &&
               pet.Contains("PlaceNewCompanion(companion, cat)", StringComparison.Ordinal) &&
               logic.Contains("NextHorizontal", StringComparison.Ordinal) &&
               logic.Contains("NextVertical", StringComparison.Ordinal),
            "Default placement must share spacing and visible-bottom geometry with reset ordering.");
        Console.WriteLine("PASS: horizontal/vertical pet ordering keeps visible bottoms on the taskbar and appends new pets in place.");
    }

    static void CheckMainGridAndGameModeScale()
    {
        var defaults = new Settings();
        Assert(!defaults.MainAlignToGrid,
            "Main pet must stay out of grid snapping by default.");
        Assert(defaults.GameModeRemoteFollowMainScale && Math.Abs(defaults.GameModeRemoteScale - 1.0) < 0.0001,
            "Game-mode remote size must follow the game-mode main size by default.");

        var cfg = new Settings
        {
            MainAlignToGrid = false,
            GameModeRemoteFollowMainScale = false,
            GameModeRemoteScale = 9.0,
            GridAutoFill = true,
        };
        ConfigStore.Save(cfg);
        var loaded = ConfigStore.Load();
        Assert(!loaded.MainAlignToGrid && !loaded.GameModeRemoteFollowMainScale,
            "Main-grid participation and game-mode remote-follow flags must persist.");
        Assert(loaded.GridAutoFill,
            "The keep-slot/auto-fill position strategy must persist across restarts.");
        Assert(!new Settings().GridAutoFill,
            "Auto-fill must be off by default so existing users keep their positions.");
        Assert(Math.Abs(loaded.GameModeRemoteScale - 2.0) < 0.0001,
            "Game-mode remote size must be clamped to the supported 25%–200% range.");

        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        string config = ReadRepoSource("src", "Core", "Config.cs");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string web = ReadRepoSource("wwwroot", "app.js");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        string en = ReadRepoSource("wwwroot", "locales", "native-en.json");
        Assert(config.Contains("MainAlignToGrid", StringComparison.Ordinal) &&
               config.Contains("GameModeRemoteFollowMainScale", StringComparison.Ordinal) &&
               config.Contains("GameModeRemoteScale", StringComparison.Ordinal),
            "Config must persist main-grid and game-mode remote size options.");
        Assert(pet.Contains("MainGridAlignmentActive", StringComparison.Ordinal) &&
               pet.Contains("SnapMainToGrid", StringComparison.Ordinal) &&
               pet.Contains("MainCatGridRect", StringComparison.Ordinal) &&
               pet.Contains("IsGameModeProfileActive", StringComparison.Ordinal) &&
               pet.Contains("SyncGameModeProfileLive", StringComparison.Ordinal),
            "PetWindow must implement main grid snapping, size parity and game-mode profile routing.");
        string mainScaleBody = Regex.Match(pet, @"void ApplyMainScalePreset\(double value\)[\s\S]*?\n    \}").Value;
        string remoteScaleBody = Regex.Match(pet, @"void ApplyRemoteScale\(double value, bool gameModeProfileAtOpen = false\)[\s\S]*?\n    \}").Value;
        Assert(mainScaleBody.Contains("_mainMenuGameModeProfileActive", StringComparison.Ordinal) &&
               mainScaleBody.Contains("只保存游戏模式配置", StringComparison.Ordinal) &&
               remoteScaleBody.Contains("gameModeProfileAtOpen", StringComparison.Ordinal) &&
               remoteScaleBody.Contains("保持普通模式的同步开关不变", StringComparison.Ordinal),
            "Tray size handlers must stick to the game-mode profile captured at menu open and never write normal config after a mode race.");
        Assert(panel.Contains("mainAlignToGrid", StringComparison.Ordinal) &&
               panel.Contains("gameModeRemoteFollowMain", StringComparison.Ordinal) &&
               panel.Contains("gameModeRemoteScale", StringComparison.Ordinal),
            "Boot/settings.set must expose the new main-grid and game-mode remote size fields.");
        Assert(web.Contains("data-switch=\"mainAlignToGrid\"", StringComparison.Ordinal) &&
               web.Contains("setGameModeRemoteScale", StringComparison.Ordinal) &&
               web.Contains("gameModeRemoteFollowMain", StringComparison.Ordinal) &&
               i18n.Contains("settings.window.mainAlignGrid.title", StringComparison.Ordinal) &&
               i18n.Contains("settings.window.gameModeCustom.remoteScale.title", StringComparison.Ordinal),
            "Settings UI and i18n must expose main-grid participation and game-mode remote size.");
        Assert(web.Contains("gridMainParity", StringComparison.Ordinal) &&
               web.Contains("settings.window.remoteScale.gridLocked", StringComparison.Ordinal) &&
               i18n.Contains("settings.window.remoteScale.gridLocked", StringComparison.Ordinal),
            "Remote follow-main must render as a locked, checked option while main grid alignment is on.");
        Assert(pet.Contains("tray.gameModeSuffix", StringComparison.Ordinal) &&
               en.Contains("tray.gameModeSuffix", StringComparison.Ordinal) &&
               en.Contains("tray.mainAlignGrid", StringComparison.Ordinal),
            "Tray menus must label game-mode size controls and the main-specific grid action.");

        Console.WriteLine("PASS: main grid participation, size parity and game-mode remote size profile.");
    }

    static void CheckAtlasRoleLabels()
    {
        var catalog = new Catalog();
        catalog.DictCharacter["1402"] = "秧秧";
        catalog.DictCharacter["1610"] = "秧秧・玄翎";
        Assert(catalog.RoleName("character_skin", "role_1402_1001.png") == "秧秧",
            "Normal character role labels must come from the character dictionary.");
        Assert(catalog.RoleName("character_skin", "role_1610_1001.png") == "秧秧・玄翎",
            "SP character names that contain a middle dot must not be truncated.");
        Assert(catalog.RoleName("emote", "emote_1610_happy.png") == "秧秧・玄翎",
            "Emote role labels must use the full SP character name too.");
        Assert(catalog.RoleNameByRoleId(1610) == "秧秧・玄翎" && catalog.RoleNameByRoleId(0) == "",
            "Role-name lookup by gameRoleId must handle valid and missing ids.");

        string web = ReadRepoSource("wwwroot", "app.js");
        int start = web.IndexOf("function roleLabelInfo", StringComparison.Ordinal);
        int end = web.IndexOf("function roleLabelOf", start, StringComparison.Ordinal);
        string body = start >= 0 && end > start ? web.Substring(start, end - start) : "";
        Assert(body.Contains("roleName", StringComparison.Ordinal) &&
               body.Contains("lastIndexOf", StringComparison.Ordinal) &&
               body.Contains("series", StringComparison.Ordinal),
            "Atlas role labels must prefer the native roleName and only strip a confirmed skin-series suffix.");

        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        Assert(panel.Contains("roleName", StringComparison.Ordinal) &&
               panel.Contains("RoleNameByRoleId", StringComparison.Ordinal),
            "Atlas/bag payloads must carry the untruncated role name for the filter dropdown.");

        Console.WriteLine("PASS: atlas role labels preserve SP character names.");
    }

    static void CheckPetScalePlacement()
    {
        var wa = new Rectangle(0, 0, 1920, 1080);
        const int tolerance = 40;

        // 单只右下角桌宠：缩小后右边缘/下边缘保持不动，不会离角落越来越远。
        var bottomRight = PetScalePlacement.Reposition(
            new[] { new Rectangle(1520, 800, 200, 200) },
            new[] { new Size(100, 100) }, wa, tolerance);
        Assert(bottomRight.Length == 1 && bottomRight[0] == new Point(1620, 900),
            "A bottom-right pet must keep its right/bottom gap when shrinking.");

        var topLeft = PetScalePlacement.Reposition(
            new[] { new Rectangle(40, 30, 200, 200) },
            new[] { new Size(100, 100) }, wa, tolerance);
        Assert(topLeft[0] == new Point(40, 30),
            "A top-left pet must stay anchored at the top-left corner.");

        var leftScreen = new Rectangle(-1920, 0, 1920, 1080);
        var leftBottom = PetScalePlacement.Reposition(
            new[] { new Rectangle(-300, 800, 200, 200) },
            new[] { new Size(100, 100) }, leftScreen, tolerance);
        Assert(leftBottom[0] == new Point(-200, 900),
            "Negative-origin secondary screens must keep the same bottom-right anchor.");

        var centered = PetScalePlacement.Reposition(
            new[] { new Rectangle(860, 440, 200, 200) },
            new[] { new Size(100, 100) }, wa, tolerance);
        Assert(centered[0] == new Point(910, 490),
            "A centered pet must scale around its own center.");

        // 两只右下角桌宠整组缩小：组的外缘不动，间距按同一比例缩小，队形不拆散。
        var group = PetScalePlacement.Reposition(
            new[] { new Rectangle(1400, 800, 100, 100), new Rectangle(1520, 800, 100, 100) },
            new[] { new Size(50, 50), new Size(50, 50) }, wa, tolerance);
        Assert(group[0] == new Point(1510, 850) && group[1] == new Point(1570, 850),
            "A bottom-right group must scale its spacing around the anchored corner.");

        // 居中队伍：围绕组中心缩放，左右对称保持。
        var centeredGroup = PetScalePlacement.Reposition(
            new[] { new Rectangle(860, 440, 100, 100), new Rectangle(960, 440, 100, 100) },
            new[] { new Size(50, 50), new Size(50, 50) }, wa, tolerance);
        Assert(centeredGroup[0] == new Point(910, 440) && centeredGroup[1] == new Point(960, 440),
            "A centered group must shrink symmetrically around the group center.");

        // 放大也不能把桌宠推出工作区。
        var clamped = PetScalePlacement.Reposition(
            new[] { new Rectangle(1700, 1000, 100, 80) },
            new[] { new Size(400, 300) }, wa, tolerance);
        Assert(clamped[0].X >= wa.Left && clamped[0].X + 400 <= wa.Right
                && clamped[0].Y >= wa.Top && clamped[0].Y + 300 <= wa.Bottom,
            "Scaling up must clamp the window to the screen working area.");

        // 整组放大越界时整体平移，不能逐只 clamp 把队形压到右边缘。
        var shiftedGroup = PetScalePlacement.Reposition(
            new[] { new Rectangle(100, 400, 100, 100), new Rectangle(700, 400, 100, 100) },
            new[] { new Size(270, 270), new Size(270, 270) }, wa, tolerance);
        Assert(shiftedGroup[0] == new Point(30, 400) && shiftedGroup[1] == new Point(1650, 400),
            "An oversized group must shift as a whole so its spacing stays intact.");

        Assert(PetScalePlacement.Reposition(Array.Empty<Rectangle>(), Array.Empty<Size>(), wa, tolerance).Length == 0,
            "Empty placement input must stay a no-op.");

        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        Assert(pet.Contains("PetScalePlacement.Reposition", StringComparison.Ordinal)
                && pet.Contains("RepositionMainAfterScale", StringComparison.Ordinal)
                && pet.Contains("RepositionScaledPets", StringComparison.Ordinal)
                && pet.Contains("SnapshotOtherPetBounds", StringComparison.Ordinal)
                && pet.Contains("UpdateOtherPetScalesWithLayout", StringComparison.Ordinal),
            "Main and grouped pet scaling must use the shared placement helper.");
        Assert(pet.Contains("mainGroup = _cfg.RemoteFollowMainScale", StringComparison.Ordinal)
                && pet.Contains("oldRects.Add(mainOldVisible)", StringComparison.Ordinal)
                && pet.Contains("RemoteVisibleBounds", StringComparison.Ordinal)
                && pet.Contains("MainVisibleBounds", StringComparison.Ordinal),
            "When remote pets follow the main pet's scale, the main pet must join the same formation group.");
        Assert(pet.Contains("RemoteWindowPoint", StringComparison.Ordinal)
                && pet.Contains("MainWindowPoint", StringComparison.Ordinal),
            "Layout must anchor visible content, not transparent bubble/margin window bounds.");
        string config = ReadRepoSource("src", "Core", "Config.cs");
        string state = ReadRepoSource("src", "Core", "StateStore.cs");
        Assert(config.Contains("HasPetPosition", StringComparison.Ordinal)
                && state.Contains("hasPetPosition", StringComparison.Ordinal)
                && pet.Contains("cfg.HasPetPosition ?", StringComparison.Ordinal),
            "Negative main-pet coordinates on left-side monitors must be restored instead of treated as unset.");
        Assert(pet.Contains("_cfg.PetX = Left", StringComparison.Ordinal)
                && pet.Contains("SavePetPosition(entry.Id, entry.Cat, custom: false)", StringComparison.Ordinal),
            "Repositioned pets must persist their new anchors without marking them user-custom.");
        Assert(pet.Contains("MovePetWindow", StringComparison.Ordinal)
                && pet.Contains("RestoreAutoGameModePositions", StringComparison.Ordinal),
            "Exiting game mode must restore both config positions and actual member windows.");
        Assert(!pet.Contains("ClampCatToScreen", StringComparison.Ordinal)
                && !pet.Contains("ClampCompanionToScreen", StringComparison.Ordinal),
            "The old top-left clamp must be replaced by group-aware placement.");

        Console.WriteLine("PASS: scale anchoring keeps corners, centers and multiplayer formations stable.");
    }

    /// <summary>
    /// 底栏点击回归：底栏/轮盘/宝箱的 OnMouseDown 提前返回后，OnMouseUp 不能沿用上一次拖动的
    /// _moved/_dragOrigin 执行贴边、保存或重叠重排。静态锁定显式拖动状态与守卫顺序。
    /// </summary>
    static void CheckPetBarClickDragRegression()
    {
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        Assert(pet.Contains("bool _dragGesture;", StringComparison.Ordinal),
            "PetWindow must track whether the current left-button gesture started on the character.");
        Assert(pet.Contains("void ResetDragGesture()", StringComparison.Ordinal) &&
               pet.Contains("void BeginDragGesture()", StringComparison.Ordinal),
            "PetWindow must reset stale drag state on non-drag presses and begin it only for character drags.");
        Assert(Regex.IsMatch(pet, @"if\s*\(!_dragging\s*\|\|\s*!_dragGesture\)"),
            "OnMouseMove must require both an active drag and a character-started gesture.");

        string mouseDown = Regex.Match(pet,
            @"protected\s+override\s+void\s+OnMouseDown\(MouseEventArgs\s+e\)[\s\S]*?\n    \}").Value;
        Assert(mouseDown.Contains("ResetDragGesture();", StringComparison.Ordinal),
            "OnMouseDown must clear the previous drag state before dispatching bar/chest/wheel clicks.");
        Assert(Regex.Matches(mouseDown, @"BeginDragGesture\(\);").Count == 3,
            "Only the clickable widget branch, the Ctrl character branch and the plain character branch may begin a drag gesture.");

        string mouseUp = Regex.Match(pet,
            @"protected\s+override\s+void\s+OnMouseUp\(MouseEventArgs\s+e\)[\s\S]*?\n    \}").Value;
        int guard = mouseUp.IndexOf("if (!_dragGesture) return;", StringComparison.Ordinal);
        int snap = mouseUp.IndexOf("SnapToWorkingArea(Location, Cursor.Position)", StringComparison.Ordinal);
        int saveX = mouseUp.IndexOf("_cfg.PetX = Left", StringComparison.Ordinal);
        int saveCfg = mouseUp.IndexOf("Save();", StringComparison.Ordinal);
        int geometry = mouseUp.IndexOf("GeometryChanged?.Invoke();", StringComparison.Ordinal);
        int overlaps = mouseUp.IndexOf("ResolveOverlaps();", StringComparison.Ordinal);
        Assert(guard >= 0,
            "OnMouseUp must return immediately when the gesture did not start on the character.");
        Assert(snap > guard && saveX > guard && saveCfg > guard && geometry > guard && overlaps > guard,
            "Snap/save/geometry/overlap finalization must run only after the explicit drag-gesture guard.");
        Assert(Regex.IsMatch(mouseUp,
                @"bool\s+dragged\s*=\s*_moved;[\s\S]*?if\s*\(dragged\)\s*\{[\s\S]*?SnapToWorkingArea\(Location,\s*Cursor\.Position\);[\s\S]*?if\s*\(dragged\)\s*\{[\s\S]*?_cfg\.PetX\s*=\s*Left"),
            "Position save must be gated by an actual moved drag, not by stale _moved.");

        Assert(pet.Contains("SnapToScreenEdges", StringComparison.Ordinal)
                && pet.Contains("contentBottomOffset", StringComparison.Ordinal)
                && pet.Contains("_cfg.HideMainBar", StringComparison.Ordinal)
                && pet.Contains("EdgeSnapEnabled", StringComparison.Ordinal)
                && pet.Contains("BodyVisibleBottomFraction", StringComparison.Ordinal)
                && pet.Contains("tray.snapEdges", StringComparison.Ordinal),
            "Edge snapping must respect the disable switch, use the visible alpha bottom when the main bar is hidden, and expose a tray toggle.");
        Console.WriteLine("PASS: bottom-bar clicks cannot inherit stale drag state; only real character drags snap/save/reflow.");
    }

    static void AssertSnap(Point delta, int expectedX, int expectedY, string description)
    {
        Assert(delta.X == expectedX && delta.Y == expectedY,
            $"Group snap {description} expected ({expectedX},{expectedY}) but got ({delta.X},{delta.Y}).");
    }

    static void CheckFullscreenGameMode()
    {
        Assert(FullscreenDetector.Covers(0, 0, 1920, 1080, 0, 0, 1920, 1080),
            "Exact monitor-sized window must be treated as fullscreen.");
        Assert(FullscreenDetector.Covers(-4, -4, 1924, 1084, 0, 0, 1920, 1080),
            "Borderless fullscreen overscan must be treated as fullscreen.");
        Assert(!FullscreenDetector.Covers(0, 0, 1920, 1032, 0, 0, 1920, 1080),
            "A maximized window above the taskbar must not be treated as fullscreen.");
        Assert(!FullscreenDetector.Covers(100, 100, 1820, 980, 0, 0, 1920, 1080),
            "A normal window must not be treated as fullscreen.");

        // 全屏进入延迟：0–30 秒钳制；未满延迟不算命中，满延迟或 0 秒立即命中，不在全屏（since=0）永远不命中。
        Assert(GameModeRules.NormalizeFullscreenDelay(-3) == 0 &&
               GameModeRules.NormalizeFullscreenDelay(5) == 5 &&
               GameModeRules.NormalizeFullscreenDelay(45) == 30 &&
               GameModeRules.FullscreenDelayMs(99) == 30_000L,
            "Fullscreen game-mode delay must be clamped to 0–30 seconds.");
        Assert(!GameModeRules.FullscreenDelaySatisfied(10_000, 14_999, 5) &&
               GameModeRules.FullscreenDelaySatisfied(10_000, 15_000, 5) &&
               GameModeRules.FullscreenDelaySatisfied(10_000, 10_000, 0) &&
               !GameModeRules.FullscreenDelaySatisfied(0, 10_000, 0),
            "Fullscreen must stay foreground for the full delay before game mode can start.");
        ConfigStore.Save(new Settings { GameModeFullscreenDelaySeconds = 45 });
        Assert(ConfigStore.Load().GameModeFullscreenDelaySeconds == 30,
            "Persisted fullscreen delay must be clamped on load.");

        string app = ReadRepoSource("src", "App.cs");
        string menu = ReadRepoSource("src", "Pet", "PetContextMenu.cs");
        string remote = ReadRepoSource("src", "Pet", "RemoteCatWindow.cs");
        Assert(app.Contains("IsForegroundFullscreen", StringComparison.Ordinal)
                && app.Contains("AutoGameModeOnFullscreen", StringComparison.Ordinal),
            "App must combine foreground fullscreen detection with the auto game-mode setting.");
        Assert(app.Contains("_gameModeFullscreenSinceMs", StringComparison.Ordinal) &&
               app.Contains("GameModeRules.FullscreenDelaySatisfied", StringComparison.Ordinal) &&
               app.Contains("Cfg.GameModeFullscreenDelaySeconds", StringComparison.Ordinal),
            "Auto game mode must wait for the configured fullscreen delay before entering.");
        Assert(!PetContextMenu.IsOpen,
            "No pet context menu should be registered as open during headless checks.");
        Assert(app.Contains("PetContextMenu.IsOpen", StringComparison.Ordinal) &&
               app.Contains("IsForegroundOwnProcess", StringComparison.Ordinal) &&
               app.Contains("Pet.IsGameModeProfileActive", StringComparison.Ordinal),
            "Auto game mode must not exit while its own context menu or panel temporarily owns the foreground.");
        Assert(menu.Contains("internal static bool IsOpen", StringComparison.Ordinal) &&
               menu.Contains("menu.Closed", StringComparison.Ordinal) &&
               menu.Contains("_isOpen = false", StringComparison.Ordinal),
            "PetContextMenu must expose a reliable open state cleared by the Closed/Disposed events.");
        Assert(remote.Contains("Action<double, bool> RemoteScaleRequested", StringComparison.Ordinal) &&
               remote.Contains("GameModeProfileAtOpen", StringComparison.Ordinal),
            "Remote size requests must carry the game-mode state captured when the menu opened.");
        string config = ReadRepoSource("src", "Core", "Config.cs");
        Assert(config.Contains("AutoGameModeOnFullscreen", StringComparison.Ordinal),
            "Settings must persist autoGameModeOnFullscreen.");
        string web = ReadRepoSource("wwwroot", "app.js");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string hotkeys = ReadRepoSource("src", "Core", "Hotkeys.cs");
        Assert(web.Contains("autoGameModeOnFullscreen", StringComparison.Ordinal),
            "Settings UI must expose autoGameModeOnFullscreen.");
        var defaults = new Settings();
        Assert(!defaults.GameModeCustomEnabled && defaults.GameModeOpacity == 1.0 &&
               defaults.GameModeClickThrough && defaults.GameModeScale == 1.0 &&
               !defaults.GameModeShowKeyboard && !defaults.GameModeHideBars &&
               defaults.GameModeKeyBubbles && defaults.GameModeAnimationFps == 60 &&
               defaults.GameModeFullscreenDelaySeconds == 5,
            "Game-mode profile must start disabled with safe default values.");
        foreach (string key in new[]
                 {
                     "gameModeCustomEnabled", "gameModeHideOtherPets", "gameModeOpacity",
                     "gameModeClickThrough", "gameModeScale", "gameModeShowKeyboard",
                     "gameModeHideBars", "gameModeKeyBubbles", "gameModeAnimationFps",
                     "gameModeFullscreenDelaySeconds",
                 })
        {
            Assert(panel.Contains($"case \"{key}\"", StringComparison.Ordinal) &&
                   panel.Contains($"{key} = _app.Cfg.", StringComparison.Ordinal),
                $"Panel must map game-mode setting {key} in boot and settings.set.");
        }
        Assert(hotkeys.Contains("\"游戏模式（鼠标穿透）\"", StringComparison.Ordinal) == false &&
               hotkeys.Contains("\"鼠标穿透\"", StringComparison.Ordinal),
            "Hotkey conflict labels must call F7 click-through, not game mode.");
        Assert(Regex.Matches(i18n, Regex.Escape("'settings.window.gameModeCustom.title'")).Count == 2,
            "Game-mode profile i18n title must exist in both English and Japanese dictionaries.");
        Assert(config.Contains("GameModeCustomEnabled", StringComparison.Ordinal) &&
               config.Contains("GameModeHideOtherPets", StringComparison.Ordinal) &&
               config.Contains("GameModeOpacity", StringComparison.Ordinal) &&
               config.Contains("GameModeClickThrough", StringComparison.Ordinal) &&
               config.Contains("GameModeScale", StringComparison.Ordinal) &&
               config.Contains("GameModeShowKeyboard", StringComparison.Ordinal) &&
               config.Contains("GameModeHideBars", StringComparison.Ordinal) &&
               config.Contains("GameModeKeyBubbles", StringComparison.Ordinal) &&
               config.Contains("GameModeAnimationFps", StringComparison.Ordinal) &&
               config.Contains("GameModeFullscreenDelaySeconds", StringComparison.Ordinal),
            "Settings must persist the full game-mode profile.");
        Assert(app.Contains("Pet.SetAutoGameMode(true)", StringComparison.Ordinal) &&
               app.Contains("Pet.SetAutoGameMode(false)", StringComparison.Ordinal) &&
               !app.Contains("Pet.SetClickThrough", StringComparison.Ordinal),
            "Fullscreen/process rules must enter and exit the game-mode profile instead of only toggling click-through.");
        Assert(pet.Contains("AutoGameModeSnapshot", StringComparison.Ordinal) &&
               pet.Contains("public void SetAutoGameMode(bool active)", StringComparison.Ordinal) &&
               pet.Contains("RestoreAutoGameModeConfig", StringComparison.Ordinal) &&
               pet.Contains("RestoreAutoGameModePositions", StringComparison.Ordinal) &&
               pet.Contains("ApplyAutoGameModeState", StringComparison.Ordinal) &&
               pet.Contains("CaptureAutoGameModeState", StringComparison.Ordinal) &&
               pet.Contains("PetLocation = petLocation", StringComparison.Ordinal) &&
               config.Contains("SaveOverride", StringComparison.Ordinal) &&
               pet.Contains("_autoGameModeClickThroughOwned", StringComparison.Ordinal) &&
               pet.Contains("OnManualClickThroughChanged", StringComparison.Ordinal),
            "PetWindow must snapshot/restore overrides, isolate temporary config writes, and respect manual click-through changes.");
        Assert(web.Contains("gameModeCustomEnabled", StringComparison.Ordinal) &&
               web.Contains("setGameModeOpacity", StringComparison.Ordinal) &&
               web.Contains("setGameModeScale", StringComparison.Ordinal) &&
               web.Contains("setGameModeFps", StringComparison.Ordinal) &&
               i18n.Contains("settings.window.gameModeCustom.title", StringComparison.Ordinal),
            "Settings UI must expose all game-mode profile controls.");
        Assert(web.Contains("setGameModeFullscreenDelay", StringComparison.Ordinal) &&
               web.Contains("min=\"0\" max=\"30\" step=\"1\" value=\"${gameModeDelaySec}\" id=\"setGameModeFullscreenDelay\"", StringComparison.Ordinal) &&
               Regex.Matches(i18n, Regex.Escape("'settings.window.gameModeCustom.delay.title'")).Count == 2 &&
               Regex.Matches(i18n, Regex.Escape("'settings.window.gameModeCustom.delay.value'")).Count == 2,
            "Fullscreen delay must be a 0–30 s slider with English and Japanese labels.");

        Console.WriteLine("PASS: fullscreen game mode detection, custom profile and UI wiring.");
    }

    static void CheckMirrorMode()
    {
        using var head = new Bitmap(10, 10);
        using (var g = Graphics.FromImage(head))
        {
            g.Clear(Color.Red);
            using var blue = new SolidBrush(Color.Blue);
            g.FillRectangle(blue, 5, 0, 5, 10);
        }
        var frames = new PetFrames { Head1 = head };
        var info = new PetComposer.Info { ShowBar = false };
        using var normal = PetComposer.Compose(frames, 1, 1, new Size(PetComposer.WindowW, PetComposer.WindowH), info);
        info.Mirror = true;
        using var mirrored = PetComposer.Compose(frames, 1, 1, new Size(PetComposer.WindowW, PetComposer.WindowH), info);
        Color normalLeft = normal.GetPixel(PetComposer.CatX + 50, PetComposer.CatY + 100);
        Color normalRight = normal.GetPixel(PetComposer.CatX + 150, PetComposer.CatY + 100);
        Color mirroredLeft = mirrored.GetPixel(PetComposer.CatX + 50, PetComposer.CatY + 100);
        Color mirroredRight = mirrored.GetPixel(PetComposer.CatX + 150, PetComposer.CatY + 100);
        Assert(normalLeft.R > normalRight.R && mirroredLeft.R < mirroredRight.R,
            "Mirror must flip the character layer horizontally.");

        string config = ReadRepoSource("src", "Core", "Config.cs");
        Assert(config.Contains("MainMirrored", StringComparison.Ordinal)
                && config.Contains("MemberMirrored", StringComparison.Ordinal),
            "Mirror state must be persisted per main pet and member id.");
        string composer = ReadRepoSource("src", "Pet", "PetComposer.cs");
        Assert(composer.Contains("public bool Mirror", StringComparison.Ordinal)
                && composer.Contains("ScaleTransform(-1, 1)", StringComparison.Ordinal),
            "PetComposer must support character-only horizontal mirroring.");
        string remote = ReadRepoSource("src", "Pet", "RemoteCatWindow.cs");
        Assert(remote.Contains("SetMirrored", StringComparison.Ordinal)
                && remote.Contains("_mirrored", StringComparison.Ordinal)
                && remote.Contains("MirrorRequested", StringComparison.Ordinal)
                && remote.Contains("镜像角色", StringComparison.Ordinal),
            "RemoteCatWindow must support independent mirroring and a right-click mirror item.");
        string petWindow = ReadRepoSource("src", "Pet", "PetWindow.cs");
        Assert(petWindow.Contains("镜像角色", StringComparison.Ordinal)
                && petWindow.Contains("_mirrorItem", StringComparison.Ordinal),
            "Main pet context menu must expose the mirror toggle.");
        string app = ReadRepoSource("src", "App.cs");
        Assert(app.Contains("mirrored = Cfg.MainMirrored", StringComparison.Ordinal)
                && app.Contains("IsMemberMirrored", StringComparison.Ordinal),
            "RoomState must expose main/member mirror state.");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        Assert(panel.Contains("room.mirror", StringComparison.Ordinal), "Panel must handle room.mirror.");
        string web = ReadRepoSource("wwwroot", "app.js");
        Assert(web.Contains("data-mirror", StringComparison.Ordinal)
                && web.Contains("room.mirror", StringComparison.Ordinal)
                && web.Contains("m-role m-role-name", StringComparison.Ordinal),
            "Room member actions must expose the mirror toggle and put role tags after the name.");
        string css = ReadRepoSource("wwwroot", "style.css");
        Assert(css.Contains(".member .m-role-name", StringComparison.Ordinal),
            "Role tags after the name need their own compact spacing rule.");

        Console.WriteLine("PASS: independent main/member mirror rendering, persistence and room UI.");
    }

    static void CheckPerfOptimizations()
    {
        string remote = ReadRepoSource("src", "Pet", "RemoteCatWindow.cs");
        Assert(remote.Contains("_baseFrames", StringComparison.Ordinal)
                && remote.Contains("bodyIndex", StringComparison.Ordinal),
            "Remote cats must cache base frames per body frame instead of rebuilding on every action.");
        string app = ReadRepoSource("src", "App.cs");
        Assert(app.Contains("_clickRefreshBusy", StringComparison.Ordinal)
                && app.Contains("_clickRefreshBackoff", StringComparison.Ordinal),
            "Click refresh must be single-flight with failure backoff.");
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        Assert(pet.Contains("_zOrderRestackTimer?.Enabled == true", StringComparison.Ordinal)
                && pet.Contains("ProcessNameCache", StringComparison.Ordinal),
            "Z-order watchdog must skip queued restacks and process names must be cached.");
        Console.WriteLine("PASS: remote body-frame cache, click refresh backoff and z-order watchdog guards.");
    }

    static void CheckKuroClientUserAgent()
    {
        string identity = ReadRepoSource("src", "Net", "KuroClientIdentity.cs");
        string api = ReadRepoSource("src", "Net", "ApiClient.cs");
        string sdk = ReadRepoSource("src", "Net", "KuroSdkClient.cs");
        string official = ReadRepoSource("src", "Core", "OfficialVersionChecker.cs");
        Assert(identity.Contains("Chrome/130.0.0.0", StringComparison.Ordinal)
                && identity.Contains("KuroClientIdentity", StringComparison.Ordinal),
            "Kuro-facing requests must share one official-client user agent.");
        Assert(api.Contains("KuroClientIdentity.UserAgent", StringComparison.Ordinal)
                && sdk.Contains("KuroClientIdentity.UserAgent", StringComparison.Ordinal)
                && official.Contains("KuroClientIdentity.UserAgent", StringComparison.Ordinal),
            "Game API, login SDK and official version checks must all use the shared UA.");
        Assert(!official.Contains("WuwatappoNative/", StringComparison.Ordinal),
            "Official version checks must not advertise the Native client UA.");
        Console.WriteLine("PASS: Kuro API/SDK/version checks share the official-client UA.");
    }

    static void CheckRemoteBlink()
    {
        // 节奏与主角共用同一组常量：5 秒眨眼、250ms 后睁开。
        Assert(BlinkTiming.IntervalMs == 5000 && BlinkTiming.ClosedMs == 250,
            "Main and remote blinking must share one 5s/250ms cadence.");
        var phases = Enumerable.Range(0, 40).Select(i => RemoteBlinkLogic.InitialPhaseMs(i)).ToArray();
        Assert(phases.All(p => p >= 0 && p < BlinkTiming.IntervalMs),
            "Every initial blink phase must fall inside one interval.");
        Assert(phases.Distinct().Count() == phases.Length,
            "Sequential scheduling seeds must produce unique phases so pets do not blink together.");
        Assert(phases.Max() - phases.Min() > 3500,
            "Blink phases must spread across the interval instead of clustering.");
        Assert(RemoteBlinkLogic.InitialPhaseMs(7) == RemoteBlinkLogic.InitialPhaseMs(7),
            "A window must keep a stable phase for the same seed.");
        Assert(RemoteBlinkLogic.InitialDelayMs(Array.Empty<long>(), 0) == RemoteBlinkLogic.InitialPhaseMs(0),
            "The first window must fall back to the spread phase.");
        Assert(RemoteBlinkLogic.InitialDelayMs(new long[] { 0, 100, 200 }, 0) == 2600,
            "A late window must be inserted into the largest phase gap (midpoint 2600).");
        Assert(RemoteBlinkLogic.InitialDelayMs(new long[] { 0, 2500 }, 0) is 1250 or 3750,
            "Tied phase gaps must still keep the new window away from existing ones.");
        Assert(RemoteBlinkLogic.InitialDelayMs(new long[] { -100, 100 }, 0) == 2500,
            "Negative/relative offsets must wrap and still pick the largest circular gap.");
        Assert(RemoteBlinkLogic.ArmDelay(1000, 1000) == RemoteBlinkLogic.MinWaitMs
                && RemoteBlinkLogic.ArmDelay(1100, 1000) == 100,
            "The shared clock must wake at the nearest due blink.");
        Assert(RemoteBlinkLogic.ArmDelay(1000 + 6000, 1000) == RemoteBlinkLogic.MaxIntervalMs,
            "The wait cap must cover the 5s interval plus jitter, otherwise every long cycle wakes twice.");
        var intervals = Enumerable.Range(0, 20).Select(i => RemoteBlinkLogic.NextIntervalMs(42, i)).ToArray();
        Assert(intervals.All(v => v >= BlinkTiming.IntervalMs - RemoteBlinkLogic.JitterMs
                && v <= BlinkTiming.IntervalMs + RemoteBlinkLogic.JitterMs),
            "Subsequent blink intervals must stay near the main pet's 5 seconds.");
        Assert(intervals.Distinct().Count() > 10,
            "Per-cycle jitter must break up long-term synchronization.");
        Assert(RemoteBlinkLogic.NextIntervalMs(42, 3) == RemoteBlinkLogic.NextIntervalMs(42, 3),
            "Jitter must stay deterministic for a given seed/cycle.");

        string blink = ReadRepoSource("src", "Pet", "RemoteBlink.cs");
        Assert(blink.Contains("System.Windows.Forms.Timer", StringComparison.Ordinal)
                && blink.Contains("Dictionary<RemoteCatWindow, State>", StringComparison.Ordinal)
                && blink.Contains("IntervalMs = 5000", StringComparison.Ordinal)
                && blink.Contains("ClosedMs = 250", StringComparison.Ordinal)
                && blink.Contains("MaxFailures", StringComparison.Ordinal),
            "Remote blinks must share one timer, keep the main cadence and contain per-window failures.");
        string remote = ReadRepoSource("src", "Pet", "RemoteCatWindow.cs");
        Assert(remote.Contains("int _headFrame = 1", StringComparison.Ordinal)
                && remote.Contains("SetBlinkHead", StringComparison.Ordinal)
                && remote.Contains("RemoteBlinkAnimator.Add(this)", StringComparison.Ordinal)
                && remote.Contains("RemoteBlinkAnimator.Remove(this)", StringComparison.Ordinal)
                && remote.Contains("protected override void OnVisibleChanged", StringComparison.Ordinal),
            "Remote windows must schedule blinks only while visible and reset the head on hide.");
        Assert(remote.Contains("internal bool CanBlink", StringComparison.Ordinal)
                && remote.Contains("ReferenceEquals(_frames.Head2, _frames.Head1)", StringComparison.Ordinal)
                && remote.Contains("_headNeedsRepaintOnShow", StringComparison.Ordinal),
            "Skins without a distinct closed-eye frame must skip blinking; F9 restore must not always repaint.");
        Assert(remote.Contains("Image head = _headFrame == 2", StringComparison.Ordinal)
                && !remote.Contains("if (_frames.Head1 != null) g.DrawImage(_frames.Head1", StringComparison.Ordinal),
            "Blink must draw the head outside the cached base frame so blinking does not rebuild it.");
        Assert(remote.Contains("Bitmap HeadLayer", StringComparison.Ordinal)
                && remote.Contains("_headLayerKey", StringComparison.Ordinal)
                && remote.Contains("DisposeHeadLayer", StringComparison.Ordinal),
            "The scaled/mirrored head must be cached as a layer instead of bicubic-scaled on every Compose.");
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        Assert(Regex.Matches(pet, Regex.Escape("cat.SetBlinkEnabled(_cfg.BlinkOtherPets)")).Count >= 3,
            "Settings application plus both window creation paths must pass the blink toggle.");
        Assert(pet.Contains("BlinkTiming.IntervalMs", StringComparison.Ordinal)
                && pet.Contains("BlinkTiming.ClosedMs", StringComparison.Ordinal),
            "Main pet must use the shared blink timing constants instead of duplicated literals.");
        string config = ReadRepoSource("src", "Core", "Config.cs");
        Assert(config.Contains("public bool BlinkOtherPets { get; set; } = true", StringComparison.Ordinal)
                && new Settings().BlinkOtherPets,
            "Blink must default on for remote members and companions.");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        Assert(panel.Contains("blinkOtherPets = _app.Cfg.BlinkOtherPets", StringComparison.Ordinal)
                && panel.Contains("case \"blinkOtherPets\"", StringComparison.Ordinal),
            "Boot payload and settings.set must expose the remote blink toggle.");
        string app = ReadRepoSource("wwwroot", "app.js");
        Assert(app.Contains("data-switch=\"blinkOtherPets\"", StringComparison.Ordinal)
                && app.Contains("settings.window.blinkOtherPets.title", StringComparison.Ordinal)
                && app.Contains("s.blinkOtherPets !== false", StringComparison.Ordinal),
            "Settings UI must render the blink switch with the default-on state.");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        Assert(Regex.Matches(i18n, Regex.Escape("'settings.window.blinkOtherPets.title'")).Count == 2
                && Regex.Matches(i18n, Regex.Escape("'settings.window.blinkOtherPets.sub'")).Count == 2,
            "English and Japanese dictionaries must cover the blink toggle.");

        string previousRoot = Paths.Root;
        string blinkTestRoot = Path.Combine(Path.GetTempPath(), "wuwa-blink-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(blinkTestRoot);
            Paths.Root = blinkTestRoot;
            ConfigStore.Save(new Settings { BlinkOtherPets = false });
            Assert(!ConfigStore.Load().BlinkOtherPets,
                "The blink toggle must survive a config round-trip.");
            File.WriteAllText(Paths.ConfigFile, "{\"ServerRegion\":\"cn\"}", Encoding.UTF8);
            Assert(ConfigStore.Load().BlinkOtherPets,
                "Legacy configs without the blink field must default to enabled.");
        }
        finally
        {
            Paths.Root = previousRoot;
            try { Directory.Delete(blinkTestRoot, true); } catch { }
        }
        Console.WriteLine("PASS: remote/companion blink phases, shared clock, cache-friendly head and settings wiring.");
    }

    static void CheckLeaderboard()
    {
        var cfg = new Settings
        {
            UserId = 900001,
            PlayerId = 456789012,
            Nickname = "测试玩家",
            ServerRegion = "cn",
        };
        Assert(new Settings().LeaderboardApiUrl == LeaderboardService.DefaultApiUrl,
            "Leaderboard must default to the self-hosted tappoHang service URL.");
        var identity = LeaderboardIdentity.From(cfg);
        Assert(identity.CanParticipate
                && identity.Key == "cn:900001:456789012"
                && identity.MaskedGameUid == "456****12",
            "Leaderboard identity must use the dual UID pair and mask the public game UID.");
        Assert(!LeaderboardIdentity.From(new Settings { UserId = 900001, PlayerId = 0 }).CanParticipate,
            "An account without a bound game character must not participate.");
        var scopedConsent = new Settings
        {
            LeaderboardConsent = "accepted:1",
            LeaderboardConsentScope = identity.Key,
        };
        Assert(LeaderboardPolicy.EffectiveConsent(scopedConsent, identity) == "accepted:1",
            "Consent must apply to its bound identity.");
        scopedConsent.LeaderboardConsentScope = "cn:1:2";
        Assert(LeaderboardPolicy.EffectiveConsent(scopedConsent, identity) == "",
            "Switching to another account on the same PC must require fresh consent.");
        var pausedScoped = new Settings { LeaderboardPaused = true, LeaderboardPausedScope = identity.Key };
        Assert(LeaderboardPolicy.EffectivePaused(pausedScoped, identity),
            "Pause must apply to its bound identity.");
        pausedScoped.LeaderboardPausedScope = "cn:1:2";
        Assert(!LeaderboardPolicy.EffectivePaused(pausedScoped, identity),
            "Switching accounts must not inherit another account's paused state.");
        Assert(LeaderboardPolicy.WeightOf("epic") == 30
                && LeaderboardPolicy.WeightOf("rare") == 10
                && LeaderboardPolicy.WeightOf("uncommon") == 3
                && LeaderboardPolicy.WeightOf("common") == 1,
            "Rarity weights must match the documented leaderboard rules.");
        Assert(LeaderboardPolicy.MaxLedgerEvents >= 5000
                && LeaderboardPolicy.SyncIntervalMs >= 30 * 60 * 1000L,
            "The ledger and sync interval must be sized for heavy chest users.");
        var seasonTime = new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.FromHours(8));
        Assert(LeaderboardPolicy.SeasonId(seasonTime) == "2026-11"
                && LeaderboardPolicy.PreviousSeasonId(seasonTime) == "2026-10",
            "The luck board must use a natural-month season.");
        var luck = LeaderboardPolicy.ComputeLuck(new[]
        {
            new AcquisitionEvent { Rarity = "epic" },
            new AcquisitionEvent { Rarity = "common" },
        });
        Assert(luck.Count == 2 && Math.Abs(luck.Sum - 31) < 0.001
                && Math.Abs(luck.Raw - 15.5) < 0.001
                && Math.Abs(luck.Smoothed - 91.0 / 22.0) < 0.001
                && luck.CommonCount == 1 && luck.UncommonCount == 0
                && luck.RareCount == 0 && luck.EpicCount == 1,
            "Luck must expose the weighted mean, smoothed value, and rarity counts.");
        Assert(Math.Abs(LeaderboardPolicy.ComputeLuckIndex(100, 123) - 46.89) < 0.05
                && Math.Abs(LeaderboardPolicy.ComputeLuckIndex(100, 132) - 82.26) < 0.05
                && Math.Abs(LeaderboardPolicy.ComputeLuckIndex(20, 30) - 90.51) < 0.05
                && LeaderboardPolicy.ComputeLuckIndex(20, 49) >= 99.9
                && LeaderboardPolicy.ComputeLuckIndex(0, 0) == 0,
            "Luck index must follow the documented probability z-score and 0-100 clamp.");
        Assert(Math.Abs(luck.Index - LeaderboardPolicy.ComputeLuckIndex(2, 31)) < 0.001,
            "ComputeLuck must expose the probability index alongside the legacy smoothed score.");
        Assert(LeaderboardPolicy.IsAccepted("accepted:1") && LeaderboardPolicy.IsDeclined("declined")
                && !LeaderboardPolicy.IsAccepted("") && !LeaderboardPolicy.IsDeclined(""),
            "Leaderboard consent must distinguish accepted/declined/undecided.");
        Assert(LeaderboardPolicy.NormalizeDisplayName(new string('A', 30)).Length == 24,
            "Leaderboard display names must be bounded.");

        string previousRoot = Paths.Root;
        string testRoot = Path.Combine(Path.GetTempPath(), "wuwa-leaderboard-" + Guid.NewGuid().ToString("N"));
        try
        {
            Paths.Root = testRoot;
            Directory.CreateDirectory(testRoot);
            var now = DateTimeOffset.Now;
            string currentSeason = LeaderboardPolicy.SeasonId(now);
            long nowMs = now.ToUnixTimeMilliseconds();
            AcquisitionLedgerStore.Record(identity, "chest_left", 1, "character_skin", "epic", 1000, nowMs);
            AcquisitionLedgerStore.Record(identity, "chest_right", 2, "accessory", "common", 1000, nowMs);
            AcquisitionLedgerStore.Record(identity, "chest_left", 3, "emote", "rare", 1000,
                now.AddMonths(-3).ToUnixTimeMilliseconds());
            var currentEvents = AcquisitionLedgerStore.Events(identity, currentSeason);
            Assert(currentEvents.Count == 2 && currentEvents.Any(x => x.Rarity == "epic"),
                "The monthly ledger must keep the current month and drop older seasons.");
            Assert(currentEvents.All(x => x.Id.StartsWith("nat_" + x.TsMs + "_")
                    && x.Id.Length == 4 + x.TsMs.ToString().Length + 1 + 8),
                "Ledger event ids must use nat_<tsMs>_<8hex> so server-side event sources are recognizable.");
            Assert(AcquisitionLedgerStore.Events(identity, "", nowMs - 1).Count == 2,
                "Server-provided season start must filter ledger events by timestamp, not local month.");
            AcquisitionLedgerStore.Clear(identity);
            Assert(AcquisitionLedgerStore.Events(identity, currentSeason).Count == 0,
                "Clearing the leaderboard must clear the acquisition ledger.");

            LeaderboardStore.SaveAccount(new LeaderboardAccountState
            {
                Key = identity.Key,
                Token = "test-token",
                LastSyncMs = 123,
                AcceptedDay = "2026-11-15",
                AcceptedCount = 2,
            });
            var account = LeaderboardStore.LoadAccount(identity.Key);
            Assert(account.Token == "test-token" && account.AcceptedCount == 2,
                "Leaderboard account state must round-trip.");
            LeaderboardStore.SaveBoard(new LeaderboardBoardCache
            {
                Key = "cn:luck:2026-11",
                Board = "luck",
                Region = "cn",
                Season = "2026-11",
                Etag = "W/\"1\"",
                Payload = "{\"entries\":[]}",
            });
            Assert(LeaderboardStore.LoadBoard("cn:luck:2026-11").Payload.Contains("entries"),
                "Leaderboard board cache must round-trip.");
            LeaderboardStore.ClearBoards("cn");
            Assert(LeaderboardStore.LoadBoard("cn:luck:2026-11").Payload.Length == 0,
                "Switching/clearing a region must clear board caches.");
        }
        finally
        {
            Paths.Root = previousRoot;
            try { Directory.Delete(testRoot, true); } catch { }
        }

        var catalog = new Catalog();
        catalog.ByType["character_skin"] = new Dictionary<long, AssetEntry>
        {
            [1] = new AssetEntry { Id = 1, Type = "character_skin", Rarity = "epic" },
            [2] = new AssetEntry { Id = 2, Type = "character_skin", Rarity = "rare" },
            [3] = new AssetEntry { Id = 3, Type = "character_skin", Rarity = "uncommon" },
            [4] = new AssetEntry { Id = 4, Type = "character_skin", Rarity = "common" },
        };
        foreach (var pair in catalog.ByType["character_skin"])
            catalog.Rarities[pair.Key] = pair.Value.Rarity;
        var bag = new JsonArray
        {
            new JsonObject { ["asset_id"] = 1, ["asset_type"] = "character_skin", ["rarity"] = "epic" },
            new JsonObject { ["asset_id"] = 4, ["asset_type"] = "character_skin", ["rarity"] = "common" },
        };
        var snapshot = CollectionSnapshotBuilder.Build(bag, catalog);
        Assert(snapshot.AssetIds.SequenceEqual(new long[] { 1, 4 })
                && snapshot.Stats.OwnedCount == 2
                && snapshot.Stats.TotalCount == 4
                && Math.Abs(snapshot.Stats.Percent - (2.0 / 4.0 * 100)) < 0.01
                && snapshot.Stats.Types["character_skin"].OwnedCount == 2,
            "Collection snapshot must compute unweighted count completion from the official bag shape.");

        using var service = new LeaderboardService(
            cfg, catalog, _ => Task.FromResult(bag), () => 1234);
        var payload = service.BuildSyncPayload(identity, "2026-11", snapshot, new[]
        {
            new AcquisitionEvent
            {
                Id = "event-1", TsMs = 1, Source = "chest_left", AssetId = 1,
                Type = "character_skin", Rarity = "epic", ClickConsume = 1000,
            },
        });
        string payloadJson = payload.ToJsonString();
        Assert(payloadJson.Contains("tappoUserId") && payloadJson.Contains("gameUid")
                && payloadJson.Contains("assetIds") && payloadJson.Contains("chestCount")
                && payload["clientSchema"]?.GetValue<int>() == 2
                && payload["rejoin"] == null
                && !payloadJson.Contains("Token") && !payloadJson.Contains("Cuid")
                && !payloadJson.Contains("SdkDeviceNum"),
            "Leaderboard auto-sync payload must contain the dual UID whitelist, clientSchema=2, omit rejoin, and never include official credentials.");
        var manualPayload = service.BuildSyncPayload(identity, "2026-11", snapshot, Array.Empty<AcquisitionEvent>(), rejoin: true);
        Assert(manualPayload["rejoin"] != null && manualPayload["rejoin"].GetValue<bool>(),
            "Manual sync payload must set rejoin=true.");
        var emptyPayload = service.BuildSyncPayload(identity, "2026-11", new LeaderboardCollectionSnapshot(), Array.Empty<AcquisitionEvent>());
        Assert(emptyPayload["collection"] == null,
            "Empty bag snapshot must omit collection instead of sending an empty assetIds array.");

        var declinedCfg = new Settings
        {
            UserId = 900001,
            PlayerId = 456789012,
            Nickname = "测试玩家",
            ServerRegion = "cn",
            LeaderboardConsent = "declined",
            LeaderboardConsentScope = identity.Key,
            LeaderboardApiUrl = "https://leaderboard.invalid",
        };
        var counting = new CountingHandler();
        using (var declinedService = new LeaderboardService(
            declinedCfg, catalog, _ => Task.FromResult(bag), () => 0, counting))
        {
            declinedService.SyncAsync(false).GetAwaiter().GetResult();
        }
        Assert(counting.Calls == 0,
            "Declining leaderboard consent must prevent every leaderboard network request.");

        string syncRoot = Path.Combine(Path.GetTempPath(), "wuwa-leaderboard-sync-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(syncRoot);
        string previousSyncRoot = Paths.Root;
        Paths.Root = syncRoot;
        try
        {
            var syncCfg = new Settings
            {
                UserId = 900001,
                PlayerId = 456789012,
                Nickname = "测试玩家",
                ServerRegion = "cn",
                LeaderboardConsent = LeaderboardPolicy.AcceptedConsent,
                LeaderboardConsentScope = identity.Key,
                LeaderboardApiUrl = "https://leaderboard.invalid",
            };
            LeaderboardStore.SaveAccount(new LeaderboardAccountState { Key = identity.Key, Rejoin = true });
            var syncHandler = new ScriptedHandler(request =>
            {
                string path = request.RequestUri?.AbsolutePath ?? "";
                if (path.EndsWith("/v1/config", StringComparison.Ordinal))
                    return JsonResponse("{\"schema\":2,\"enabled\":true,\"seasonId\":\"2026-11\",\"seasonResetAtMs\":0,\"luckPriorMean\":3.0}");
                if (path.EndsWith("/v1/sync", StringComparison.Ordinal))
                    return JsonResponse("{\"schema\":2,\"accepted\":true,\"token\":\"t\",\"seasonId\":\"2026-11\",\"self\":{\"rank\":7,\"luckScore\":66,\"chestCount\":21},\"boards\":{\"luck\":{\"etag\":\"e\",\"entries\":[]}}}");
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });
            using (var syncService = new LeaderboardService(
                syncCfg, catalog, _ => Task.FromResult(bag), () => 0, syncHandler))
            {
                syncService.SyncAsync(force: true, "luck", true).GetAwaiter().GetResult();
            }
            Assert(syncHandler.LastBody.Contains("\"rejoin\":true", StringComparison.Ordinal),
                "Sync must send rejoin for an identity withdrawn from the leaderboard.");
            var cachedBoard = LeaderboardStore.LoadBoard("cn:luck:2026-11");
            var cachedJson = JsonNode.Parse(cachedBoard.Payload) as JsonObject;
            Assert(cachedJson?["self"]?["rank"]?.ToJsonString() == "7"
                    && cachedJson?["self"]?["luckIndex"]?.ToJsonString() == "66",
                "Sync top-level self must be merged into the board cache so the rank is not unknown.");
            Assert(!LeaderboardStore.LoadAccount(identity.Key).Rejoin,
                "A successful sync must clear the rejoin marker.");

            var withdrawHandler = new ScriptedHandler(request =>
                (request.RequestUri?.AbsolutePath ?? "").EndsWith("/v1/withdraw", StringComparison.Ordinal)
                    ? JsonResponse("{\"schema\":1,\"ok\":true,\"hidden\":true}")
                    : new HttpResponseMessage(HttpStatusCode.NotFound));
            using (var withdrawService = new LeaderboardService(
                syncCfg, catalog, _ => Task.FromResult(bag), () => 0, withdrawHandler))
            {
                withdrawService.WithdrawAsync().GetAwaiter().GetResult();
            }
            var afterWithdraw = LeaderboardStore.LoadAccount(identity.Key);
            Assert(afterWithdraw.Token == "t" && afterWithdraw.Rejoin,
                "Withdraw must keep the valid leaderboard token for re-enable and prime rejoin.");

            LeaderboardStore.SaveAccount(new LeaderboardAccountState { Key = identity.Key });
            var recoveryLimitedHandler = new ScriptedHandler(request =>
            {
                string path = request.RequestUri?.AbsolutePath ?? "";
                if (path.EndsWith("/v1/config", StringComparison.Ordinal))
                    return JsonResponse("{\"schema\":2,\"enabled\":true,\"seasonId\":\"2026-11\",\"seasonResetAtMs\":0,\"luckPriorMean\":3.0}");
                if (path.EndsWith("/v1/sync", StringComparison.Ordinal))
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    {
                        Content = new StringContent(
                            "{\"schema\":1,\"accepted\":false,\"error\":\"token_required\",\"reason\":\"token_required\",\"message\":\"token recovery limited\",\"retryAfterMs\":3600000}",
                            Encoding.UTF8, "application/json"),
                    };
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });
            using (var recoveryService = new LeaderboardService(
                syncCfg, catalog, _ => Task.FromResult(bag), () => 0, recoveryLimitedHandler))
            {
                recoveryService.SyncAsync(force: true, "luck", true).GetAwaiter().GetResult();
            }
            Assert(LeaderboardStore.LoadAccount(identity.Key).Risk == "token_recovery_limited",
                "Device-change rate limiting must be surfaced as token_recovery_limited instead of generic sync_failed.");

            LeaderboardStore.SaveAccount(new LeaderboardAccountState { Key = identity.Key });
            var recoveryDisabledHandler = new ScriptedHandler(request =>
            {
                string path = request.RequestUri?.AbsolutePath ?? "";
                if (path.EndsWith("/v1/config", StringComparison.Ordinal))
                    return JsonResponse("{\"schema\":2,\"enabled\":true,\"seasonId\":\"2026-11\",\"seasonResetAtMs\":0,\"luckPriorMean\":3.0}");
                if (path.EndsWith("/v1/sync", StringComparison.Ordinal))
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    {
                        Content = new StringContent(
                            "{\"schema\":1,\"accepted\":false,\"error\":\"token_required\",\"reason\":\"token_required\",\"message\":\"token recovery disabled\"}",
                            Encoding.UTF8, "application/json"),
                    };
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });
            using (var recoveryService = new LeaderboardService(
                syncCfg, catalog, _ => Task.FromResult(bag), () => 0, recoveryDisabledHandler))
            {
                recoveryService.SyncAsync(force: true, "luck", true).GetAwaiter().GetResult();
            }
            Assert(LeaderboardStore.LoadAccount(identity.Key).Risk == "token_recovery_disabled",
                "Disabled device recovery must be surfaced as token_recovery_disabled.");

            // 上赛季结算：GET /v1/boards/last 带 token 才返回本人成绩；刷新窗口内走缓存；旧服务端 404 返回 ok=false 而不是抛错。
            LeaderboardStore.SaveAccount(new LeaderboardAccountState { Key = identity.Key, Token = "tok-last" });
            int lastCalls = 0;
            string lastAuth = "";
            string lastTarget = "";
            string lastSchema = "";
            var lastHandler = new ScriptedHandler(request =>
            {
                lastCalls++;
                lastAuth = request.Headers.Authorization?.Parameter ?? "";
                lastTarget = request.RequestUri?.PathAndQuery ?? "";
                lastSchema = request.Headers.TryGetValues("X-Wuwa-Schema", out var schemaValues)
                    ? string.Join(",", schemaValues) : "";
                return (request.RequestUri?.AbsolutePath ?? "").EndsWith("/v1/boards/last", StringComparison.Ordinal)
                    ? JsonResponse("{\"schema\":2,\"board\":\"luck\",\"region\":\"cn\",\"seasonId\":\"2026-10\",\"total\":2,\"cached\":true,\"snapshotAtMs\":1761955200000,"
                        + "\"entries\":[{\"rank\":1,\"nickname\":\"甲\",\"maskedUid\":\"1****01\",\"score\":90,\"luckIndex\":90,\"chestCount\":40},"
                        + "{\"rank\":2,\"nickname\":\"乙\",\"maskedUid\":\"1****02\",\"score\":10,\"luckIndex\":10,\"chestCount\":30}],"
                        + "\"self\":{\"rank\":2,\"rankable\":true,\"nickname\":\"测试玩家\",\"maskedUid\":\"456****12\",\"score\":10,\"luckIndex\":10,\"chestCount\":30},"
                        + "\"extremes\":{\"luckiest\":{\"rank\":1,\"nickname\":\"甲\"},\"unluckiest\":{\"rank\":2,\"nickname\":\"乙\"}}}")
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
            });
            using (var lastService = new LeaderboardService(syncCfg, catalog, _ => Task.FromResult(bag), () => 0, lastHandler))
            {
                var lastJson = lastService.LastSeasonBoardAsync(force: true).GetAwaiter().GetResult() as JsonObject;
                Assert(lastJson != null && lastJson["ok"]?.GetValue<bool>() == true
                        && lastJson["seasonId"]?.GetValue<string>() == "2026-10"
                        && lastJson["self"]?["rank"]?.GetValue<int>() == 2
                        && lastJson["extremes"]?["luckiest"]?["nickname"]?.GetValue<string>() == "甲"
                        && (lastJson["entries"] as JsonArray)?.Count == 2,
                    "Last season results must pass through season, entries, self and extremes from the server.");
                Assert(lastAuth == "tok-last" && lastSchema == "2"
                        && lastTarget.Contains("v1/boards/last?region=cn&limit=100", StringComparison.Ordinal),
                    "Last season results must request v1/boards/last with the leaderboard token and client schema.");
                lastService.LastSeasonBoardAsync(force: false).GetAwaiter().GetResult();
                Assert(lastCalls == 1, "Last season results must reuse the cached snapshot inside the refresh window.");
            }
            var lastMissingHandler = new ScriptedHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
            using (var lastMissingService = new LeaderboardService(syncCfg, catalog, _ => Task.FromResult(bag), () => 0, lastMissingHandler))
            {
                string missingJson = JsonSerializer.Serialize(lastMissingService.LastSeasonBoardAsync(force: true).GetAwaiter().GetResult());
                Assert(missingJson.Contains("\"ok\":false", StringComparison.Ordinal)
                        && missingJson.Contains("\"status\":404", StringComparison.Ordinal),
                    "A server without last season results must surface ok=false with the HTTP status instead of throwing.");
            }
            LeaderboardStore.SaveAccount(new LeaderboardAccountState { Key = identity.Key });

            var probeCfg = new Settings
            {
                UserId = 900001,
                PlayerId = 456789012,
                Nickname = "测试玩家",
                ServerRegion = "cn",
                LeaderboardApiUrl = "https://leaderboard.invalid",
            };
            var probeHandler = new ScriptedHandler(request =>
                (request.RequestUri?.AbsolutePath ?? "").EndsWith("/v1/me/status", StringComparison.Ordinal)
                    ? JsonResponse("{\"schema\":1,\"found\":true,\"state\":\"hidden\"}")
                    : new HttpResponseMessage(HttpStatusCode.NotFound));
            using (var probeService = new LeaderboardService(
                probeCfg, catalog, _ => Task.FromResult(bag), () => 0, probeHandler))
            {
                Assert(probeService.TryInferConsentAsync().GetAwaiter().GetResult(),
                    "A hidden server identity must be recognized during login consent recovery.");
            }
            Assert(probeCfg.LeaderboardConsent == LeaderboardPolicy.DeclinedConsent
                    && LeaderboardStore.LoadAccount(identity.Key).Rejoin,
                "A hidden identity must stay declined until the user re-enables, with rejoin primed.");
        }
        finally
        {
            Paths.Root = previousSyncRoot;
            try { Directory.Delete(syncRoot, true); } catch { }
        }

        string app = ReadRepoSource("wwwroot", "app.js");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string config = ReadRepoSource("src", "Core", "Config.cs");
        Assert(app.IndexOf("key: 'leaderboard'", StringComparison.Ordinal) > 0
                && app.IndexOf("key: 'leaderboard'", StringComparison.Ordinal)
                    < app.IndexOf("key: 'settings'", StringComparison.Ordinal)
                && app.Contains("renderLeaderboard", StringComparison.Ordinal)
                && app.Contains("maybeShowLeaderboardConsent", StringComparison.Ordinal)
                && app.Contains("leaderboard.consent", StringComparison.Ordinal)
                && app.Contains("data-lb-board", StringComparison.Ordinal),
            "Leaderboard must sit above settings and expose the page/consent bindings.");
        Assert(panel.Contains("leaderboard = _app.Leaderboard.BootPayload()", StringComparison.Ordinal)
                && panel.Contains("case \"leaderboard.status\"", StringComparison.Ordinal)
                && panel.Contains("case \"leaderboard.consent\"", StringComparison.Ordinal)
                && panel.Contains("case \"leaderboard.sync\"", StringComparison.Ordinal)
                && config.Contains("LeaderboardConsent", StringComparison.Ordinal)
                && config.Contains("LeaderboardApiUrl", StringComparison.Ordinal),
            "Panel boot/settings must expose leaderboard status, consent and sync commands.");
        Assert(i18n.Contains("'nav.leaderboard'", StringComparison.Ordinal)
                && i18n.Contains("'leaderboard.consent.title'", StringComparison.Ordinal)
                && i18n.Contains("'settings.leaderboard.title'", StringComparison.Ordinal)
                && app.Contains("luckIndex", StringComparison.Ordinal)
                && app.Contains("leaderboard.pointsShort", StringComparison.Ordinal)
                && app.Contains("leaderboard.luckHelp.probability", StringComparison.Ordinal)
                && i18n.Contains("'leaderboard.pointsShort'", StringComparison.Ordinal)
                && i18n.Contains("'leaderboard.luckHelp.probability'", StringComparison.Ordinal)
                && i18n.Contains("'leaderboard.luckScale'", StringComparison.Ordinal),
            "Dictionaries and leaderboard UI must expose the probability-based luck index and help.");

        string serviceSource = ReadRepoSource("src", "Core", "LeaderboardService.cs");
        string storeSource = ReadRepoSource("src", "Core", "LeaderboardStore.cs");
        Assert(serviceSource.Contains("v1/me/status", StringComparison.Ordinal)
                && serviceSource.Contains("ProbeEnrollmentAsync", StringComparison.Ordinal)
                && serviceSource.Contains("LeaderboardEnrollmentState.Hidden", StringComparison.Ordinal),
            "Leaderboard must probe server enrollment state after login and distinguish hidden identities.");
        Assert(serviceSource.Contains("rejoin: account.Rejoin", StringComparison.Ordinal)
                && serviceSource.Contains("account.Rejoin = false", StringComparison.Ordinal)
                && serviceSource.Contains("Rejoin = true", StringComparison.Ordinal),
            "Leaderboard sync must send rejoin only for withdrawn identities and clear the marker on success.");
        Assert(serviceSource.Contains("payload[\"self\"] = self", StringComparison.Ordinal)
                && storeSource.Contains("[\"rejoin\"]", StringComparison.Ordinal),
            "Sync self must be merged into the board cache and the rejoin marker persisted.");
        Assert(serviceSource.Contains("token_recovery_limited", StringComparison.Ordinal)
                && serviceSource.Contains("token_recovery_disabled", StringComparison.Ordinal)
                && app.Contains("leaderboardRiskText", StringComparison.Ordinal)
                && app.Contains("leaderboard.risk.tokenRecoveryLimited", StringComparison.Ordinal)
                && i18n.Contains("'leaderboard.risk.tokenRecoveryLimited'", StringComparison.Ordinal)
                && i18n.Contains("'leaderboard.risk.tokenRecoveryDisabled'", StringComparison.Ordinal),
            "Device-change rate limiting must show a dedicated prompt instead of generic sync failure.");
        string style = ReadRepoSource("wwwroot", "style.css");
        Assert(app.Contains("class=\"panel-box account-panel\"", StringComparison.Ordinal)
                && app.Contains("class=\"account-row server-region-row\"", StringComparison.Ordinal)
                && app.Contains("class=\"account-row auth-status-row\"", StringComparison.Ordinal)
                && app.Contains("class=\"account-identity\"", StringComparison.Ordinal)
                && app.Contains("const rowSelector = '.setting-item, .account-row';", StringComparison.Ordinal)
                && style.Contains(".account-row {", StringComparison.Ordinal)
                && style.Contains(".account-panel > .account-row:first-child { padding-top: 0; }", StringComparison.Ordinal)
                && style.Contains(".account-panel > .inherit-login", StringComparison.Ordinal)
                && !style.Contains(".settings-search-bar { position: sticky", StringComparison.Ordinal)
                && !style.Contains(".settings-search-bar { display: flex; align-items: center; gap: 10px; padding: 0 4px 10px; margin-bottom: 6px; background:", StringComparison.Ordinal),
            "The account card must use the rewritten flat account-row layout and the settings search bar must have no backdrop.");
        Assert(!app.Contains("filter(entry => !entry.isSelf)", StringComparison.Ordinal)
                && app.Contains("const self = entry.isSelf === true;", StringComparison.Ordinal)
                && app.Contains("${self ? ' self' : ''}", StringComparison.Ordinal)
                && app.Contains("class=\"leaderboard-self-tag\"", StringComparison.Ordinal)
                && app.Contains("board.self && !entries.some(entry => entry.isSelf === true)", StringComparison.Ordinal)
                && style.Contains(".leaderboard-row.self", StringComparison.Ordinal),
            "Leaderboard rows must include and highlight self instead of filtering self out.");
        Assert(panel.Contains("case \"leaderboard.lastSeason\"", StringComparison.Ordinal)
                && serviceSource.Contains("v1/boards/last", StringComparison.Ordinal)
                && app.Contains("id=\"lbLastSeason\"", StringComparison.Ordinal)
                && app.Contains("'leaderboard.last.button'", StringComparison.Ordinal)
                && app.Contains("leaderboard.last.selfUnranked", StringComparison.Ordinal)
                && i18n.Split("'leaderboard.last.button'").Length == 3
                && style.Contains(".leaderboard-last-modal", StringComparison.Ordinal)
                && style.Contains(".leaderboard-last-body {", StringComparison.Ordinal)
                && style.Contains("overscroll-behavior: contain", StringComparison.Ordinal),
            "Leaderboard must expose a last-season results dialog (self result, extremes, top 100) with English and Japanese strings.");
        Assert(panel.Contains("return await _app.Leaderboard.SyncAsync(", StringComparison.Ordinal),
            "Re-enabling leaderboard consent must trigger an immediate sync instead of only refreshing status.");

        Console.WriteLine("PASS: dual UID identity, monthly luck policy, ledger/cache/payload privacy and leaderboard wiring.");
    }

    static void CheckNewbieGuide()
    {
        var defaults = new Settings();
        Assert(!defaults.NewbieGuideShown,
            "A fresh install must start with the newbie guide unseen.");

        string config = ReadRepoSource("src", "Core", "Config.cs");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string app = ReadRepoSource("wwwroot", "app.js");
        string css = ReadRepoSource("wwwroot", "style.css");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        Assert(config.Contains("NewbieGuideShown", StringComparison.Ordinal)
                && panel.Contains("newbieGuideShown = _app.Cfg.NewbieGuideShown", StringComparison.Ordinal)
                && panel.Contains("case \"newbieGuideShown\"", StringComparison.Ordinal)
                && panel.Contains("case \"ui.newbieGuideShown\"", StringComparison.Ordinal),
            "Boot/settings.set must expose and persist the newbie-guide seen flag.");
        Assert(app.Contains("guideOpenBtn", StringComparison.Ordinal)
                && app.Contains("maybeShowNewbieGuide", StringComparison.Ordinal)
                && app.Contains("openNewbieGuide", StringComparison.Ordinal)
                && app.Contains("newbieGuideShown", StringComparison.Ordinal)
                && app.Contains("settings.guide.open", StringComparison.Ordinal),
            "Settings must expose the guide button and the first-run auto popup.");
        string[] anchors =
        {
            "guide-account", "guide-window", "guide-grid", "guide-main-grid",
            "guide-accessory", "guide-keyboard", "guide-hotkeys", "guide-room",
            "guide-notify", "guide-push", "guide-theme", "guide-obs",
            "guide-gamemode", "guide-update",
        };
        Assert(Array.TrueForAll(anchors, anchor =>
                app.Contains($"data-guide=\"{anchor}\"", StringComparison.Ordinal)),
            "Every guide deep link must have a stable data-guide anchor in the settings markup.");
        Assert(css.Contains(".newbie-guide", StringComparison.Ordinal)
                && css.Contains(".guide-target-flash", StringComparison.Ordinal)
                && i18n.Contains("'guide.page1.title'", StringComparison.Ordinal)
                && i18n.Contains("'guide.page6.title'", StringComparison.Ordinal)
                && i18n.Contains("'settings.guide.open'", StringComparison.Ordinal),
            "Guide modal styles and zh/en/ja strings must be present.");

        // Regression: scrollIntoView also scrolls html/body and drags the whole window chrome.
        Assert(!app.Contains("scrollIntoView(", StringComparison.Ordinal)
                && app.Contains("scrollSettingsElementIntoView", StringComparison.Ordinal)
                && app.Contains("document.addEventListener('scroll'", StringComparison.Ordinal),
            "Guide/settings deep links must scroll only .settings-scroll and keep document scroll pinned.");
        Assert(css.Contains("overflow: clip", StringComparison.Ordinal)
                && css.Contains(".guide-body { min-height: 0;", StringComparison.Ordinal)
                && css.Contains("overscroll-behavior: contain", StringComparison.Ordinal),
            "html/body must not scroll and inner scroll containers must contain overscroll.");
        Assert(ReadRepoSource("AGENTS.md").Contains("禁止使用 `scrollIntoView`", StringComparison.Ordinal),
            "Project rules must keep the no-scrollIntoView / no-document-scroll constraint.");

        Console.WriteLine("PASS: newbie guide button, first-run popup and settings deep links.");
    }

    static void CheckInstallerOptions()
    {
        string installer = ReadRepoSource("installer", "WuwatappoNative.iss");
        string paths = ReadRepoSource("src", "Core", "Paths.cs");
        string autoStart = ReadRepoSource("src", "Core", "AutoStart.cs");
        string app = ReadRepoSource("src", "App.cs");

        Assert(installer.Contains("AutoStartCheck.Caption := '开机自动启动'", StringComparison.Ordinal)
                && installer.Contains("DesktopIconCheck.Caption := '添加到桌面快捷方式'", StringComparison.Ordinal)
                && installer.Contains("AutoStartCheck.Checked := True", StringComparison.Ordinal)
                && installer.Contains("DesktopIconCheck.Checked := False", StringComparison.Ordinal),
            "The finished page must offer auto-start (default on) and a desktop shortcut (default off).");
        Assert(installer.Contains("LaunchAppCheck.Caption := '安装完成后启动", StringComparison.Ordinal)
                && installer.Contains("LaunchAppCheck.Left := AutoStartCheck.Left", StringComparison.Ordinal)
                && installer.Contains("LaunchAppCheck.Width := AutoStartCheck.Width", StringComparison.Ordinal)
                && installer.Contains("LaunchAppCheck.Top := OptionsTop + ScaleY(56)", StringComparison.Ordinal)
                && installer.Contains("DesktopIconCheck.Left := AutoStartCheck.Left", StringComparison.Ordinal)
                && installer.Contains("DesktopIconCheck.Top := OptionsTop + ScaleY(28)", StringComparison.Ordinal)
                && installer.Contains("LaunchAppCheck.Checked then", StringComparison.Ordinal)
                && !installer.Contains("[Run]", StringComparison.Ordinal),
            "All three finished-page options must share one checkbox control with the same left/width and even spacing.");
        Assert(installer.Contains("CreateShellLink(", StringComparison.Ordinal)
                && !installer.Contains(@"Name: ""{autodesktop}\{#MyAppName}""; Filename:", StringComparison.Ordinal)
                && installer.Contains("[UninstallDelete]", StringComparison.Ordinal)
                && installer.Contains("SetDesktopShortcut(DesktopIconCheck.Checked)", StringComparison.Ordinal),
            "The desktop shortcut must only be created when selected and must be removed on uninstall.");
        Assert(installer.Contains("installer-options.txt", StringComparison.Ordinal)
                && installer.Contains("SetAutoStart(True)", StringComparison.Ordinal)
                && paths.Contains("InstallerOptionsFile", StringComparison.Ordinal)
                && autoStart.Contains("ConsumeInstallerChoice", StringComparison.Ordinal)
                && app.Contains("AutoStart.ConsumeInstallerChoice", StringComparison.Ordinal),
            "The installer's auto-start choice must be persisted and consumed once by the app.");
        Assert(installer.Contains("function PrepareToInstall(var NeedsRestart: Boolean): String;", StringComparison.Ordinal)
                && installer.Contains("function NextButtonClick(CurPageID: Integer): Boolean;", StringComparison.Ordinal)
                && installer.Contains("IsUnsafeInstallDir", StringComparison.Ordinal)
                && installer.Contains("WizardDirValue", StringComparison.Ordinal)
                && installer.Contains("磁盘根目录", StringComparison.Ordinal)
                && !installer.Contains("Type: filesandordirs", StringComparison.Ordinal)
                && !installer.Contains(@"Name: ""{app}""", StringComparison.Ordinal),
            "The installer must reject drive/system roots and never recursively delete the install directory.");

        string previousRoot = Paths.Root;
        string root = Path.Combine(Path.GetTempPath(), "wuwa-installer-options-" + Guid.NewGuid().ToString("N"));
        try
        {
            Paths.Root = root;
            Directory.CreateDirectory(root);
            File.WriteAllText(Paths.InstallerOptionsFile, "1");
            Assert(AutoStart.ConsumeInstallerChoice(false),
                "Marker 1 must enable auto-start even when the saved config is false.");
            Assert(!File.Exists(Paths.InstallerOptionsFile),
                "The installer auto-start marker must be consumed only once.");
            File.WriteAllText(Paths.InstallerOptionsFile, "0");
            Assert(!AutoStart.ConsumeInstallerChoice(true),
                "Marker 0 must disable auto-start even when the saved config is true.");
            Assert(AutoStart.ConsumeInstallerChoice(true),
                "A missing marker must keep the saved auto-start choice.");
        }
        finally
        {
            Paths.Root = previousRoot;
            try { Directory.Delete(root, true); } catch { }
        }

        Console.WriteLine("PASS: installer finished-page auto-start and desktop shortcut options.");
    }

    static void CheckStarPrompt()
    {
        var defaults = new Settings();
        Assert(defaults.StarPromptUseDays == 0
                && !defaults.StarPromptDone
                && !defaults.StarPromptUpgradeChecked
                && defaults.StarPromptLastUseDate == "",
            "A fresh install must start with the Star prompt dormant.");

        var cfg = new Settings();
        var day1 = new DateTime(2026, 12, 14, 9, 0, 0);
        Assert(StarPromptPolicy.RecordUse(cfg, day1)
                && cfg.StarPromptUseDays == 1
                && !StarPromptPolicy.IsDue(cfg),
            "The first usage day must not show the Star prompt.");
        Assert(!StarPromptPolicy.RecordUse(cfg, day1.AddHours(8))
                && cfg.StarPromptUseDays == 1,
            "Multiple launches on the same day must count as one usage day.");
        Assert(StarPromptPolicy.RecordUse(cfg, day1.AddDays(1))
                && cfg.StarPromptUseDays == 2
                && StarPromptPolicy.IsDue(cfg),
            "Using the app on the second day must make the Star prompt due.");
        cfg.StarPromptDone = true;
        Assert(!StarPromptPolicy.IsDue(cfg),
            "A handled Star prompt must never show again.");

        var fresh = new Settings();
        StarPromptPolicy.Bootstrap(fresh, existingInstall: false, day1);
        Assert(fresh.StarPromptUpgradeChecked
                && fresh.StarPromptUseDays == 1
                && !StarPromptPolicy.IsDue(fresh),
            "A fresh install must still wait for the second usage day.");

        var upgraded = new Settings();
        StarPromptPolicy.Bootstrap(upgraded, existingInstall: true, day1);
        Assert(upgraded.StarPromptUpgradeChecked
                && upgraded.StarPromptUseDays >= StarPromptPolicy.RequiredUseDays
                && StarPromptPolicy.IsDue(upgraded),
            "An existing install must see the Star prompt on its first launch after upgrading.");
        // 关闭面板/重启但没有点击按钮：不能算已处理，必须继续出现。
        StarPromptPolicy.Bootstrap(upgraded, existingInstall: true, day1.AddHours(6));
        Assert(StarPromptPolicy.IsDue(upgraded),
            "Closing the panel without clicking must keep the upgrade prompt.");
        StarPromptPolicy.Bootstrap(upgraded, existingInstall: true, day1.AddDays(1));
        Assert(StarPromptPolicy.IsDue(upgraded),
            "Restarting without clicking must keep the Star prompt.");
        upgraded.StarPromptDone = true;
        Assert(!StarPromptPolicy.IsDue(upgraded),
            "Only a manual button click may suppress the Star prompt.");

        var future = new Settings { StarPromptUpgradeChecked = true };
        StarPromptPolicy.Bootstrap(future, existingInstall: true, day1);
        Assert(future.StarPromptUseDays == 1 && !StarPromptPolicy.IsDue(future),
            "Later upgrades must not force the Star prompt again.");

        string config = ReadRepoSource("src", "Core", "Config.cs");
        string app = ReadRepoSource("src", "App.cs");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string web = ReadRepoSource("wwwroot", "app.js");
        string css = ReadRepoSource("wwwroot", "style.css");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        Assert(config.Contains("StarPromptUseDays", StringComparison.Ordinal)
                && config.Contains("StarPromptLastUseDate", StringComparison.Ordinal)
                && config.Contains("StarPromptDone", StringComparison.Ordinal)
                && config.Contains("StarPromptUpgradeChecked", StringComparison.Ordinal)
                && app.Contains("StarPromptPolicy.Bootstrap", StringComparison.Ordinal)
                && app.Contains("System.IO.File.Exists(Paths.ConfigFile)", StringComparison.Ordinal)
                && app.Contains("existingInstall", StringComparison.Ordinal)
                && panel.Contains("starPromptDue = StarPromptPolicy.IsDue", StringComparison.Ordinal)
                && panel.Contains(@"case ""ui.starPromptDone""", StringComparison.Ordinal),
            "Boot/config must track usage days, upgrade state and expose the Star prompt once.");
        Assert(web.Contains("maybeShowStarPrompt", StringComparison.Ordinal)
                && web.Contains("如果这个项目可以帮到你，希望在Github上收到你的Star哦", StringComparison.Ordinal)
                && web.Contains("starPrompt.text", StringComparison.Ordinal)
                && web.Contains("ui.starPromptDone", StringComparison.Ordinal)
                && web.Contains("https://github.com/DanielToyama/WuwaTappoNative", StringComparison.Ordinal)
                && web.Contains("https://space.bilibili.com/1333478733/", StringComparison.Ordinal)
                && web.Contains("guide.page6.thanks", StringComparison.Ordinal)
                && web.Contains("newbieGuidePage", StringComparison.Ordinal)
                && web.Contains("start == null ? state.newbieGuidePage : start", StringComparison.Ordinal)
                && web.Contains("addEventListener('click', () => openNewbieGuide())", StringComparison.Ordinal),
            "Guide social links, session page memory and the Star banner must be wired.");
        Assert(css.Contains(".star-prompt", StringComparison.Ordinal)
                && css.Contains(".guide-social", StringComparison.Ordinal)
                && i18n.Contains("'starPrompt.text'", StringComparison.Ordinal)
                && i18n.Contains("'starPrompt.dismiss'", StringComparison.Ordinal)
                && i18n.Contains("'guide.page6.thanks'", StringComparison.Ordinal),
            "Star banner and guide social blocks must have styles and translations.");

        Console.WriteLine("PASS: star prompt timing, social links and guide session memory.");
    }

    static void CheckHiddenMemberVisibility()
    {
        string remote = ReadRepoSource("src", "Pet", "RemoteCatWindow.cs");
        Assert(remote.Contains("cp.Style = (cp.Style & ~0x10000000)", StringComparison.Ordinal),
            "Remote window creation must not force WS_VISIBLE; otherwise F9-hidden new members appear on handle creation.");
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        Assert(pet.Contains("if (!_hiddenByHotkey)", StringComparison.Ordinal)
                && pet.Contains("cat.Show();", StringComparison.Ordinal),
            "New remote members must only be shown when F9 hidden mode is off.");
        Console.WriteLine("PASS: F9-hidden mode blocks new and recreated remote windows from showing.");
    }

    static void CheckForeignSessionCallback()
    {
        const string state = "state-123";
        const string uri = "wuwa-buddy://auth/callback?state=state-123&access_token=token-abc&cuid=123456789&puid=987654321&userId=111111&userName=tester";
        Assert(ForeignSessionCallback.TryParse(uri, state, out var session, out string error),
            "Valid foreign login callback must parse: " + error);
        Assert(session.AccessToken == "token-abc" && session.Cuid == "123456789" &&
               session.Puid == "987654321" && session.UserId == "111111" && session.UserName == "tester",
            "Foreign login callback fields must map to ForeignSessionInfo.");
        Assert(!ForeignSessionCallback.TryParse(uri, "wrong-state", out _, out _),
            "Mismatched OAuth state must be rejected.");
        Assert(!ForeignSessionCallback.TryParse(
                "wuwa-buddy://auth/callback?state=state-123&state=state-123&access_token=token-abc&cuid=1", state, out _, out _),
            "Duplicate callback parameters must be rejected.");
        Assert(!ForeignSessionCallback.TryParse(
                "wuwa-buddy://auth/callback?state=state-123&access_token=token-abc&cuid=123456789&puid=1&userId=1&userName=t", "other", out _, out _),
            "Wrong state must not be accepted.");
        Assert(!ForeignSessionCallback.TryParse(
                "wuwa-buddy://evil/callback?state=state-123&access_token=token-abc&cuid=1", state, out _, out _),
            "Callback host/path must be strictly validated.");

        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        Assert(panel.Contains("login.foreign.start", StringComparison.Ordinal)
                && panel.Contains("LoginWithForeignSessionAsync", StringComparison.Ordinal),
            "Panel must expose the foreign web login command.");
        Assert(panel.Contains("await Task.Yield();", StringComparison.Ordinal),
            "Foreign login must yield out of the WebView2 message callback before ShowDialog.");
        string loginWindow = ReadRepoSource("src", "Ui", "ForeignLoginWindow.cs");
        Assert(loginWindow.Contains("CoreWebView2Environment.CreateAsync", StringComparison.Ordinal)
                && !loginWindow.Contains("CreationProperties", StringComparison.Ordinal),
            "Foreign login must use an explicit WebView2 environment; CreationProperties leaves the window blank.");
        Assert(loginWindow.Contains("PopupMessageBridge", StringComparison.Ordinal)
                && loginWindow.Contains("WindowCloseRequested", StringComparison.Ordinal)
                && loginWindow.Contains("webview-login-", StringComparison.Ordinal),
            "Foreign login must bridge popup OAuth messages, close popup windows and isolate each attempt profile.");
        Assert(loginWindow.Contains("_warmPopupReady", StringComparison.Ordinal)
                && loginWindow.Contains("e.NewWindow = _warmPopupWeb.CoreWebView2", StringComparison.Ordinal),
            "Foreign login must hand popups to a prewarmed WebView synchronously so one-time OAuth tokens are not consumed twice.");
        Assert(loginWindow.Contains("XRedirectHintScript", StringComparison.Ordinal)
                && loginWindow.Contains("webLogin.xRedirectHint", StringComparison.Ordinal),
            "Foreign login must show a retry hint on the X redirect page.");
        string web = ReadRepoSource("wwwroot", "app.js");
        Assert(web.Contains("loginWeb", StringComparison.Ordinal)
                && web.Contains("login.foreign.start", StringComparison.Ordinal),
            "Global login UI must expose the official web login button.");
        Console.WriteLine("PASS: foreign login callback parsing, state checks and panel wiring.");
    }

    static void CheckI18n()
    {
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        Assert(i18n.Contains("'nav.bag'", StringComparison.Ordinal)
                && i18n.Contains("'login.title'", StringComparison.Ordinal)
                && i18n.Contains("'settings.section.language'", StringComparison.Ordinal)
                && i18n.Contains("fallback", StringComparison.Ordinal),
            "i18n dictionary must cover navigation, login and the language setting with a Chinese fallback.");
        string app = ReadRepoSource("wwwroot", "app.js");
        Assert(app.Contains("applyLocale(", StringComparison.Ordinal)
                && app.Contains("pageTitleOf(", StringComparison.Ordinal)
                && app.Contains("id=\"setLocale\"", StringComparison.Ordinal)
                && app.Contains("data-section-id", StringComparison.Ordinal),
            "Panel must apply locale, localize page titles, expose the locale selector and use stable settings section ids.");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        Assert(panel.Contains("locale = _app.Cfg.Locale", StringComparison.Ordinal)
                && panel.Contains("case \"locale\":", StringComparison.Ordinal),
            "Boot payload and settings.set must pass the locale through.");
        string config = ReadRepoSource("src", "Core", "Config.cs");
        string localization = ReadRepoSource("src", "Core", "Localization.cs");
        Assert(config.Contains("public string Locale", StringComparison.Ordinal)
                && config.Contains("Locale { get; set; } = \"\"", StringComparison.Ordinal)
                && config.Contains("Localization.SystemDefault()", StringComparison.Ordinal),
            "Config must persist an explicit locale and use the system UI language when it is unset.");
        Assert(localization.Contains("SystemDefault", StringComparison.Ordinal)
                && localization.Contains("CurrentUICulture", StringComparison.Ordinal),
            "Localization must derive the default from the system UI language.");

        string previousRoot = Paths.Root;
        string localeTestRoot = Path.Combine(Path.GetTempPath(), "wuwa-locale-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(localeTestRoot);
            Paths.Root = localeTestRoot;
            File.WriteAllText(Paths.ConfigFile, "{\"ServerRegion\":\"cn\"}", Encoding.UTF8);
            var legacyLocale = ConfigStore.Load();
            Assert(legacyLocale.Locale is "zh" or "en" or "ja",
                "A legacy config without Locale must detect a supported system language instead of defaulting to Chinese.");
        }
        finally
        {
            Paths.Root = previousRoot;
            try { Directory.Delete(localeTestRoot, true); } catch { }
        }
        string catalog = ReadRepoSource("src", "Assets", "Catalog.cs");
        Assert(catalog.Contains("GlobalAssetsHost", StringComparison.Ordinal)
                && catalog.Contains("AcceptLanguageFor", StringComparison.Ordinal)
                && catalog.Contains("appearance_asset_", StringComparison.Ordinal)
                && catalog.Contains("DictionaryKey", StringComparison.Ordinal),
            "Non-Chinese catalog loading must use the global host, localized dictionaries and isolated caches.");
        string apiClient = ReadRepoSource("src", "Net", "ApiClient.cs");
        Assert(apiClient.Contains("acceptLanguage", StringComparison.Ordinal),
            "ApiClient must allow a locale-specific Accept-Language for global catalog/atlas requests.");
        string appCs = ReadRepoSource("src", "App.cs");
        Assert(appCs.Contains("ReloadCatalogAsync", StringComparison.Ordinal)
                && appCs.Contains("Catalog.LoadAsync(Auth.Api, msg => Log.Write(\"目录：\" + msg), Cfg.Locale)", StringComparison.Ordinal),
            "App must reload the catalog with the current locale.");
        Assert(panel.Contains("localeChanged", StringComparison.Ordinal)
                && panel.Contains("_app.ReloadCatalogAsync()", StringComparison.Ordinal)
                && panel.Contains("RefreshAnnouncementsAsync(force: true)", StringComparison.Ordinal),
            "Changing locale in settings must trigger catalog and announcement reloads.");
        string announcementService = ReadRepoSource("src", "Core", "AnnouncementService.cs");
        Assert(announcementService.Contains("WithLanguage", StringComparison.Ordinal)
                && announcementService.Contains("lang=", StringComparison.Ordinal)
                && announcementService.Contains("_lastLocale", StringComparison.Ordinal),
            "Announcement requests must carry the configured language and invalidate ETag on locale change.");
        Assert(panel.Contains("new LoadingOverlay", StringComparison.Ordinal)
                && panel.Contains("region.switching", StringComparison.Ordinal),
            "Switching server region must show a native loading overlay while the WebView2 reloads.");
        string index = ReadRepoSource("wwwroot", "index.html");
        Assert(index.Contains("i18n.js", StringComparison.Ordinal)
                && index.Contains("data-i18n=\"common.notLoggedIn\"", StringComparison.Ordinal),
            "index.html must load i18n.js and mark static shell text.");
        Console.WriteLine("PASS: i18n locale plumbing, dictionary coverage and stable settings section ids.");
    }

    static void CheckRoomProtocol105()
    {
        string room = ReadRepoSource("src", "Net", "RoomManager.cs");
        Assert(room.Contains("RandomJoinAsync", StringComparison.Ordinal)
                && room.Contains("api/frontend/rooms/random-join", StringComparison.Ordinal),
            "1.0.5 random-join must be implemented.");
        Assert(room.Contains("SetRoomPublicAsync", StringComparison.Ordinal)
                && room.Contains("api/frontend/rooms/public", StringComparison.Ordinal),
            "1.0.5 rooms/public must be implemented.");
        Assert(room.Contains("case \"rk\"", StringComparison.Ordinal)
                && room.Contains("case \"rt\"", StringComparison.Ordinal),
            "1.0.5 rk/rt socket events must be handled.");
        Assert(room.Contains("RoomIsPublic", StringComparison.Ordinal)
                && room.Contains("data[\"p\"] is JsonValue", StringComparison.Ordinal),
            "1.0.5 rm.d.p must populate nullable RoomIsPublic.");
        Assert(room.Contains("EmitAsync(\"rk\", new JsonObject { [\"u\"] = memberId }", StringComparison.Ordinal)
                && room.Contains("EmitAsync(\"rt\", new JsonObject { [\"u\"] = memberId }", StringComparison.Ordinal),
            "Outbound rk/rt must send a single u id, not an array.");
        Assert(room.Contains("HandleSelfKickedAsync", StringComparison.Ordinal)
                && room.Contains("你已被移出房间", StringComparison.Ordinal),
            "Self-kick must clear room state and notice the user.");

        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        foreach (string command in new[] { "room.randomJoin", "room.setPublic", "room.kick", "room.transferOwner" })
            Assert(panel.Contains(command, StringComparison.Ordinal), $"Panel command {command} is missing.");

        string app = ReadRepoSource("src", "App.cs");
        Assert(app.Contains("roomIsPublic = Room.RoomIsPublic", StringComparison.Ordinal)
                && app.Contains("canSetRoomPublic", StringComparison.Ordinal),
            "RoomState must expose roomIsPublic/canSetRoomPublic.");

        string web = ReadRepoSource("wwwroot", "app.js");
        foreach (string token in new[] { "room.randomJoin", "room.setPublic", "room.kick", "room.transferOwner", "roomIsPublic" })
            Assert(web.Contains(token, StringComparison.Ordinal), $"Web room UI token {token} is missing.");

        Console.WriteLine("PASS: 1.0.5 random-join/rooms-public/rk/rt/rm.p protocol and UI wiring.");
    }

    static void CheckCompanionPets()
    {
        Assert(CompanionPets.DisplayName("菲比·Miratsu") == "菲比",
            "Companion display name must keep only the part before the middle dot.");
        Assert(CompanionPets.DisplayName("菲比・Miratsu") == "菲比",
            "Companion display name must also handle the Japanese middle dot.");
        Assert(CompanionPets.DisplayName("菲比") == "菲比" && CompanionPets.DisplayName("  ") == "",
            "Names without a middle dot must stay unchanged and empty input must stay empty.");

        var cfg = new Settings();
        cfg.Companions.Add(new CompanionPet { Id = "a", Name = "菲比·Miratsu", CharacterAssetId = 3060, AccessoryAssetId = 1604, ClickIntervalSeconds = 12, RandomClick = true, ShowBar = true });
        cfg.Companions.Add(new CompanionPet { Id = "b", Name = "第二伙伴", CharacterAssetId = 3061, AccessoryAssetId = 0, ClickIntervalSeconds = 0, ShowBar = false, Hidden = true });
        CompanionPets.Normalize(cfg);
        Assert(cfg.Companions.Count == 2, "Companion config normalization must keep valid entries.");
        Assert(cfg.Companions.All(c => c.SyntheticId < 0), "Companion synthetic ids must stay outside the positive room-member id space.");
        Assert(cfg.Companions.Select(c => c.SyntheticId).Distinct().Count() == 2,
            "Companion synthetic ids must be unique.");
        Assert(CompanionPets.NextSyntheticId(cfg) < cfg.Companions.Min(c => c.SyntheticId),
            "Next synthetic id must not collide with existing companions.");
        Assert(Math.Abs(cfg.Companions[0].ClickRatePerSecond - 1.0 / 12) < 0.0001,
            "Legacy seconds-per-click must migrate to a per-second click rate.");
        var rateCfg = new Settings();
        rateCfg.Companions.Add(new CompanionPet { Id = "rate", Name = "rate", ClickRatePerSecond = 5 });
        CompanionPets.Normalize(rateCfg);
        Assert(Math.Abs(rateCfg.Companions[0].ClickRatePerSecond - 5) < 0.0001 &&
               rateCfg.Companions[0].ClickIntervalSeconds == 1,
            "New per-second click rates must be preserved and mirrored to the legacy interval field.");

        // -1 是主角多选哨兵；损坏配置里的 -1/-999 也必须被重新分配到 -1000 以下。
        var sentinelCfg = new Settings();
        sentinelCfg.Companions.Add(new CompanionPet { Id = "self", Name = "self", SyntheticId = CompanionPets.ReservedSelfId });
        sentinelCfg.Companions.Add(new CompanionPet { Id = "near", Name = "near", SyntheticId = -999 });
        sentinelCfg.Companions.Add(new CompanionPet { Id = "valid", Name = "valid", SyntheticId = CompanionPets.FirstSyntheticId });
        CompanionPets.Normalize(sentinelCfg);
        Assert(sentinelCfg.Companions.All(c => c.SyntheticId <= CompanionPets.FirstSyntheticId),
            "Companion synthetic ids must never collide with the self-selection sentinel or positive member ids.");
        Assert(sentinelCfg.Companions.Select(c => c.SyntheticId).Distinct().Count() == 3,
            "Sentinel/near-miss companion ids must be reassigned uniquely.");

        string json = JsonSerializer.Serialize(cfg);
        var roundTrip = JsonSerializer.Deserialize<Settings>(json);
        Assert(roundTrip?.Companions.Count == 2
                && roundTrip.Companions[0].Name == "菲比·Miratsu"
                && roundTrip.Companions[0].ClickIntervalSeconds == 12
                && Math.Abs(roundTrip.Companions[0].ClickRatePerSecond - 1.0 / 12) < 0.0001
                && roundTrip.Companions[0].RandomClick
                && roundTrip.Companions[0].ShowBar
                && roundTrip.Companions[1].Hidden,
            "Companion fields, including temporary visibility, must survive Settings JSON persistence.");

        string config = ReadRepoSource("src", "Core", "Config.cs");
        string state = ReadRepoSource("src", "Core", "StateStore.cs");
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        string remote = ReadRepoSource("src", "Pet", "RemoteCatWindow.cs");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string web = ReadRepoSource("wwwroot", "app.js");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        Assert(config.Contains("Companions", StringComparison.Ordinal)
                && config.Contains("CompanionPositions", StringComparison.Ordinal)
                && config.Contains("CompanionCustomPositions", StringComparison.Ordinal)
                && state.Contains("companionPositions", StringComparison.Ordinal)
                && state.Contains("companionCustomPositions", StringComparison.Ordinal),
            "Companion settings, independent positions and custom-position flags must be persisted.");
        Assert(pet.Contains("_companionCats", StringComparison.Ordinal)
                && pet.Contains("RefreshCompanions", StringComparison.Ordinal)
                && pet.Contains("TickCompanionClicks", StringComparison.Ordinal)
                && pet.Contains("localCompanion: true", StringComparison.Ordinal)
                && pet.Contains("CompanionBarVisible", StringComparison.Ordinal)
                && pet.Contains("CompanionKey", StringComparison.Ordinal),
            "PetWindow must render custom companions with independent timers, bars and positions.");
        Assert(pet.Contains("CompanionPets.DisplayName", StringComparison.Ordinal) || remote.Contains("CompanionPets.DisplayName", StringComparison.Ordinal),
            "Desktop pet bottom bars must use the shared middle-dot display-name rule.");
        Assert(pet.Contains("companion.ShowBar && !_cfg.HideRemoteBars", StringComparison.Ordinal),
            "Per-companion bar visibility must respect the global hide-remote-bars setting.");
        Assert(panel.Contains("companions.list", StringComparison.Ordinal)
                && panel.Contains("companions.save", StringComparison.Ordinal)
                && panel.Contains("companions.delete", StringComparison.Ordinal)
                && panel.Contains("companions.visibility", StringComparison.Ordinal),
            "Panel bridge must expose companion list/save/delete/visibility commands.");
        Assert(pet.Contains("!companion.Hidden", StringComparison.Ordinal)
                && pet.Contains("LocalHideRequested", StringComparison.Ordinal)
                && remote.Contains("LocalHideRequested", StringComparison.Ordinal),
            "Custom companions must support temporary per-companion hiding.");
        Assert(web.Contains("data-companion-visibility", StringComparison.Ordinal)
                && web.Contains("companions.visibility", StringComparison.Ordinal),
            "Companion management UI must expose the temporary visibility toggle.");
        Assert(web.Contains("nav.companion", StringComparison.Ordinal)
                && web.Contains("companionDisplayName", StringComparison.Ordinal)
                && web.Contains("companions.save", StringComparison.Ordinal)
                && web.Contains("自定义伙伴", StringComparison.Ordinal)
                && web.Contains("openCompanionEditor", StringComparison.Ordinal),
            "Web UI must contain the custom companion page, editor and client-side name rule.");
        Assert(i18n.Contains("'nav.companion'", StringComparison.Ordinal)
                && i18n.Contains("'companion.intro'", StringComparison.Ordinal),
            "English/Japanese dictionaries must translate the custom companion page.");

        int refreshStart = pet.IndexOf("public void RefreshCompanions()", StringComparison.Ordinal);
        int refreshEnd = pet.IndexOf("void UpdateCompanionCat", refreshStart, StringComparison.Ordinal);
        Assert(refreshStart >= 0 && refreshEnd > refreshStart, "RefreshCompanions body must be locatable.");
        string refreshBody = pet.Substring(refreshStart, refreshEnd - refreshStart);
        Assert(!refreshBody.Contains("Members", StringComparison.Ordinal)
                && !refreshBody.Contains("AddClicks", StringComparison.Ordinal)
                && !refreshBody.Contains("EmitAsync", StringComparison.Ordinal),
            "Custom companions must never mutate RoomManager members or upload clicks.");
        int clickStart = pet.IndexOf("void TickCompanionClicks()", StringComparison.Ordinal);
        int clickEnd = pet.IndexOf("void OnCompanionHideRequested", clickStart, StringComparison.Ordinal);
        Assert(clickStart >= 0 && clickEnd > clickStart, "TickCompanionClicks body must be locatable.");
        string clickBody = pet.Substring(clickStart, clickEnd - clickStart);
        Assert(!clickBody.Contains("AddClicks", StringComparison.Ordinal)
                && !clickBody.Contains("NotifyLocalAction", StringComparison.Ordinal)
                && !clickBody.Contains("EmitAsync", StringComparison.Ordinal),
            "Companion auto-click animation must stay local and never touch the click ledger/server.");
        Assert(clickBody.Contains("ClickRatePerSecond", StringComparison.Ordinal) &&
               clickBody.Contains("CompanionClickBaseMs", StringComparison.Ordinal) &&
               !clickBody.Contains("ClickIntervalSeconds", StringComparison.Ordinal),
            "Companion auto-click scheduling must use the per-second rate, not the legacy interval field.");

        int companionStart = pet.IndexOf("void UpdateCompanionCat", StringComparison.Ordinal);
        int companionEnd = pet.IndexOf("void RemoveCompanionCat", companionStart, StringComparison.Ordinal);
        Assert(companionStart >= 0 && companionEnd > companionStart, "UpdateCompanionCat body must be locatable.");
        string companionBody = pet.Substring(companionStart, companionEnd - companionStart);
        Assert(companionBody.Contains("DragStarted += OnCatDragStarted", StringComparison.Ordinal) &&
               companionBody.Contains("DragMoved += OnCatDragMoved", StringComparison.Ordinal) &&
               companionBody.Contains("DragEnded += OnCatDragEnded", StringComparison.Ordinal) &&
               companionBody.Contains("Moved += p => OnPetMoved(id, p)", StringComparison.Ordinal),
            "Companion windows must use the shared selection/group-drag handlers and overlap-aware move handler.");

        int removeCompanionStart = pet.IndexOf("void RemoveCompanionCat", StringComparison.Ordinal);
        int removeCompanionEnd = pet.IndexOf("Point PlaceNewCompanion", removeCompanionStart, StringComparison.Ordinal);
        Assert(removeCompanionStart >= 0 && removeCompanionEnd > removeCompanionStart,
            "RemoveCompanionCat body must be locatable.");
        int clearDragStart = pet.IndexOf("void ClearPetDragState", StringComparison.Ordinal);
        int clearDragEnd = pet.IndexOf("void RemoveCompanionCat", clearDragStart, StringComparison.Ordinal);
        Assert(clearDragStart >= 0 && clearDragEnd > clearDragStart,
            "ClearPetDragState body must be locatable.");
        string clearDragBody = pet.Substring(clearDragStart, clearDragEnd - clearDragStart);
        string removeCompanionBody = pet.Substring(removeCompanionStart, removeCompanionEnd - removeCompanionStart);
        Assert(removeCompanionBody.Contains("ClearPetDragState(syntheticId, cat)", StringComparison.Ordinal) &&
               clearDragBody.Contains("_selectedCatIds.Remove(id)", StringComparison.Ordinal) &&
               clearDragBody.Contains("_groupDragOrigins.Remove(id)", StringComparison.Ordinal) &&
               clearDragBody.Contains("CancelPendingGroupDrag", StringComparison.Ordinal),
            "Removing/hiding any pet must clear its selection and pending group-drag state.");

        int overlapStart = pet.IndexOf("public void ResolveOverlaps", StringComparison.Ordinal);
        int overlapEnd = pet.IndexOf("Rectangle CatVisibleRect", overlapStart, StringComparison.Ordinal);
        Assert(overlapStart >= 0 && overlapEnd > overlapStart, "ResolveOverlaps body must be locatable.");
        string overlapBody = pet.Substring(overlapStart, overlapEnd - overlapStart);
        Assert(overlapBody.Contains("AllPetWindows()", StringComparison.Ordinal) &&
               overlapBody.Contains("SavePetPosition(pet.Id, pet.Cat, custom: false)", StringComparison.Ordinal) &&
               !overlapBody.Contains("companionRects", StringComparison.Ordinal),
            "Overlap resolution must move both real members and companions, not treat companions as fixed obstacles.");

        int screenDefaultStart = pet.IndexOf("void MoveDefaultCatsToScreen", StringComparison.Ordinal);
        int screenDefaultEnd = pet.IndexOf("void MoveAllCatsBetweenScreens", screenDefaultStart, StringComparison.Ordinal);
        int screenAllEnd = pet.IndexOf("void MoveCatToScreen", screenDefaultEnd, StringComparison.Ordinal);
        Assert(screenDefaultStart >= 0 && screenDefaultEnd > screenDefaultStart && screenAllEnd > screenDefaultEnd,
            "F8 screen-move methods must be locatable.");
        string screenDefaultBody = pet.Substring(screenDefaultStart, screenDefaultEnd - screenDefaultStart);
        string screenAllBody = pet.Substring(screenDefaultEnd, screenAllEnd - screenDefaultEnd);
        Assert(screenDefaultBody.Contains("AllPetWindows()", StringComparison.Ordinal) &&
               screenDefaultBody.Contains("IsCustomPetPosition", StringComparison.Ordinal) &&
               screenAllBody.Contains("AllPetWindows()", StringComparison.Ordinal),
            "F8 default/all screen moves must include custom companions and respect their manual positions.");

        Assert(web.Contains("peClickRate", StringComparison.Ordinal) &&
               web.Contains("clickRatePerSecond", StringComparison.Ordinal) &&
               !web.Contains("peClickSeconds", StringComparison.Ordinal) &&
               i18n.Contains("companion.timesPerSecond", StringComparison.Ordinal),
            "Companion editor and cards must use a per-second click rate.");
        Assert(web.Contains("querySelectorAll('[data-companion-index]')", StringComparison.Ordinal) &&
               web.Contains("card.onclick", StringComparison.Ordinal) &&
               web.Contains("closest('button, input, label, a, select')", StringComparison.Ordinal),
            "Multi-select mode must let the card body toggle the companion checkbox.");
        Assert(config.Contains("GridAlignRight", StringComparison.Ordinal) &&
               panel.Contains("gridAlignRight", StringComparison.Ordinal) &&
               web.Contains("setGridAlignSide", StringComparison.Ordinal) &&
               i18n.Contains("settings.window.gridAlignSide.title", StringComparison.Ordinal),
            "Grid anchor side must be configurable from the pet settings page.");

        Console.WriteLine("PASS: custom companion name rule, persistence, independent positions and UI wiring.");
    }

    static void CheckAppearanceRotation()
    {
        // 纯函数：去重、间隔夹取、当前项不在列表时从第一项开始。
        var normalized = AppearanceRotation.NormalizeIds(new long[] { 0, -1, 5, 5, 7, 0 });
        Assert(normalized.Length == 2 && normalized[0] == 5 && normalized[1] == 7,
            "Rotation id normalization must drop invalid/duplicate ids and keep order.");
        Assert(AppearanceRotation.NormalizeInterval(0) == 30
                && AppearanceRotation.NormalizeInterval(-5) == 30
                && AppearanceRotation.NormalizeInterval(45) == 45
                && AppearanceRotation.NormalizeInterval(1) == 1
                && AppearanceRotation.NormalizeInterval(2000) == 1440,
            "Rotation interval must default to 30 and clamp to 1–1440 minutes.");
        var ids = new long[] { 10, 20, 30 };
        Assert(AppearanceRotation.NextId(Array.Empty<long>(), 10) == 0,
            "Empty rotation list must not select an item.");
        Assert(AppearanceRotation.NextId(ids, 20) == 30
                && AppearanceRotation.NextId(ids, 30) == 10
                && AppearanceRotation.NextId(ids, 99) == 10
                && AppearanceRotation.NextId(new long[] { 7 }, 7) == 7,
            "Rotation must advance in list order, wrap, and start at the first item when current is absent.");

        // Settings/ConfigStore 持久化：列表去重、间隔和开关都写进 config.json。
        var cfg = new Settings
        {
            RotationEnabled = true,
            RotationIntervalMinutes = 17,
            RotationCharacterIds = new long[] { 5, 0, 5, 7 },
            RotationAccessoryIds = new long[] { 9, 9, 0 },
        };
        ConfigStore.Save(cfg);
        var loaded = ConfigStore.Load();
        Assert(loaded.RotationEnabled && loaded.RotationIntervalMinutes == 17,
            "Rotation enabled/interval must persist through config.json.");
        Assert(loaded.RotationCharacterIds.SequenceEqual(new long[] { 5, 7 })
                && loaded.RotationAccessoryIds.SequenceEqual(new long[] { 9 }),
            "Rotation lists must be normalized and deduplicated when persisted.");

        var now = DateTime.UtcNow;
        long nowMs = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
        var rotateCfg = new Settings
        {
            RotationEnabled = true,
            RotationIntervalMinutes = 30,
            RotationCharacterIds = new long[] { 10, 20, 30 },
            RotationAccessoryIds = new long[] { 100, 200 },
            CharacterAssetId = 20,
            AccessoryAssetId = 999,
            RotationLastAppliedUtcMs = nowMs - 31 * 60_000L,
        };
        using (var service = new AppearanceRotationService(rotateCfg))
        {
            long seenCharacter = 0, seenAccessory = 0;
            int events = 0;
            service.Applied += (characterId, accessoryId) =>
            {
                seenCharacter = characterId;
                seenAccessory = accessoryId;
                events++;
            };
            Assert(service.CheckRotation(now),
                "Rotation must fire when the interval has elapsed.");
            Assert(rotateCfg.CharacterAssetId == 30 && rotateCfg.AccessoryAssetId == 100,
                "Rotation must advance character and independently start accessory at the first item.");
            Assert(rotateCfg.LocalAppearance,
                "Rotation must mark appearance as local so user/me cannot overwrite it.");
            Assert(events == 1 && seenCharacter == 30 && seenAccessory == 100,
                "Rotation must notify the UI with the new character/accessory ids.");
            Assert(rotateCfg.RotationLastAppliedUtcMs == nowMs,
                "Rotation must persist its last-applied timestamp for restart/panel-reopen continuity.");
        }

        var charOnlyCfg = new Settings
        {
            RotationEnabled = true,
            RotationIntervalMinutes = 30,
            RotationCharacterIds = new long[] { 10, 20 },
            RotationAccessoryIds = Array.Empty<long>(),
            CharacterAssetId = 20,
            AccessoryAssetId = 555,
            RotationLastAppliedUtcMs = nowMs - 31 * 60_000L,
        };
        using (var service = new AppearanceRotationService(charOnlyCfg))
        {
            Assert(service.CheckRotation(now), "Character-only rotation must still run.");
            Assert(charOnlyCfg.CharacterAssetId == 10 && charOnlyCfg.AccessoryAssetId == 555,
                "An empty accessory list must leave the current accessory untouched.");
        }

        var waitCfg = new Settings
        {
            RotationEnabled = true,
            RotationIntervalMinutes = 30,
            RotationCharacterIds = new long[] { 10, 20 },
            CharacterAssetId = 20,
            RotationLastAppliedUtcMs = nowMs - 5 * 60_000L,
        };
        using (var service = new AppearanceRotationService(waitCfg))
            Assert(!service.CheckRotation(now) && waitCfg.CharacterAssetId == 20,
                "Rotation must not advance before the interval elapses.");

        var disabledCfg = new Settings
        {
            RotationEnabled = false,
            RotationIntervalMinutes = 30,
            RotationCharacterIds = new long[] { 10, 20 },
            CharacterAssetId = 20,
            RotationLastAppliedUtcMs = nowMs - 31 * 60_000L,
        };
        using (var service = new AppearanceRotationService(disabledCfg))
            Assert(!service.CheckRotation(now) && disabledCfg.CharacterAssetId == 20,
                "Disabled rotation must never change appearance.");

        var toggleCfg = new Settings();
        using (var service = new AppearanceRotationService(toggleCfg))
        {
            Assert(service.Toggle("character_skin", 11) && service.Toggle("accessory", 44),
                "Toggle must add valid character/accessory ids.");
            Assert(toggleCfg.RotationCharacterIds.SequenceEqual(new long[] { 11 })
                    && toggleCfg.RotationAccessoryIds.SequenceEqual(new long[] { 44 }),
                "Toggle must update the correct list.");
            Assert(!service.Toggle("character_skin", 11) && toggleCfg.RotationCharacterIds.Length == 0,
                "Toggling an existing id must remove it.");
            Assert(service.Toggle("character_skin", 11) && service.Remove("character_skin", 11)
                    && toggleCfg.RotationCharacterIds.Length == 0
                    && !service.Remove("character_skin", 11),
                "Remove must only delete existing ids.");
            Assert(!service.Toggle("emote", 99) && !service.Toggle("unknown", 1),
                "Emotes/unknown types must never enter either rotation list.");
        }

        var setCfg = new Settings();
        using (var service = new AppearanceRotationService(setCfg))
        {
            service.SetRotation(true, 0);
            Assert(setCfg.RotationEnabled && setCfg.RotationIntervalMinutes == 30
                    && setCfg.RotationLastAppliedUtcMs > 0,
                "Enabling rotation must default the interval to 30 and start the timer window.");
            service.SetRotation(true, 9999);
            Assert(setCfg.RotationIntervalMinutes == 1440,
                "Rotation interval must clamp to 1440 minutes on save.");
            service.SetRotation(false, 45);
            Assert(!setCfg.RotationEnabled && setCfg.RotationIntervalMinutes == 45,
                "Disabling rotation must persist and keep the chosen interval.");
        }

        string rotationSource = ReadRepoSource("src", "Core", "AppearanceRotation.cs");
        Assert(rotationSource.Contains("public static class AppearanceRotation", StringComparison.Ordinal)
                && rotationSource.Contains("public sealed class AppearanceRotationService", StringComparison.Ordinal)
                && rotationSource.Contains("NextId", StringComparison.Ordinal),
            "Rotation pure helper/service must exist.");
        Assert(!rotationSource.Contains("AnnounceAppearanceAsync", StringComparison.Ordinal)
                && !rotationSource.Contains("EmitAsync", StringComparison.Ordinal)
                && !rotationSource.Contains("RoomManager", StringComparison.Ordinal)
                && !rotationSource.Contains("ApiClient", StringComparison.Ordinal),
            "Rotation must stay local and never announce/upload/touch room state.");

        string app = ReadRepoSource("src", "App.cs");
        Assert(app.Contains("public AppearanceRotationService Rotation", StringComparison.Ordinal)
                && app.Contains("Rotation.Start();", StringComparison.Ordinal)
                && app.Contains("Rotation.Dispose();", StringComparison.Ordinal)
                && app.Contains("Pet.ReloadAppearance", StringComparison.Ordinal)
                && app.Contains("Panel?.PushBoot", StringComparison.Ordinal),
            "App must own the rotation timer, refresh the pet preview and push boot to the panel.");

        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        Assert(panel.Contains("rotation = RotationPayload()", StringComparison.Ordinal)
                && panel.Contains("case \"rotation.set\"", StringComparison.Ordinal)
                && panel.Contains("case \"rotation.toggle\"", StringComparison.Ordinal)
                && panel.Contains("case \"rotation.remove\"", StringComparison.Ordinal)
                && panel.Contains("AppearanceRotationService.IsValidType", StringComparison.Ordinal)
                && !panel.Contains("if (!_app.Rotation.Toggle", StringComparison.Ordinal),
            "Panel boot/commands must expose rotation state and treat removal as success.");

        string web = ReadRepoSource("wwwroot", "app.js");
        string css = ReadRepoSource("wwwroot", "style.css");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        Assert(web.Contains("bag.tab.rotation", StringComparison.Ordinal)
                && web.Contains("renderRotationHost", StringComparison.Ordinal)
                && web.Contains("openRotationPicker", StringComparison.Ordinal)
                && web.Contains("rotation.toggle", StringComparison.Ordinal)
                && web.Contains("rotation.remove", StringComparison.Ordinal),
            "Bag rotation subpage, picker and bridge commands must be wired in app.js.");
        Assert(web.Contains("rotationButtonHtml(item.type, item.id)", StringComparison.Ordinal)
                && web.Contains("rotationButtonHtml(x.type, x.mainId)", StringComparison.Ordinal)
                && web.Contains("if (type !== 'character_skin' && type !== 'accessory') return '';", StringComparison.Ordinal)
                && web.Contains("bindRotationButtons(host)", StringComparison.Ordinal),
            "Bag/atlas cards must include rotation buttons for character/accessory only and bind them.");
        Assert(web.Contains("e.stopPropagation();", StringComparison.Ordinal)
                && web.Contains("data-rotation-toggle", StringComparison.Ordinal)
                && web.Contains("aria-pressed", StringComparison.Ordinal),
            "Rotation buttons must stop propagation and expose active/pressed state.");
        int tabStart = web.IndexOf("const BAG_TABS = [", StringComparison.Ordinal);
        int tabEnd = web.IndexOf("];", tabStart, StringComparison.Ordinal);
        Assert(tabStart >= 0 && tabEnd > tabStart
                && web.Substring(tabStart, tabEnd - tabStart).IndexOf("['rotation'", StringComparison.Ordinal)
                    > web.Substring(tabStart, tabEnd - tabStart).IndexOf("['emote'", StringComparison.Ordinal),
            "The rotation bag tab must be the last tab in the row.");
        int cardStart = web.IndexOf("function cardHtml(", StringComparison.Ordinal);
        int cardEnd = web.IndexOf("function isAccessoryEquipped", cardStart, StringComparison.Ordinal);
        Assert(cardStart >= 0 && cardEnd > cardStart, "cardHtml body must be locatable.");
        string cardBlock = web.Substring(cardStart, cardEnd - cardStart);
        int cardFav = cardBlock.IndexOf("class=\"fav\"", StringComparison.Ordinal);
        int cardRotation = cardBlock.IndexOf("${rotation}", StringComparison.Ordinal);
        int atlasStart = web.IndexOf("function atlasCard(", StringComparison.Ordinal);
        int atlasEnd = web.IndexOf("function renderAtlasList", atlasStart, StringComparison.Ordinal);
        Assert(atlasStart >= 0 && atlasEnd > atlasStart, "atlasCard body must be locatable.");
        string atlasBlock = web.Substring(atlasStart, atlasEnd - atlasStart);
        int atlasBadge = atlasBlock.IndexOf("atlas-badge", StringComparison.Ordinal);
        int atlasRotation = atlasBlock.IndexOf("${rotation}", StringComparison.Ordinal);
        Assert(cardFav >= 0 && cardRotation > cardFav,
            "Bag rotation button must be the last action button in the card.");
        Assert(atlasBadge >= 0 && atlasRotation > atlasBadge,
            "Atlas rotation button must be the last action button in the card.");
        Assert(css.Contains(".card .rotation-toggle", StringComparison.Ordinal)
                && css.Contains(".card .rotation-toggle.active", StringComparison.Ordinal)
                && css.Contains(".rotation-section", StringComparison.Ordinal),
            "Rotation card button and stacked section styles must exist.");
        Assert(i18n.Contains("'bag.tab.rotation'", StringComparison.Ordinal)
                && i18n.Contains("'rotation.enable'", StringComparison.Ordinal)
                && i18n.Contains("'rotation.hint'", StringComparison.Ordinal)
                && i18n.Contains("'rotation.pickerTitleCharacter'", StringComparison.Ordinal),
            "Rotation UI must be translated in English/Japanese dictionaries.");
        Assert(!web.Contains("data-lock", StringComparison.Ordinal)
                && !web.Contains("isAssetLocked", StringComparison.Ordinal)
                && !web.Contains("lockButtonHtml", StringComparison.Ordinal),
            "Old advanced-synthesis lock markup/handlers must stay removed; rotation must not reuse them.");
        Console.WriteLine("PASS: appearance rotation persistence, next-item logic, local timer behavior and bag/atlas UI wiring.");
    }

    static void CheckTrayHideOtherPets()
    {
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string en = ReadRepoSource("wwwroot", "locales", "native-en.json");
        string ja = ReadRepoSource("wwwroot", "locales", "native-ja.json");
        Assert(pet.Contains("tray.hideOtherPets", StringComparison.Ordinal)
                && pet.Contains("_hideOtherPetsItem", StringComparison.Ordinal),
            "Tray/context menu must expose the hide-other-pets toggle.");
        Assert(pet.Contains("RefreshCompanions();", StringComparison.Ordinal)
                && panel.Contains("_app.Pet.RefreshCompanions();", StringComparison.Ordinal),
            "Hide-other-pets changes must refresh real remote pets and custom companions.");
        Assert(en.Contains("\"tray.hideOtherPets\"", StringComparison.Ordinal)
                && ja.Contains("\"tray.hideOtherPets\"", StringComparison.Ordinal),
            "Tray hide-other-pets toggle must be localized in English/Japanese.");
        Console.WriteLine("PASS: tray hide-other-pets toggle is localized and refreshes both real and custom pets.");
    }

    static void CheckServerChan()
    {
        string previousRoot = Paths.Root;
        string root = Path.Combine(Path.GetTempPath(), "wuwa-serverchan-" + Guid.NewGuid().ToString("N"));
        try
        {
            Paths.Root = root;
            Directory.CreateDirectory(root);
            Assert(AppUserAgent.Native.StartsWith("Daniel_Lin/WuwatappoNative/", StringComparison.Ordinal)
                    && !AppUserAgent.Native.Contains('+')
                    && AppUserAgent.Version.Length <= 48,
                "The shared User-Agent must keep the Daniel_Lin prefix but never include +commit metadata.");
            string url = "https://sctapi.ftqq.com/KEY123.send";
            Assert(Dpapi.Unprotect(Dpapi.Protect(url)) == url,
                "ServerChan URL must round-trip through DPAPI.");
            Assert(!ServerChanService.TryValidateTemplate("ftp://example.com/x", out _)
                    && !ServerChanService.TryValidateTemplate("", out _)
                    && ServerChanService.TryValidateTemplate("https://api.day.app/key/{title}", out _),
                "ServerChan URL validation must accept http(s) and reject invalid schemes.");

            var handler = new CapturingHandler();
            using var service = new ServerChanService(handler);
            object boot = service.Save(url, true, true, true, true, "all");
            string saved = File.ReadAllText(Paths.ServerChanFile);
            Assert(saved.Contains("urlProtected", StringComparison.Ordinal)
                    && !saved.Contains("KEY123", StringComparison.Ordinal),
                "serverchan.json must not contain the plaintext webhook URL.");
            string bootJson = JsonSerializer.Serialize(boot);
            Assert(!bootJson.Contains("KEY123", StringComparison.Ordinal)
                    && bootJson.Contains("****.send", StringComparison.Ordinal)
                    && bootJson.Contains("\"notifyOnChest\":true", StringComparison.Ordinal),
                "Boot payload must expose only a masked webhook URL and the chest switch.");

            service.NotifyStartAsync("cn").GetAwaiter().GetResult();
            Assert(handler.Calls == 1
                    && handler.LastMethod == HttpMethod.Post
                    && handler.LastBody.Contains("\"event\":\"start\"", StringComparison.Ordinal)
                    && handler.LastBody.Contains("\"action\":\"offline\"", StringComparison.Ordinal)
                    && handler.LastBody.Contains("\"region\":\"cn\"", StringComparison.Ordinal)
                    && !handler.LastBody.Contains("KEY123", StringComparison.Ordinal),
                "Start notification must POST the standard lifecycle payload without the secret URL.");
            service.NotifyExitAsync("cn").GetAwaiter().GetResult();
            Assert(handler.Calls == 2
                    && handler.LastBody.Contains("\"event\":\"exit\"", StringComparison.Ordinal)
                    && handler.LastBody.Contains("\"action\":\"online\"", StringComparison.Ordinal),
                "Exit notification must POST event=exit/action=online.");

            service.NotifyChestAsync("cn", "nat_test_1", "left", 12345, "测试物品", "character_skin", "epic")
                .GetAwaiter().GetResult();
            Assert(handler.Calls == 3
                    && handler.LastBody.Contains("\"event\":\"chest\"", StringComparison.Ordinal)
                    && handler.LastBody.Contains("\"action\":\"chest\"", StringComparison.Ordinal)
                    && handler.LastBody.Contains("\"id\":\"nat_test_1\"", StringComparison.Ordinal)
                    && handler.LastBody.Contains("\"place\":\"left\"", StringComparison.Ordinal)
                    && handler.LastBody.Contains("\"assetId\":12345", StringComparison.Ordinal)
                    && handler.LastBody.Contains("\"rarity\":\"epic\"", StringComparison.Ordinal)
                    && !handler.LastBody.Contains("KEY123", StringComparison.Ordinal),
                "Chest notification must POST event=chest with item fields and rarity.");

            int callsBeforeCommon = handler.Calls;
            service.NotifyChestAsync("cn", "nat_test_2", "right", 54321, "普通物品", "emote", "common")
                .GetAwaiter().GetResult();
            Assert(handler.Calls == callsBeforeCommon,
                "Direct ServerChan must skip common chest notifications to avoid spam.");

            service.Save("https://example.com/hook", true, true, true, true, "all");
            int callsBeforeCustomChest = handler.Calls;
            service.NotifyChestAsync("cn", "nat_test_3", "right", 54321, "普通物品", "emote", "common")
                .GetAwaiter().GetResult();
            Assert(handler.Calls == callsBeforeCustomChest + 1
                    && handler.LastBody.Contains("\"event\":\"chest\"", StringComparison.Ordinal),
                "Custom webhooks must receive every chest rarity for server-side filtering.");

            service.Save("https://example.com/hook", true, true, true, false, "all");
            int callsBeforeChestOff = handler.Calls;
            var chestOff = service.NotifyChestAsync("cn", "nat_test_4", "left", 999, "测试", "accessory", "epic")
                .GetAwaiter().GetResult();
            Assert(handler.Calls == callsBeforeChestOff
                    && JsonSerializer.Serialize(chestOff).Contains("switch_off", StringComparison.Ordinal),
                "notifyOnChest=false must skip chest notifications.");

            service.Save(url, true, true, true, true, "cn");
            int callsBeforeSkip = handler.Calls;
            var skipped = service.NotifyStartAsync("global").GetAwaiter().GetResult();
            Assert(handler.Calls == callsBeforeSkip && JsonSerializer.Serialize(skipped).Contains("region_scope"),
                "regionScope must skip notifications for another region.");

            service.Save("https://api.day.app/key/{title}", true, true, true, true, "all");
            service.TestAsync().GetAwaiter().GetResult();
            Assert(handler.LastMethod == HttpMethod.Get && handler.LastUri.AbsoluteUri.Contains("key/"),
                "URL templates containing {title} must use GET substitution.");
        }
        finally
        {
            Paths.Root = previousRoot;
            try { Directory.Delete(root, true); } catch { }
        }
        Console.WriteLine("PASS: ServerChan webhook stores encrypted URLs, masks them, and sends lifecycle payloads.");
    }

    static void CheckChestNotificationFilters()
    {
        var cfg = new Settings();
        Assert(!ChestNotificationRules.ShouldNotify(cfg, "common", "character_skin"),
            "Common chest rewards must be excluded by default.");
        Assert(!ChestNotificationRules.ShouldNotify(cfg, "uncommon", "accessory"),
            "Uncommon chest rewards must be excluded by default.");
        Assert(ChestNotificationRules.ShouldNotify(cfg, "rare", "character_skin")
                && ChestNotificationRules.ShouldNotify(cfg, "epic", "emote"),
            "Rare/Epic rewards must notify for all three categories by default.");

        cfg.ChestNotifyRules["common"] = new ChestNotifyRule { Enabled = true, Character = false, Accessory = true, Emote = true };
        Assert(!ChestNotificationRules.ShouldNotify(cfg, "common", "character_skin"),
            "A disabled category checkbox must suppress that rarity/category combination.");
        Assert(ChestNotificationRules.ShouldNotify(cfg, "common", "accessory"),
            "Enabled category checkboxes must allow notifications after the rarity is enabled.");

        cfg.NotifyChestClaimed = false;
        Assert(!ChestNotificationRules.ShouldNotify(cfg, "epic", "emote"),
            "The master chest notification toggle must suppress all notifications.");
        cfg.NotifyChestClaimed = true;
        Assert(!ChestNotificationRules.ShouldNotify(cfg, "unknown", "emote")
                && !ChestNotificationRules.ShouldNotify(cfg, "rare", "unknown"),
            "Unknown rarities/categories must never notify.");
        string dtoJson = JsonSerializer.Serialize(ChestNotificationRules.ToDto(cfg.ChestNotifyRules));
        Assert(dtoJson.Contains("\"rare\":{\"enabled\":true", StringComparison.Ordinal)
                && dtoJson.Contains("\"common\":{\"enabled\":", StringComparison.Ordinal),
            "Chest notification matrix DTO must keep the four rarity objects with camelCase fields.");

        Assert(ChestNotificationRules.EmojiFor("common") == "🟢"
                && ChestNotificationRules.EmojiFor("uncommon") == "🔵"
                && ChestNotificationRules.EmojiFor("rare") == "🟣"
                && ChestNotificationRules.EmojiFor("epic") == "🟡",
            "Chest notification rarity emoji mapping is wrong.");
        Localization.SetLocale("zh");
        string text = ChestNotificationRules.BuildClaimMessage("rare", "嘉贝莉娜・团团团团转", "左侧");
        Assert(text == "获得了🟣稀有物资：嘉贝莉娜・团团团团转（左侧宝箱）",
            "Chinese chest notification format must exactly match the required text: " + text);

        string app = ReadRepoSource("src", "App.cs");
        string panel = ReadRepoSource("src", "Ui", "PanelWindow.cs");
        string web = ReadRepoSource("wwwroot", "app.js");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        string nativeEn = ReadRepoSource("wwwroot", "locales", "native-en.json");
        string nativeJa = ReadRepoSource("wwwroot", "locales", "native-ja.json");
        Assert(app.Contains("ChestNotificationRules.ShouldNotify", StringComparison.Ordinal)
                && app.Contains("ChestNotificationRules.BuildClaimMessage", StringComparison.Ordinal),
            "Chest claim path must use the notification filter and localized message helper.");
        Assert(panel.Contains("chestNotifyRules", StringComparison.Ordinal)
                && panel.Contains("ChestNotificationRules.Normalize", StringComparison.Ordinal),
            "Panel boot/settings must carry and normalize the chest notification matrix.");
        Assert(web.Contains("chestNotifyMatrixHtml", StringComparison.Ordinal)
                && web.Contains("data-chest-notify", StringComparison.Ordinal)
                && web.Contains("CHEST_NOTIFY_RARITY_EMOJI", StringComparison.Ordinal),
            "Notification settings UI must render the 4×3 chest filter matrix.");
        Assert(i18n.Contains("'settings.notify.chestMatrix.title'", StringComparison.Ordinal),
            "Chest filter UI keys must be translated in English/Japanese dictionaries.");
        Assert(nativeEn.Contains("app.chest.itemClaim", StringComparison.Ordinal)
                && nativeEn.Contains("app.rarity.epic", StringComparison.Ordinal)
                && nativeJa.Contains("app.chest.itemClaim", StringComparison.Ordinal)
                && nativeJa.Contains("app.rarity.epic", StringComparison.Ordinal),
            "Chest notification message and rarity labels must be localized for English/Japanese.");
        Console.WriteLine("PASS: chest notification rarity/category filters and exact Chinese message format.");
    }

    static void CheckAdvancedSynthRemoved()
    {
        foreach (var (path, label) in new[]
                 {
                     (ReadRepoSource("src", "Core", "Config.cs"), "Config"),
                     (ReadRepoSource("src", "App.cs"), "App"),
                     (ReadRepoSource("src", "Ui", "PanelWindow.cs"), "PanelWindow"),
                     (ReadRepoSource("src", "Program.cs"), "Program"),
                     (ReadRepoSource("src", "Core", "SynthesisLog.cs"), "SynthesisLog"),
                 })
        {
            Assert(!path.Contains("AnyItemSynthesis", StringComparison.Ordinal)
                    && !path.Contains("anyItemSynthesis", StringComparison.Ordinal),
                $"Advanced synthesis settings must be removed from {label}.");
        }
        string web = ReadRepoSource("wwwroot", "app.js");
        string css = ReadRepoSource("wwwroot", "style.css");
        string index = ReadRepoSource("wwwroot", "index.html");
        string i18n = ReadRepoSource("wwwroot", "i18n.js");
        Assert(!web.Contains("anyItemSynthesis", StringComparison.Ordinal)
                && !web.Contains("locks.toggle", StringComparison.Ordinal)
                && !web.Contains("synth-advanced-panel", StringComparison.Ordinal)
                && !web.Contains("lockButtonHtml", StringComparison.Ordinal),
            "Advanced synthesis UI/locks must be removed from app.js.");
        Assert(!css.Contains("card-lock", StringComparison.Ordinal)
                && !css.Contains("synth-advanced", StringComparison.Ordinal),
            "Advanced synthesis/lock CSS must be removed.");
        Assert(!index.Contains("locks.toggle", StringComparison.Ordinal),
            "Preview bridge must no longer expose locks.toggle.");
        Assert(!i18n.Contains("synth.advancedTitle", StringComparison.Ordinal)
                && !i18n.Contains("nav.synthAdvancedOn", StringComparison.Ordinal)
                && !i18n.Contains("locks.json", StringComparison.Ordinal),
            "Advanced synthesis i18n strings must be removed.");
        Assert(web.Contains("KONAMI_CODE", StringComparison.Ordinal)
                && web.Contains("showSynthMemorial", StringComparison.Ordinal)
                && web.Contains("人生自古谁无死？不幸的，高级合成已经被牢库暗杀，无法再为您服务，让我们一起缅怀它", StringComparison.Ordinal)
                && !web.Contains("showAdvancedSynthWarning", StringComparison.Ordinal),
            "Konami sequence must remain as a side-effect-free memorial modal.");
        Assert(web.Contains("renderSynth", StringComparison.Ordinal)
                && web.Contains("synth.auto", StringComparison.Ordinal)
                && web.Contains("synthCheckMode", StringComparison.Ordinal),
            "Normal synthesis UI and auto-synth must remain functional.");
        Console.WriteLine("PASS: advanced synthesis and locks removed; normal synthesis and Konami memorial remain.");
    }

    static void CheckContextMenuDismissBehavior()
    {
        string helper = ReadRepoSource("src", "Pet", "PetContextMenu.cs");
        string pet = ReadRepoSource("src", "Pet", "PetWindow.cs");
        string remote = ReadRepoSource("src", "Pet", "RemoteCatWindow.cs");

        Assert(Regex.IsMatch(helper, @"internal\s+static\s+class\s+PetContextMenu"),
            "A shared PetContextMenu helper must own context-menu display/dismissal.");
        Assert(Regex.IsMatch(helper,
                @"internal\s+static\s+void\s+Show\(\s*ContextMenuStrip\s+menu,\s*Control\s+owner,\s*Point\s+screenPoint,\s*Control\s+dispatcher\s*\)"),
            "PetContextMenu.Show must accept menu/owner/screenPoint/dispatcher.");
        Assert(!helper.Contains("SetForegroundWindow(", StringComparison.Ordinal)
                && !helper.Contains("DllImport", StringComparison.Ordinal),
            "PetContextMenu must not steal foreground from fullscreen games or other apps.");
        Assert(helper.Contains("_openGeneration", StringComparison.Ordinal)
                && helper.Contains("Cursor.Position", StringComparison.Ordinal),
            "Menu dismissal must use the current display generation and only close clicks outside the menu.");
        Assert(helper.Contains("ContainsPoint", StringComparison.Ordinal)
                && helper.Contains("ToolStripMenuItem", StringComparison.Ordinal),
            "Clicks inside submenus must not close the parent menu.");
        Assert(helper.Contains("BeginInvoke", StringComparison.Ordinal),
            "CloseOpen must marshal to the dispatcher UI thread when called from the raw-input thread.");

        Assert(pet.Contains("PetContextMenu.Show(_menu, this, PointToScreen(e.Location), this);", StringComparison.Ordinal),
            "PetWindow right-click must show its menu through PetContextMenu.");
        Assert(!pet.Contains("_menu.Show(this, e.Location)", StringComparison.Ordinal),
            "PetWindow must not bypass PetContextMenu for its right-click menu.");
        Assert(pet.Contains("_hook.PointerDown += vk => PetContextMenu.NotifyPointerDown(vk);", StringComparison.Ordinal),
            "Every mouse-down position, including the settings panel and other pets, must notify the menu helper.");
        Assert(Regex.IsMatch(pet,
                @"_tray\.MouseUp\s*\+=[\s\S]{0,300}?PetContextMenu\.Show\(_menu, null, Cursor\.Position, this\);"),
            "The tray menu must also be shown through PetContextMenu.");
        Assert(!pet.Contains("ContextMenuStrip = _menu", StringComparison.Ordinal),
            "The tray must not let NotifyIcon show the shared menu outside PetContextMenu.");
        Assert(Regex.IsMatch(pet,
                @"protected\s+override\s+void\s+OnMouseDown\(MouseEventArgs\s+e\)[\s\S]{0,400}?PetContextMenu\.CloseOpen\(\);"),
            "PetWindow.OnMouseDown must close any open context menu first.");
        Assert(Regex.IsMatch(pet,
                @"if\s*\(_cfg\.ClickThrough\)\s*\{[\s\S]{0,200}?PetContextMenu\.CloseOpen\(\);"),
            "Enabling click-through must close the menu that triggered it.");

        string hook = ReadRepoSource("src", "Pet", "GlobalInputHook.cs");
        Assert(Regex.IsMatch(hook, @"public\s+event\s+Action<int>\s+PointerDown;") &&
               Regex.IsMatch(hook, @"PointerDown\?\.Invoke\(vk\)"),
            "GlobalInputHook must raise PointerDown for every mouse press, including own-process windows.");

        Assert(remote.Contains("PetContextMenu.Show(_menu, null, Cursor.Position, this);", StringComparison.Ordinal),
            "RemoteCatWindow right-click must show its menu through PetContextMenu.");
        Assert(!remote.Contains("_menu?.Show(Cursor.Position)", StringComparison.Ordinal),
            "RemoteCatWindow must not bypass PetContextMenu for its right-click menu.");
        Assert(Regex.IsMatch(remote,
                @"protected\s+override\s+void\s+OnMouseDown\(MouseEventArgs\s+e\)[\s\S]{0,400}?PetContextMenu\.CloseOpen\(\);"),
            "RemoteCatWindow.OnMouseDown must close any open context menu first.");

        Console.WriteLine("PASS: context menus (pet, remote, tray) close on any outside click and on click-through.");
    }

    static string ReadRepoSource(params string[] relativeParts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            string candidate = Path.Combine(dir.FullName, Path.Combine(relativeParts));
            if (File.Exists(candidate)) return File.ReadAllText(candidate);
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Static source check could not find " + Path.Combine(relativeParts));
    }

    static void SetField(object target, string name, object value)
    {
        var field = target.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (field == null) throw new InvalidOperationException("Field not found: " + name);
        field.SetValue(target, value);
    }

    static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    sealed class ScriptedHandler : HttpMessageHandler
    {
        readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;
        public string LastBody { get; private set; } = "";

        public ScriptedHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        {
            _respond = respond;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastBody = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            return _respond(request);
        }
    }

    sealed class CapturingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public HttpMethod LastMethod { get; private set; }
        public Uri LastUri { get; private set; }
        public string LastBody { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            LastMethod = request.Method;
            LastUri = request.RequestUri;
            LastBody = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"code\":0,\"message\":\"ok\"}", Encoding.UTF8, "application/json"),
            };
        }
    }

    sealed class CountingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
