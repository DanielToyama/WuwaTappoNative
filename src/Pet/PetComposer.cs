using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Threading;
using WuwatappoNative.Assets;
using WuwatappoNative.Core;

namespace WuwatappoNative.Pet;

public sealed class PetFrames
{
    public Image Head1, Head2, Body1, Body2, Body3, Accessory;
    /// <summary>配件锚点：角色皮肤顶层偏移；没有真实皮肤帧时退回配件自身偏移。</summary>
    public double AccOffsetX, AccOffsetY;
    readonly object _frameGate = new();

    /// <summary>必须整套角色帧到齐才算 Ready，避免真实头部/默认身体这类拼接画面。</summary>
    public bool Ready => Head1 != null && Head2 != null && Body1 != null && Body2 != null && Body3 != null;

    public void ApplyCharacterFrames(Image head1, Image head2, Image body1, Image body2, Image body3)
    {
        lock (_frameGate)
        {
            Head1 = head1;
            Head2 = head2;
            Body1 = body1;
            Body2 = body2;
            Body3 = body3;
        }
        Interlocked.Exchange(ref _fallbackPending, 0);
    }

    internal void BeginFallback() => Interlocked.Exchange(ref _fallbackPending, 1);
    internal void EndFallback() => Interlocked.Exchange(ref _fallbackPending, 0);

    int _pending;
    int _fallbackPending;
    /// <summary>还有图片在下载或等待超时默认帧。Ready 可能已经是默认图，Loading 仍为 true。</summary>
    public bool Loading => Volatile.Read(ref _pending) > 0 || Volatile.Read(ref _fallbackPending) > 0;

    internal void AddPending() => Interlocked.Increment(ref _pending);
    internal void CompletePending()
    {
        if (Interlocked.Decrement(ref _pending) < 0) Interlocked.Exchange(ref _pending, 0);
    }

    /// <summary>任一帧到货（含失败后的默认图兜底）都会触发，窗口据此重绘。</summary>
    public event Action Changed;

    internal void RaiseChanged()
    {
        var handler = Changed;
        if (handler == null) return;
        try { handler(); } catch { }
    }
}

/// <summary>
/// 把角色 id / 配件 id 解析成帧资源。
/// 同一套装扮只保留一个 PetFrames 实例，多个窗口共享，谁先到货都会通知全部订阅者。
/// </summary>
public sealed class PetImageLoader
{
    readonly Catalog _catalog;
    readonly AssetStore _store;
    readonly Dictionary<string, PetFrames> _cache = new();
    readonly object _gate = new();

    public PetImageLoader(Catalog catalog, AssetStore store)
    {
        _catalog = catalog;
        _store = store;
    }

    public PetFrames Get(long skinId, long accessoryId)
    {
        string key = skinId + "/" + accessoryId;
        lock (_gate)
        {
            if (_cache.TryGetValue(key, out var cached)) return cached;
        }

        var frames = new PetFrames();
        var skin = skinId > 0 ? _catalog.Find("character_skin", skinId) : null;
        bool hasSkin = skin != null && !string.IsNullOrEmpty(skin.Frame("head1")?.Url);
        bool catalogLoaded = _catalog.Count("character_skin") > 0;

        if (hasSkin)
        {
            string[] urls =
            {
                _catalog.CdnUrl(skin.Frame("head1").Url),
                _catalog.CdnUrl((skin.Frame("head2") ?? skin.Frame("head1")).Url),
                _catalog.CdnUrl(skin.Frame("body1").Url),
                _catalog.CdnUrl((skin.Frame("body2") ?? skin.Frame("body1")).Url),
                _catalog.CdnUrl((skin.Frame("body3") ?? skin.Frame("body1")).Url),
            };
            var loaded = new Image[5];
            var remaining = new[] { urls.Length };
            for (int i = 0; i < urls.Length; i++)
            {
                int slot = i;
                Fetch(urls[i], img =>
                {
                    loaded[slot] = img;
                    if (Interlocked.Decrement(ref remaining[0]) != 0) return;
                    if (loaded[0] != null && loaded[1] != null && loaded[2] != null && loaded[3] != null && loaded[4] != null)
                        frames.ApplyCharacterFrames(loaded[0], loaded[1], loaded[2], loaded[3], loaded[4]);
                }, frames);
            }
        }
        else
        {
            LoadDefaultFrames(frames);
        }

        var acc = accessoryId > 0 ? _catalog.Find("accessory", accessoryId) : null;
        if (acc != null)
        {
            // 原版把角色皮肤顶层的 offset 应用到配件层，头和身体保持 200×200 原位：
            // 团团团团转系列等矮角色靠 offset_y=16/22 把配件下移，缺失就会显得配件悬浮。
            var offset = ResolveAccessoryOffset(skin, hasSkin, acc);
            frames.AccOffsetX = offset.X;
            frames.AccOffsetY = offset.Y;
            frames.Accessory = Fetch(_catalog.CdnUrl(acc.Url), v => frames.Accessory = v, frames);
        }

        // 目录还没加载完时无法判断这个 id 是真的不存在还是暂时查不到：先给默认图但不入缓存，
        // 等 Catalog.Loaded 后重新解析，避免把默认皮肤固化成结果。
        bool cacheable = hasSkin || catalogLoaded || skinId <= 0;
        if (cacheable)
        {
            lock (_gate) _cache[key] = frames;
        }

        if (!frames.Ready) StartFallback(frames);
        return frames;
    }

    /// <summary>
    /// 配件锚点：原版只使用角色皮肤顶层的 offset_x/offset_y（头/身体不动），
    /// 配件自身的目录偏移和 my_offset 都不参与桌宠渲染。
    /// 没有真实皮肤帧时保留旧行为，用配件目录偏移兜底；用户本地微调仍由绘制端另外叠加。
    /// </summary>
    internal static (double X, double Y) ResolveAccessoryOffset(AssetEntry skin, bool hasSkin, AssetEntry accessory)
    {
        if (hasSkin && skin != null) return (skin.OffsetX, skin.OffsetY);
        return (accessory?.OffsetX ?? 0, accessory?.OffsetY ?? 0);
    }

    static void LoadDefaultFrames(PetFrames frames)
    {
        frames.ApplyCharacterFrames(
            LoadLocal("role_1501_1001_head_1.png"),
            LoadLocal("role_1501_1001_head_2.png"),
            LoadLocal("role_1501_1001_body_1.png"),
            LoadLocal("role_1501_1001_body_2.png"),
            LoadLocal("role_1501_1001_body_3.png"));
    }

    static Image LoadLocal(string file)
    {
        string path = System.IO.Path.Combine(Core.Paths.DefaultAssets, file);
        try
        {
            if (!System.IO.File.Exists(path)) return null;
            var bytes = System.IO.File.ReadAllBytes(path);
            using var ms = new System.IO.MemoryStream(bytes);
            using var src = Image.FromStream(ms);
            return new Bitmap(src);
        }
        catch { return null; }
    }

    /// <summary>下载迟迟不完成时用默认图补位，至少不留下空白桌宠。</summary>
    static void StartFallback(PetFrames frames)
    {
        frames.BeginFallback();
        _ = Task.Run(async () =>
        {
            for (int i = 0; i < 3 && !frames.Ready; i++) await Task.Delay(4000);
            if (frames.Ready)
            {
                frames.EndFallback();
                return;
            }
            LoadDefaultFrames(frames);
            if (!frames.Ready)
            {
                frames.EndFallback();
                return;
            }
            Core.Log.Write("外观下载超时，回退默认帧");
            frames.RaiseChanged();
        });
    }

    /// <summary>同步取图；未缓存时后台下载，完成后回填并通知所有窗口重绘。</summary>
    Image Fetch(string url, Action<Image> assign, PetFrames frames)
    {
        if (string.IsNullOrEmpty(url)) { assign(null); return null; }
        // onStarted 在真正发起下载时 +1；完成回调无论成功失败都 -1，并只从缓存读取，
        // 绝不能再次调用 Get(url)，否则失败会重新 Prefetch，形成无限下载风暴。
        var img = _store.Get(url, () =>
        {
            try
            {
                assign(_store.GetCached(url));
            }
            finally
            {
                frames.CompletePending();
                frames.RaiseChanged();
            }
        }, () => frames.AddPending());
        if (img != null) assign(img);
        return img;
    }

    public void Clear()
    {
        lock (_gate) _cache.Clear();
    }
}

public static class PetComposer
{
    public const int WindowW = 272;
    /// <summary>舞台高度 331；底部额外 10px 透明边距用于预渲染底栏阴影。</summary>
    public const int StripShadowMargin = 10;
    public const int WindowH = 331 + StripShadowMargin;
    public const int CatX = 24, CatY = 120, CatSize = 200;
    public const int InfoY = 299;
    public const int CounterX = 24, CounterW = 136, CounterH = 32;
    public const int ToolbarX = 165, ToolbarW = 61;
    public const int KeyboardZoneX = 167, KeyboardZoneW = 24;
    public const int MenuZoneX = 194, MenuZoneW = 26;

    public static readonly Rectangle CounterRect = new(CounterX, InfoY, CounterW, CounterH);
    public static readonly Rectangle KeyboardRect = new(KeyboardZoneX, InfoY, KeyboardZoneW, CounterH);
    public static readonly Rectangle MenuRect = new(MenuZoneX, InfoY, MenuZoneW, CounterH);
    public static readonly Rectangle CatRect = new(CatX, CatY, CatSize, CatSize);

    public static readonly Color Cream = Color.FromArgb(253, 249, 237);
    public static readonly Color Ink = Color.FromArgb(142, 94, 67);
    public static readonly Color InkStrong = Color.FromArgb(110, 69, 45);
    public static readonly Color Border = Color.FromArgb(231, 183, 124);

    public sealed class Info
    {
        public long Clicks;
        public bool KeyboardOn;
        public string Nickname;
        public EmoteBubbleLayer Bubbles;
        public KeyBubbleLayer KeyBubbles;
        public EmoteWheelLayer Wheel;
        public long ChestLeftTs, ChestRightTs;
        public long NowMs;
        public bool ShowChestLeft, ShowChestRight;
        public bool Selected;
        /// <summary>只水平翻转角色皮肤/头饰，底栏、气泡和宝箱保持正方向。</summary>
        public bool Mirror;
        /// <summary>是否绘制计数条/工具栏/手部压条；关闭时角色本体、宝箱、气泡和轮盘仍照常显示。</summary>
        public bool ShowBar = true;
        internal Overlay[] Overlays;
        internal Bitmap BarImage;
        /// <summary>登录态异常时计数条统一显示“未登录”，不再显示点击数。</summary>
        public bool ShowLoggedOut;
        /// <summary>底栏用本地时间代替点击数（时间开关或游客模式时启用）。</summary>
        public bool ShowClock;
        /// <summary>底栏时间文本 HH:mm；冒号隐藏时用空格占位，保持布局稳定。</summary>
        public string ClockText;
        /// <summary>“未登录”文字颜色；冲突用琥珀、失效/未登录用红色，均需在底栏上可读。</summary>
        public Color LoggedOutColor;
        public Image ChestButton, ChestCountdown;
        public bool Loading;
        public double LoadingPhase;
        /// <summary>官方 1.0.7 设备休眠形态：闭眼、角色灰度化，左上角冒出 Zzz。</summary>
        public bool Sleeping;
        public double SleepingPhase;
        /// <summary>
        /// 当前版本命中停机规则：与休眠共用灰度 + 左侧按钮布局，但不闭眼、不画 Zzz；
        /// 底栏文字改为“需要更新”，左侧按钮为“更新”。
        /// </summary>
        public bool UpdateRequired;
        public int AccOffsetX, AccOffsetY;
        public int AccScalePercent = 100, AccRotationDegrees;
        public Color BarColor;
        public Color BarTextColor;
        /// <summary>键盘/菜单等底栏按钮图标的实际绘制色；由主题色按底栏背景派生，保证对比度。</summary>
        public Color BarAccentColor;
        /// <summary>键盘关闭时的次要按钮图标色；与 BarAccentColor 同色相但更弱，仍保证可读。</summary>
        public Color BarAccentMutedColor;
    }

    public static readonly Rectangle ChestLeftRect = new(183, 263, 62, 44);
    public static readonly Rectangle ChestRightRect = new(193, 215, 62, 44);
    const long ChestCycleMs = 30 * 60 * 1000;
    /// <summary>宝箱时间戳为 0/缺失时表示尚未生成，官方按“已到点可开启”处理。</summary>
    public static bool ChestReady(long ts, long now) => ts <= 0 || now >= ts;
    public static bool ChestVisible(long ts, long now, bool alwaysShow, bool hovering)
        => alwaysShow || hovering || ChestReady(ts, now);

    public static Bitmap Compose(PetFrames f, int bodyFrame, int headFrame, Size pixelSize, Info info, double opacity = 1.0)
    {
        var bmp = new Bitmap(pixelSize.Width, pixelSize.Height, PixelFormat.Format32bppPArgb);
        ComposeInto(bmp, f, bodyFrame, headFrame, info, opacity);
        return bmp;
    }

    /// <summary>把同一帧画到已有位图上（窗口重绘很频繁，避免每次分配新位图）。</summary>
    public static void ComposeInto(Bitmap bmp, PetFrames f, int bodyFrame, int headFrame, Info info, double opacity = 1.0)
        => ComposeInto(bmp, f, bodyFrame, headFrame, info, opacity, null);

    internal static void ComposeInto(Bitmap bmp, PetFrames f, int bodyFrame, int headFrame, Info info, FrameCache cache)
        => ComposeInto(bmp, f, bodyFrame, headFrame, info, 1.0, cache);

    static void ComposeInto(Bitmap bmp, PetFrames f, int bodyFrame, int headFrame, Info info, double opacity, FrameCache cache)
    {
        float s = bmp.Width / (float)WindowW;
        // 休眠时固定使用闭眼帧（Head2），忽略眨眼计时器当前的睁/闭状态；需要更新只灰度、不闭眼。
        int effectiveHeadFrame = info.Sleeping ? 2 : headFrame;
        // 休眠 / 需要更新共用同一套形态：内容整体灰度并右移，左侧腾出按钮位置。
        bool gray = info.Sleeping || info.UpdateRequired;
        Image head = effectiveHeadFrame == 2 ? f.Head2 ?? f.Head1 : f.Head1;
        Image body = bodyFrame switch { 2 => f.Body2 ?? f.Body1, 3 => f.Body3 ?? f.Body1, _ => f.Body1 };
        var cat = Scaled(CatRect, s);
        if (cache != null && !cache.PrepareFrame(bmp, f, info, s, cat, head, body)) return;

        using var g = Graphics.FromImage(bmp);
        Configure(g);
        // 休眠时所有原有内容整体右移，让横条正左侧腾出按钮位置；窗口本身会同步左移同样像素，
        // 因此猫、底栏、图标在屏幕上的位置和相对居中关系完全不变。
        var contentState = g.Save();
        if (gray) g.TranslateTransform(SleepingContentPad * s, 0);
        if (cache == null)
        {
            DrawCharacter(g, s, head, body, f.Accessory, f.AccOffsetX + info.AccOffsetX, f.AccOffsetY + info.AccOffsetY,
                info.AccScalePercent, info.AccRotationDegrees, cat, info.Mirror, gray);
        }
        else cache.PaintCharacter(g, cat, gray);
        if (info.Sleeping) DrawSleepingZzz(g, s, info.SleepingPhase, cat);
        DrawOverlays(g, info.Overlays);
        if (info.Selected)
            DrawSelection(g, new RectangleF(cat.X, cat.Y, cat.Width, cat.Height), s);

        if (info.Bubbles != null)
            info.Bubbles.Draw(g, s, (CatX + CatSize / 2f) * s, (CatY + CatSize / 2f) * s);
        info.KeyBubbles?.Draw(g, s, (CatX + CatSize / 2f) * s, (CatY + CatSize / 2f) * s);

        DrawChests(g, s, info);
        info.Wheel?.Draw(g, s, CatX, CatY);

        // 气泡、宝箱、轮盘仍在底栏后面，不能把整个桌宠合成一张背景缓存。
        if (info.ShowBar)
        {
            if (cache == null)
            {
                DrawStrip(g, s, info);
                DrawHandsOverStrip(g, s, body, cat, info.Mirror);
            }
            else cache.PaintStrip(g, cat);
        }
        if (info.Loading) DrawLoading(g, s, info.LoadingPhase, CatX + CatSize - 30, CatY + 30);
        if (gray)
        {
            g.Restore(contentState);
            if (info.ShowBar)
            {
                // 按钮在横条外正左侧，使用窗口坐标并保留主题色（不受内容整体右移/灰度影响）。
                var button = GetStripLayout(s, true).ActivateButton;
                button.Offset(SleepingContentPad * s, 0);
                DrawActivateButton(g, s, button, info);
            }
        }
        cache?.FinishFrame(bmp, info);
        if (opacity < 0.999)
        {
            using var attrs = new ImageAttributes();
            var matrix = new ColorMatrix { Matrix33 = (float)Math.Clamp(opacity, 0.1, 1.0) };
            attrs.SetColorMatrix(matrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
            using var copy = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppPArgb);
            using (var cg = Graphics.FromImage(copy)) cg.DrawImage(bmp, 0, 0);
            g.Clear(Color.Transparent);
            g.DrawImage(copy, new Rectangle(0, 0, copy.Width, copy.Height), 0, 0, copy.Width, copy.Height, GraphicsUnit.Pixel, attrs);
        }
    }

    static void Configure(Graphics g)
    {
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
    }

    internal readonly record struct Overlay(Bitmap Image, Rectangle Bounds);

    static void DrawOverlays(Graphics g, Overlay[] overlays)
    {
        if (overlays == null) return;
        foreach (var overlay in overlays) DrawWidget(g, overlay.Image, overlay.Bounds);
    }

    static void DrawWidget(Graphics g, Bitmap image, Rectangle bounds, ImageAttributes attrs = null)
    {
        if (attrs == null)
        {
            if (image.Size == bounds.Size) g.DrawImageUnscaled(image, bounds.Location);
            else g.DrawImage(image, bounds, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
        }
        else g.DrawImage(image, bounds, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
    }

    // 先把模块图片铺在底色上，再一次填充整条底栏，圆角与原生底栏同样平滑。
    static Brush WidgetBrush(Bitmap image, Rectangle counter, Rectangle bar, Color barColor, bool grayscale = false)
    {
        using var fill = new Bitmap(bar.Width, bar.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(fill))
        {
            g.Clear(barColor);
            counter.Offset(-bar.X, -bar.Y);
            if (grayscale)
            {
                using var attrs = CreateGrayscaleAttributes();
                DrawWidget(g, image, counter, attrs);
            }
            else DrawWidget(g, image, counter);
        }
        var brush = new TextureBrush(fill, WrapMode.Clamp);
        brush.TranslateTransform(bar.X, bar.Y);
        return brush;
    }

    static void MirrorCharacter(Graphics g, Rectangle cat)
    {
        float cx = cat.X + cat.Width / 2f;
        g.TranslateTransform(cx, 0);
        g.ScaleTransform(-1, 1);
        g.TranslateTransform(-cx, 0);
    }

    static void DrawCharacter(Graphics g, float s, Image head, Image body, Image accessory, double offsetX, double offsetY,
        int scalePercent, int rotationDegrees, Rectangle cat, bool mirror, bool grayscale = false)
    {
        GraphicsState mirrorState = null;
        using var attrs = grayscale ? CreateGrayscaleAttributes() : null;
        try
        {
            if (mirror)
            {
                // 只翻转角色层；调用方在角色层之外绘制底栏、气泡和宝箱。
                mirrorState = g.Save();
                MirrorCharacter(g, cat);
            }

            DrawCharacterImage(g, head, cat, attrs);
            DrawCharacterImage(g, body, cat, attrs);
            if (accessory != null)
            {
                int ax = (int)Math.Round((CatX + offsetX) * s);
                int ay = (int)Math.Round((CatY + offsetY) * s);
                scalePercent = Math.Clamp(scalePercent <= 0 ? 100 : scalePercent,
                    AccessoryTransform.MinScalePercent, AccessoryTransform.MaxScalePercent);
                rotationDegrees = Math.Clamp(rotationDegrees,
                    AccessoryTransform.MinRotationDegrees, AccessoryTransform.MaxRotationDegrees);
                var dest = new Rectangle(ax, ay, cat.Width, cat.Height);
                if (scalePercent != 100 || rotationDegrees != 0)
                {
                    // 只对头饰做围绕自身中心的缩放/旋转，头和身体保持原样。
                    var state = g.Save();
                    try
                    {
                        float cx = ax + cat.Width / 2f;
                        float cy = ay + cat.Height / 2f;
                        g.TranslateTransform(cx, cy);
                        g.RotateTransform(rotationDegrees);
                        g.ScaleTransform(scalePercent / 100f, scalePercent / 100f);
                        g.TranslateTransform(-cx, -cy);
                        DrawCharacterImage(g, accessory, dest, attrs);
                    }
                    finally { g.Restore(state); }
                }
                else
                {
                    DrawCharacterImage(g, accessory, dest, attrs);
                }
            }
        }
        finally
        {
            if (mirrorState != null) g.Restore(mirrorState);
        }
    }

    static void DrawCharacterImage(Graphics g, Image image, Rectangle dest, ImageAttributes attrs)
    {
        if (image == null) return;
        if (attrs == null) g.DrawImage(image, dest);
        else g.DrawImage(image, dest, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
    }

    static ImageAttributes CreateGrayscaleAttributes()
    {
        var attrs = new ImageAttributes();
        var matrix = new ColorMatrix(new[]
        {
            new[] { 0.299f, 0.299f, 0.299f, 0f, 0f },
            new[] { 0.587f, 0.587f, 0.587f, 0f, 0f },
            new[] { 0.114f, 0.114f, 0.114f, 0f, 0f },
            new[] { 0f, 0f, 0f, 1f, 0f },
            new[] { 0f, 0f, 0f, 0f, 1f },
        });
        attrs.SetColorMatrix(matrix);
        return attrs;
    }

    static void DrawSleepingZzz(Graphics g, float s, double phase, Rectangle cat)
    {
        float t = (float)(phase - Math.Floor(phase));
        for (int i = 0; i < 3; i++)
        {
            double local = (t + i * 0.27) % 1.0;
            float rise = (float)Math.Sin(local * Math.PI) * 4.5f;
            float x = cat.X + (8 + i * 9) * s;
            float y = cat.Y + (25 - i * 11 - rise) * s;
            float size = (10f + i * 4.5f) * s;
            int alpha = Math.Clamp((int)(135 + 95 * Math.Sin(local * Math.PI)), 0, 255);
            using var outline = new Pen(Color.FromArgb(Math.Min(255, alpha + 20), 250, 250, 245), 3.0f * s)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            using var pen = new Pen(Color.FromArgb(alpha, 118, 128, 140), 1.6f * s)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            DrawZGlyph(g, outline, x, y, size);
            DrawZGlyph(g, pen, x, y, size);
        }
    }

    static void DrawZGlyph(Graphics g, Pen pen, float x, float y, float size)
    {
        float w = size * 0.82f;
        float h = size * 1.05f;
        g.DrawLine(pen, x, y, x + w, y);
        g.DrawLine(pen, x + w, y, x, y + h);
        g.DrawLine(pen, x, y + h, x + w, y + h);
    }

    /// <summary>按需缓存两种头部、三种身体帧，另存覆盖底栏的手部区域。</summary>
    internal sealed class FrameCache : IDisposable
    {
        const int HeadCount = 2, BodyCount = 3;
        readonly StripShadow _shadow = new();
        readonly (Image Source, Bitmap Scaled, Bitmap Hands)[] _sprites = new (Image, Bitmap, Bitmap)[HeadCount + BodyCount];
        Bitmap _head, _body, _hands, _accessory, _strip, _lastFrame;
        int _stripTop;
        (PetFrames Frames, Size Size, bool Mirror) _layout;
        (Image Head, Image Body, Overlay[] Overlays, bool Sleeping, bool UpdateRequired) _pose;
        (Image Image, double X, double Y, int Scale, int Rotation) _accessoryKey;
        (bool ShowBar, bool ShowLoggedOut, bool ShowClock, string ClockText, long Clicks, Bitmap BarImage,
            bool KeyboardOn, Color BarColor, Color BarTextColor, Color BarAccentColor, Color BarAccentMutedColor,
            Color LoggedOutColor, string Locale, bool Sleeping, bool UpdateRequired) _stripKey;

        // 目标位图和状态都未变时直接复用上一帧。外部改写过位图后须先使其失效。
        internal void Invalidate() => _lastFrame = null;

        internal bool PrepareFrame(Bitmap target, PetFrames f, Info info, float scale, Rectangle cat, Image head, Image body)
        {
            var size = target.Size;
            var layout = (f, size, info.Mirror);
            var pose = (head, body, info.Overlays, info.Sleeping, info.UpdateRequired);
            var accessory = (f.Accessory, X: f.AccOffsetX + info.AccOffsetX, Y: f.AccOffsetY + info.AccOffsetY,
                info.AccScalePercent, info.AccRotationDegrees);
            // 需要更新时底栏文字固定为“需要更新”，计数/时钟都不参与缓存键。
            bool counter = info.ShowBar && !info.ShowLoggedOut && !info.UpdateRequired && info.BarImage == null;
            var strip = (info.ShowBar, info.ShowLoggedOut, info.ShowClock, counter && info.ShowClock ? info.ClockText : null,
                counter && !info.ShowClock ? info.Clicks : 0L, info.BarImage, info.KeyboardOn, info.BarColor, info.BarTextColor,
                info.BarAccentColor, info.BarAccentMutedColor, info.LoggedOutColor, Localization.Current, info.Sleeping,
                info.UpdateRequired);
            bool reset = _layout != layout;
            if (!reset && _lastFrame == target && _pose == pose && _accessoryKey == accessory && _stripKey == strip && IsStatic(info))
                return false;
            Invalidate();
            if (reset) ClearSprites();
            if (reset || _pose != pose)
            {
                int headIndex = head == f.Head2 ? 1 : 0;
                int bodyIndex = body == f.Body3 ? 2 : body == f.Body2 ? 1 : 0;
                _head = Sprite(headIndex, head, target, cat, info.Mirror).Scaled;
                (_body, _hands) = Sprite(HeadCount + bodyIndex, body, target, cat, info.Mirror);
                _pose = pose;
            }
            if (reset || _accessoryKey != accessory)
            {
                _accessoryKey = accessory;
                UpdateAccessory(size, scale, cat, info.Mirror);
            }
            if (reset || _stripKey != strip)
            {
                UpdateStrip(size, scale, info);
                _stripKey = strip;
            }
            _layout = layout;
            return true;
        }

        void UpdateAccessory(Size size, float scale, Rectangle cat, bool mirror)
        {
            var (image, x, y, percent, rotation) = _accessoryKey;
            if (image == null)
            {
                _accessory?.Dispose();
                _accessory = null;
                return;
            }
            Prepare(ref _accessory, size);
            using var g = Graphics.FromImage(_accessory);
            Configure(g);
            DrawCharacter(g, scale, null, null, image, x, y, percent, rotation, cat, mirror);
        }

        void UpdateStrip(Size size, float scale, Info info)
        {
            if (!info.ShowBar)
            {
                _shadow.Dispose();
                _strip?.Dispose();
                _strip = null;
                return;
            }
            // 仅保存底栏和阴影覆盖的行。
            _stripTop = Math.Max(0, (int)Math.Round(InfoY * scale) - 2 * StripBlur(scale));
            Prepare(ref _strip, new Size(size.Width, Math.Max(1, size.Height - _stripTop)));
            using var g = Graphics.FromImage(_strip);
            Configure(g);
            g.TranslateTransform(0, -_stripTop);
            DrawStrip(g, scale, info, _shadow);
        }

        static bool IsStatic(Info info) =>
            !info.Loading && !info.Sleeping && !info.Selected && !info.ShowChestLeft && !info.ShowChestRight
            && info.Bubbles?.Active != true && info.KeyBubbles?.Active != true && info.Wheel?.Open != true;

        internal void PaintCharacter(Graphics g, Rectangle cat, bool grayscale)
        {
            using var attrs = grayscale ? CreateGrayscaleAttributes() : null;
            if (_head != null) DrawCharacterImage(g, _head, cat, attrs);
            if (_body != null) DrawCharacterImage(g, _body, cat, attrs);
            if (_accessory != null)
            {
                var rect = new Rectangle(0, 0, _accessory.Width, _accessory.Height);
                if (attrs == null) g.DrawImageUnscaled(_accessory, 0, 0);
                else g.DrawImage(_accessory, rect, 0, 0, rect.Width, rect.Height, GraphicsUnit.Pixel, attrs);
            }
        }

        internal void PaintStrip(Graphics g, Rectangle cat)
        {
            g.DrawImageUnscaled(_strip, 0, _stripTop);
            if (_hands != null) g.DrawImageUnscaled(_hands, cat.X, cat.Bottom - _hands.Height);
        }

        internal void FinishFrame(Bitmap target, Info info)
        {
            if (IsStatic(info)) _lastFrame = target;
        }

        // GDI+ 的双三次插值与目标坐标和镜像有关，在原坐标缩放后仅保留角色区域。
        (Bitmap Scaled, Bitmap Hands) Sprite(int index, Image source, Bitmap target, Rectangle cat, bool mirror)
        {
            if (source == null) return default;
            ref var slot = ref _sprites[index];
            if (slot.Source == source) return (slot.Scaled, slot.Hands);
            using (var g = Graphics.FromImage(target))
            {
                Configure(g);
                if (mirror) MirrorCharacter(g, cat);
                g.DrawImage(source, cat);
            }
            slot.Scaled?.Dispose();
            slot.Scaled = target.Clone(cat, PixelFormat.Format32bppPArgb);
            if (index >= HeadCount)
            {
                float scale = target.Width / (float)WindowW;
                int top = (int)Math.Round(InfoY * scale);
                Prepare(ref slot.Hands, new Size(cat.Width, cat.Bottom - top));
                using var g = Graphics.FromImage(slot.Hands);
                Configure(g);
                g.TranslateTransform(-cat.X, -top);
                DrawHandsOverStrip(g, scale, slot.Scaled, cat, false);
            }
            slot.Source = source;
            return (slot.Scaled, slot.Hands);
        }

        void ClearSprites()
        {
            foreach (var sprite in _sprites)
            {
                sprite.Scaled?.Dispose();
                sprite.Hands?.Dispose();
            }
            Array.Clear(_sprites);
        }

        static void Prepare(ref Bitmap bitmap, Size size)
        {
            if (bitmap == null || bitmap.Size != size)
            {
                bitmap?.Dispose();
                bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            }
        }

        public void Dispose()
        {
            ClearSprites();
            _accessory?.Dispose();
            _shadow.Dispose();
            _strip?.Dispose();
            _head = _body = _hands = _accessory = _strip = _lastFrame = null;
            _layout = default;
            _pose = default;
            _accessoryKey = default;
            _stripKey = default;
        }
    }

    internal static Rectangle CounterBounds(float scale)
    {
        var counter = Scaled(CounterRect, scale);
        counter.Height = (int)Math.Round(CounterRect.Bottom * scale) - counter.Top;
        return counter;
    }

    internal static Rectangle StripBounds(Rectangle counter, float scale) =>
        Rectangle.FromLTRB(counter.Left, counter.Top,
            (int)Math.Round(ToolbarX * scale) + (int)Math.Round(ToolbarW * scale), counter.Bottom);

    static float StripRadius(float scale) => CounterH * scale / 2;

    static int StripBlur(float scale) => Math.Max(2, (int)Math.Round(4 * scale));

    // 桌宠和采集窗口的尺寸通常不同，各自保留阴影，避免时钟跳秒时交替重建。
    sealed class StripShadow : IDisposable
    {
        Bitmap _bitmap;
        (int W, int H, int Radius, int Blur, int Color) _key;

        public void Draw(Graphics g, float s, Rectangle bar, Color barColor, bool grayscale = false)
        {
            int radius = Math.Max(2, (int)Math.Round(StripRadius(s)));
            int blur = StripBlur(s);
            var shadowBase = grayscale ? GrayscaleColor(InkStrong) : InkStrong;
            var shadowColor = Color.FromArgb(85, PetWindow.BlendColor(shadowBase, barColor, 0.10f));
            var key = (bar.Width, bar.Height, radius, blur, shadowColor.ToArgb());
            if (_bitmap == null || _key != key)
            {
                _bitmap?.Dispose();
                _bitmap = PreRenderedShadow.BuildRounded(bar.Width, bar.Height, radius, blur, shadowColor);
                _key = key;
            }
            int pad = blur * 2;
            g.DrawImageUnscaled(_bitmap, bar.X - pad, bar.Y - pad + (int)Math.Round(4 * s));
        }

        public void Dispose()
        {
            _bitmap?.Dispose();
            _bitmap = null;
        }
    }

    static readonly StripShadow SharedShadow = new();

    static void DrawStrip(Graphics g, float s, Info info, StripShadow shadow = null)
    {
        if (!info.ShowBar) return;
        // 官方底栏是一整块圆角奶油条：计数与右侧按钮共用一个轮廓，不再画成两个分离的小胶囊。
        // 休眠 / 需要更新共用灰度形态与左侧按钮布局。
        bool gray = info.Sleeping || info.UpdateRequired;
        var layout = GetStripLayout(s, gray);
        var counter = layout.Counter;
        var bar = layout.Bar;
        Color rawBarColor = info.BarColor.IsEmpty ? Cream : info.BarColor;
        // 休眠/需要更新时整块底板（背景、计数文字、键盘/菜单图标、阴影、自定义底栏图）一起灰度化；
        // 只有横条正左侧的按钮保留主题色。
        Color barColor = gray ? GrayscaleColor(rawBarColor) : rawBarColor;
        if (shadow == null)
        {
            lock (SharedShadow) SharedShadow.Draw(g, s, bar, barColor, gray);
        }
        else shadow.Draw(g, s, bar, barColor, gray);
        using (var path = Rounded(bar, StripRadius(s)))
        using (var brush = info.BarImage == null ? new SolidBrush(barColor) : WidgetBrush(info.BarImage, counter, bar, barColor, gray))
            g.FillPath(brush, path);

        Color baseTextColor = info.ShowLoggedOut
            ? (info.LoggedOutColor.IsEmpty ? Color.FromArgb(179, 74, 63) : info.LoggedOutColor)
            : (info.BarTextColor.IsEmpty ? InkStrong : info.BarTextColor);
        Color textColor = gray
            ? PetWindow.EnsureBarIconReadable(GrayscaleColor(baseTextColor), barColor)
            : baseTextColor;
        using (var font = new Font("Microsoft YaHei UI", 18f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var brush = new SolidBrush(textColor))
        using (var fmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
        {
            // 计数/时间的字形光学中心比行盒略高，整体微调 1px 与底栏中心对齐。
            var textRect = new RectangleF(counter.X + 11 * s, bar.Y + 1 * s, counter.Width - 11 * s, bar.Height);
            // 需要更新优先显示“需要更新”；其次登录态异常显示“未登录”；否则按开关显示本地时间或点击数字。
            string text = info.UpdateRequired
                ? Localization.T("pet.needsUpdate", "需要更新")
                : info.ShowLoggedOut
                    ? Localization.T("pet.notLoggedIn", "未登录")
                    : info.ShowClock ? (info.ClockText ?? "") : FormatClicks(info.Clicks);
            if (info.BarImage == null) DrawClickCount(g, text, font, brush.Color, textRect, fmt);
        }

        // 键盘图标：描边粗细、可见高度和中心线与右侧菜单图标保持一致。
        var kb = layout.Keyboard;
        // 绘制端再兜底一次：即使调用方仍把原始主题色直接塞进 Info，也不会在浅色底栏上画出不可见图标。
        Color iconColor = PetWindow.EnsureBarIconReadable(
            info.BarAccentColor.IsEmpty ? Ink : info.BarAccentColor, rawBarColor);
        // 键盘关闭时不再用 75% 透明叠加（会把已经贴近阈值的图标重新压到不可读），
        // 改用同色相、已校正对比度的次要图标色。
        Color mutedIconColor = PetWindow.EnsureBarIconReadable(
            info.BarAccentMutedColor.IsEmpty
                ? PetWindow.BlendColor(iconColor, rawBarColor, 0.28f)
                : info.BarAccentMutedColor,
            rawBarColor);
        if (gray)
        {
            iconColor = PetWindow.EnsureBarIconReadable(GrayscaleColor(iconColor), barColor);
            mutedIconColor = PetWindow.EnsureBarIconReadable(GrayscaleColor(mutedIconColor), barColor);
        }
        float iconStroke = Math.Max(1.2f, 2.2f * s);
        using (var pen = new Pen(info.KeyboardOn ? iconColor : mutedIconColor, iconStroke))
        {
            float pad = 3.2f * s;
            float iconH = 10.0f * s;
            var r = new RectangleF(kb.X + pad, kb.Y + (kb.Height - iconH) / 2f, kb.Width - pad * 2, iconH);
            using var p = Rounded(r, 2.6f * s);
            g.DrawPath(pen, p);
            g.DrawLine(pen, r.X + r.Width * 0.34f, r.Y + r.Height / 2f, r.X + r.Width * 0.66f, r.Y + r.Height / 2f);
        }
        // 菜单图标 ≡：比原来短一点，线宽稍加厚，圆头端点让三条横线更有质感。
        var menu = layout.Menu;
        using (var pen = new Pen(iconColor, iconStroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            float cx = menu.X + menu.Width / 2f, cy = menu.Y + menu.Height / 2f;
            float w = menu.Width * 0.34f;
            for (int i = -1; i <= 1; i++)
                g.DrawLine(pen, cx - w, cy + i * 5.0f * s, cx + w, cy + i * 5.0f * s);
        }
    }

    static string FormatClicks(long n) => n.ToString();

    /// <summary>休眠时按钮位于横条正左侧的额外宽度（逻辑像素）；Compose 会把所有原有内容整体右移同样宽度。</summary>
    internal const float SleepingContentPad = 40f;
    internal const float ActivateButtonWidth = 52f;
    const float ActivateButtonGap = 6f;

    internal readonly record struct StripLayout(Rectangle Bar, Rectangle Counter, RectangleF ActivateButton, Rectangle Keyboard, Rectangle Menu);

    /// <summary>底栏逻辑布局（内容坐标）；休眠时激活按钮位于横条正左侧，其他部件位置保持不变。</summary>
    internal static StripLayout GetStripLayout(float scale, bool sleeping)
    {
        var counter = CounterBounds(scale);
        var bar = StripBounds(counter, scale);
        var kb = Scaled(KeyboardRect, scale);
        var menu = Scaled(MenuRect, scale);
        RectangleF button = default;
        if (sleeping)
        {
            float w = ActivateButtonWidth * scale;
            float h = Math.Min(bar.Height - 4f * scale, 28f * scale);
            float x = bar.X - ActivateButtonGap * scale - w;
            float y = bar.Y + (bar.Height - h) / 2f;
            button = new RectangleF(x, y, w, h);
        }
        return new StripLayout(bar, counter, button, kb, menu);
    }

    /// <summary>休眠“激活”按钮配色：跟随主题底栏与主题强调色，文字始终满足可读对比度。</summary>
    internal static (Color Fill, Color Border, Color Text) ActivateButtonColors(Info info)
    {
        var bar = info.BarColor.IsEmpty ? Cream : info.BarColor;
        var accentSeed = info.BarAccentColor.IsEmpty ? Ink : info.BarAccentColor;
        var accent = PetWindow.EnsureBarIconReadable(accentSeed, bar);
        var fill = PetWindow.BlendColor(bar, accent, 0.16f);
        var text = PetWindow.EnsureBarIconReadable(accent, fill);
        return (fill, accent, text);
    }

    internal static Color GrayscaleColor(Color c)
    {
        int v = Math.Clamp((int)Math.Round(c.R * 0.299 + c.G * 0.587 + c.B * 0.114), 0, 255);
        return Color.FromArgb(c.A, v, v, v);
    }

    static void DrawActivateButton(Graphics g, float s, RectangleF rect, Info info)
    {
        var (fill, border, text) = ActivateButtonColors(info);
        float radius = rect.Height / 2f;
        using (var path = Rounded(rect, radius))
        using (var fillBrush = new SolidBrush(fill))
            g.FillPath(fillBrush, path);
        using (var path = Rounded(rect, radius))
        using (var pen = new Pen(border, Math.Max(1.2f, 1.6f * s)))
            g.DrawPath(pen, path);
        using var font = new Font("Microsoft YaHei UI", 14f * s, FontStyle.Bold, GraphicsUnit.Pixel);
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        // 休眠显示“激活”，命中停机规则显示“更新”（点击打开面板的必须更新弹窗）。
        DrawClickCount(g, info.UpdateRequired
            ? Localization.T("pet.update", "更新")
            : Localization.T("pet.activate", "激活"), font, text, rect, fmt);
    }

    /// <summary>
    /// 点击数字用矢量文字路径填充，而不是 DrawString 的 ClearType 子像素渲染。
    /// 底栏最终会缓存到透明位图并可能按 DPI/缩放重采样，路径填充在透明背景上更干净、边缘更平滑。
    /// </summary>
    static void DrawClickCount(Graphics g, string text, Font font, Color color, RectangleF rect, StringFormat format)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            using var path = new GraphicsPath();
            path.AddString(text, font.FontFamily, (int)font.Style, font.Size, rect, format);
            using var brush = new SolidBrush(color);
            using var oldHint = new GraphicsStateScope(g);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.FillPath(brush, path);
        }
        catch
        {
            // 极少数字体/环境不支持 AddString 时保持原行为，不能让 HUD 消失。
            using var brush = new SolidBrush(color);
            g.DrawString(text, font, brush, rect, format);
        }
    }

    /// <summary>临时切换 TextRenderingHint，避免影响同一次 Composer 里的其他文字绘制。</summary>
    readonly struct GraphicsStateScope : IDisposable
    {
        readonly Graphics _graphics;
        readonly TextRenderingHint _oldHint;
        public GraphicsStateScope(Graphics graphics)
        {
            _graphics = graphics;
            _oldHint = graphics.TextRenderingHint;
        }
        public void Dispose() { if (_graphics != null) _graphics.TextRenderingHint = _oldHint; }
    }

    /// <summary>只把角色手部帧重新画在计数条/工具栏范围内，避免整只角色压到 HUD 上。</summary>
    static void DrawHandsOverStrip(Graphics g, float s, Image body, Rectangle cat, bool mirror)
    {
        if (body == null) return;
        var counter = CounterBounds(s);
        var bar = StripBounds(counter, s);
        var state = g.Save();
        try
        {
            using var clip = Rounded(bar, StripRadius(s));
            g.SetClip(clip, CombineMode.Intersect);
            if (mirror) MirrorCharacter(g, cat);
            g.DrawImage(body, cat);
        }
        finally { g.Restore(state); }
    }

    /// <summary>猫右侧两个宝箱锚点：剩余时间气泡 + 进度条，可点击领取。</summary>
    static void DrawChests(Graphics g, float s, Info info)
    {
        if (info.ShowChestLeft) DrawChest(g, s, ChestLeftRect, info.ChestLeftTs, info.NowMs, info.ChestButton, info.ChestCountdown);
        if (info.ShowChestRight) DrawChest(g, s, ChestRightRect, info.ChestRightTs, info.NowMs, info.ChestButton, info.ChestCountdown);
    }

    static void DrawChest(Graphics g, float s, Rectangle rect, long ts, long now, Image buttonArt, Image countdownArt)
    {
        bool has = ts > 0;
        long remain = has ? Math.Max(0, ts - now) : 0;
        bool ready = ChestReady(ts, now);
        double progress = has ? Math.Clamp(1.0 - remain / (double)ChestCycleMs, 0, 1) : 0;
        var box = Scaled(rect, s);

        if (ready)
        {
            // 原版宝箱按钮图（84×60 → 62×44）
            if (buttonArt != null) g.DrawImage(buttonArt, box);
            else
            {
                using var path = Rounded(box, 10 * s);
                using var brush = new SolidBrush(Cream);
                using var pen = new Pen(Color.FromArgb(245, 196, 120, 60), 2f * s);
                g.FillPath(brush, path); g.DrawPath(pen, path);
            }
            return;
        }

        // 原版倒计时气泡图（196×99 → 约 64×36），文本叠在中间
        var bubble = new RectangleF(box.X - 1 * s, box.Y + 4 * s, 64 * s, 36 * s);
        if (countdownArt != null) g.DrawImage(countdownArt, bubble);
        else
        {
            using var path = Rounded(bubble, 9 * s);
            using var brush = new SolidBrush(Cream);
            g.FillPath(brush, path);
        }
        string text = has ? FormatRemain(remain) : "--:--";
        using (var font = new Font("Microsoft YaHei UI", 14f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var brush = new SolidBrush(InkStrong))
        using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(text, font, brush, new RectangleF(bubble.X, bubble.Y + 2 * s, bubble.Width, bubble.Height - 12 * s), fmt);

        var track = new RectangleF(bubble.X + 9 * s, bubble.Bottom - 8 * s, bubble.Width - 18 * s, 3f * s);
        using (var bg = new SolidBrush(Color.FromArgb(60, Border)))
            g.FillRectangle(bg, track);
        if (has)
        {
            using var fill = new SolidBrush(Color.FromArgb(230, 214, 152, 78));
            g.FillRectangle(fill, track.X, track.Y, (float)(track.Width * progress), track.Height);
        }
    }

    static string FormatRemain(long ms)
    {
        long total = (ms + 999) / 1000;
        return $"{total / 60:00}:{total % 60:00}";
    }

    /// <summary>图片还在下载时画一个旋转圆环；网络慢时让用户知道不是卡死。</summary>
    public static void DrawLoading(Graphics g, float s, double phase, float centerX, float centerY)
    {
        float r = Math.Max(9f, 15f * s);
        var box = new RectangleF(centerX * s - r, centerY * s - r, r * 2, r * 2);
        using (var bg = new SolidBrush(Color.FromArgb(220, Cream)))
            g.FillEllipse(bg, box);
        using var pen = new Pen(Color.FromArgb(245, 214, 152, 78), Math.Max(2f, 3.2f * s))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        float start = (float)((phase * 360.0) % 360.0);
        g.DrawArc(pen, box, start, 285f);
    }

    static Rectangle Scaled(Rectangle r, float s) =>
        new((int)Math.Round(r.X * s), (int)Math.Round(r.Y * s), (int)Math.Round(r.Width * s), (int)Math.Round(r.Height * s));

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Max(2, radius * 2);
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>多选拖拽时在主角色/联机角色周围绘制选中框。</summary>
    public static void DrawSelection(Graphics g, RectangleF rect, float s)
    {
        using var path = Rounded(rect, 18 * s);
        using var fill = new SolidBrush(Color.FromArgb(24, 76, 151, 141));
        using var pen = new Pen(Color.FromArgb(220, 76, 151, 141), Math.Max(1.5f, 2f * s));
        g.FillPath(fill, path);
        g.DrawPath(pen, path);
    }

    /// <summary>
    /// 只按角色图片的 alpha 判断鼠标是否真正落在角色本体上。
    /// 表情/键帽气泡画在角色上方，不能参与悬停虚化判定。
    /// </summary>
    public static bool HitTestCat(PetFrames f, int bodyFrame, int headFrame, int x, int y, int accOffsetX = 0, int accOffsetY = 0,
        int accScalePercent = 100, int accRotationDegrees = 0)
    {
        if (f == null || !f.Ready || x < 0 || y < 0 || x >= CatSize || y >= CatSize) return false;
        Image head = headFrame == 2 ? f.Head2 ?? f.Head1 : f.Head1;
        Image body = bodyFrame switch { 2 => f.Body2 ?? f.Body1, 3 => f.Body3 ?? f.Body1, _ => f.Body1 };
        if (HasOpaquePixel(head, x, y)) return true;
        if (HasOpaquePixel(body, x, y)) return true;
        if (f.Accessory == null) return false;

        // 与 DrawCharacter 一致：头饰围绕绘制中心缩放/旋转。命中检测先把点反向变换回原图坐标。
        double scale = Math.Clamp(accScalePercent <= 0 ? 100 : accScalePercent,
            AccessoryTransform.MinScalePercent, AccessoryTransform.MaxScalePercent) / 100.0;
        double angle = Math.Clamp(accRotationDegrees,
            AccessoryTransform.MinRotationDegrees, AccessoryTransform.MaxRotationDegrees) * Math.PI / 180.0;
        double cx = accOffsetX + CatSize / 2.0;
        double cy = accOffsetY + CatSize / 2.0;
        double dx = x - cx;
        double dy = y - cy;
        double cos = Math.Cos(angle);
        double sin = Math.Sin(angle);
        double localX = cx + (dx * cos + dy * sin) / scale - accOffsetX;
        double localY = cy + (-dx * sin + dy * cos) / scale - accOffsetY;
        return HasOpaquePixel(f.Accessory, localX, localY);
    }

    static bool HasOpaquePixel(Image image, int x, int y) => HasOpaquePixel(image, (double)x, (double)y);

    static bool HasOpaquePixel(Image image, double x, double y)
    {
        if (image is not Bitmap bmp || x < 0 || y < 0) return false;
        int px = (int)Math.Round(x * (bmp.Width - 1) / (double)(CatSize - 1));
        int py = (int)Math.Round(y * (bmp.Height - 1) / (double)(CatSize - 1));
        if (px < 0 || py < 0 || px >= bmp.Width || py >= bmp.Height) return false;
        try { return bmp.GetPixel(px, py).A > 8; } catch { return false; }
    }
}
