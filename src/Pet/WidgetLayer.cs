using System.Drawing;
using System.Windows.Forms;
using WuwatappoNative.Core;

namespace WuwatappoNative.Pet;

// 仅主桌宠持有。后台只下载和解码，帧交换、绘制和释放都在窗口线程完成。
internal sealed class WidgetLayer : IDisposable
{
    // 本机服务可能比桌宠晚启动或中途重启：失败后先快速重试，恢复后最迟 30 秒重新显示。
    static readonly int[] RetrySeconds = { 1, 2, 4, 8, 16, 30 };
    // 与表情轮盘相同：停留一会儿才展开，移开一会儿才收起，鼠标只是划过时不闪。
    const int ShowDelayMs = 250, CloseDelayMs = 500;

    sealed class Slot(WidgetConfig config) : IDisposable
    {
        internal WidgetConfig Config = config;
        internal Rectangle Bounds;
        internal WidgetManifest Manifest;
        internal WidgetImage Frame;
        internal Uri Uri;
        internal CancellationTokenSource Poll;
        internal bool HasDetail => Frame != null && Manifest?.Views.Detail != null && Config.Trigger != "off";

        internal void Stop()
        {
            Poll?.Cancel();
            Poll?.Dispose();
            Poll = null;
        }

        public void Dispose()
        {
            Stop();
            Frame?.Dispose();
        }
    }

    readonly PetWindow _owner;
    readonly Action _changed;
    WidgetConfig[] _configs;
    WidgetTheme _theme;
    bool _showBar, _visible;
    float _scale;
    List<Slot> _slots = new();
    Slot _active, _hovered;
    readonly System.Windows.Forms.Timer _hoverTimer = new();
    string _trigger;
    CancellationTokenSource _detail;
    Size _detailSize;
    WidgetPopup _popup;
    internal Bitmap Bar { get; private set; }
    internal PetComposer.Overlay[] Overlays { get; private set; }

    internal WidgetLayer(PetWindow owner, Action changed)
    {
        _owner = owner;
        _changed = changed;
        _hoverTimer.Tick += (_, _) => HoverElapsed();
    }

    internal static Rectangle Bounds(WidgetConfig config, float scale)
    {
        if (config.Anchor == "bar") return PetComposer.CounterBounds(scale);
        int width = Math.Max(1, (int)Math.Round(config.Width * scale));
        int height = Math.Max(1, (int)Math.Round(config.Height * scale));
        int x = Math.Min((int)Math.Round(config.X * scale), (int)Math.Round(PetComposer.WindowW * scale) - width);
        int y = Math.Min((int)Math.Round(config.Y * scale), (int)Math.Round(PetComposer.InfoY * scale) - height);
        return new Rectangle(x, y, width, height);
    }

    // 底栏模块的详情图对齐整条底栏，不只是左侧的计数区。
    internal static Rectangle DetailAnchor(WidgetConfig config, float scale) =>
        config.Anchor == "bar" ? PetComposer.StripBounds(Bounds(config, scale), scale) : Bounds(config, scale);

    // 隐藏时只暂停取图，保留最后一张图，重新显示时不闪回原生底栏。
    internal void Sync(WidgetConfig[] configs, WidgetTheme theme, bool showBar, bool visible, bool clickThrough)
    {
        if (clickThrough)
        {
            _hovered = null;
            if (_trigger is "hover" or "click") CloseDetail();
        }

        float scale = _owner.Width / (float)PetComposer.WindowW;
        bool recolor = theme != _theme;
        bool reload = configs != _configs;
        if (!reload && !recolor && scale == _scale && showBar == _showBar && visible == _visible)
        {
            _popup?.Place();
            return;
        }
        if (!visible || !showBar && _active?.Config.Anchor == "bar") CloseDetail();
        if (reload) Reload(configs);
        _theme = theme;
        _scale = scale;
        _showBar = showBar;
        _visible = visible;
        foreach (var slot in _slots)
        {
            var bounds = Bounds(slot.Config, scale);
            bool resize = slot.Frame != null && bounds.Size != slot.Bounds.Size;
            slot.Bounds = bounds;
            if (!visible || slot.Config.Anchor == "bar" && !showBar) slot.Stop();
            else if (slot.Poll == null || resize || recolor || reload)
            {
                slot.Stop();
                slot.Poll = new CancellationTokenSource();
                _ = WatchAsync(slot, slot.Poll.Token, resize: resize);
            }
        }
        if (_active != null)
        {
            if (recolor) OpenDetail(_active, _trigger);
            else if (_detailSize != WidgetPopup.Fit(_active.Manifest.Views.Detail, _owner)) LoadDetail(resize: true);
            else _popup?.Place();
        }
        RefreshFrames();
    }

    // 保存后同一来源的模块沿用旧图，新图返回前不闪回原生底栏。设置改变的模块收起详情。
    void Reload(WidgetConfig[] configs)
    {
        var old = _slots;
        _slots = new List<Slot>(configs.Length);
        foreach (var config in configs)
        {
            if (!config.Enabled || !WidgetClient.Valid(config)) continue;
            var slot = old.Find(s => s.Config.Url == config.Url && s.Config.Anchor == config.Anchor);
            if (slot == null) slot = new Slot(config);
            else
            {
                old.Remove(slot);
                slot.Uri = null; // 下次取图时重新读取清单，桌宠隐藏时保存也一样。
                if (!Same(slot.Config, config))
                {
                    if (_active == slot) CloseDetail();
                    slot.Config = config;
                }
            }
            _slots.Add(slot);
        }
        foreach (var removed in old)
        {
            if (_active == removed) CloseDetail();
            if (_hovered == removed) _hovered = null;
            removed.Dispose();
        }
        _configs = configs;
    }

    static bool Same(WidgetConfig a, WidgetConfig b) => a == b with { Values = a.Values }
        && a.Values.Count == b.Values.Count && a.Values.All(p => b.Values.TryGetValue(p.Key, out var value) && value == p.Value);

    async Task WatchAsync(Slot slot, CancellationToken ct, bool detail = false, bool resize = false)
    {
        var cfg = slot.Config;
        var current = detail ? null : slot.Frame; // 旧图留到新图返回。
        var uri = detail ? null : slot.Uri;
        var manifest = detail || uri != null ? slot.Manifest : null;
        int failures = 0;
        try
        {
            // 滑块连续变化时保留旧图，只为最终尺寸发起请求。
            if (resize) await Task.Delay(160, ct);
            while (!ct.IsCancellationRequested)
            {
                int seconds = cfg.Refresh;
                try
                {
                    manifest ??= await WidgetClient.Shared.ManifestAsync(cfg.Url, ct);
                    ct.ThrowIfCancellationRequested();
                    var view = detail ? manifest.Views.Detail : manifest.Views.Compact;
                    var size = detail ? WidgetPopup.Fit(view, _owner) : slot.Bounds.Size;
                    var next = WidgetClient.ImageUri(cfg, manifest, view, size, _theme);
                    var previous = next == uri && current?.Bitmap.Size == size ? current : null;
                    uri = next;
                    var image = await WidgetClient.Shared.ImageAsync(uri, size, cfg.Opacity, previous, ct);
                    if (ct.IsCancellationRequested)
                    {
                        image?.Dispose();
                        break;
                    }
                    if (image != null)
                    {
                        current?.Dispose();
                        current = image;
                        if (detail)
                        {
                            _popup ??= new WidgetPopup(_owner, cfg);
                            _popup.Display(image.Bitmap);
                        }
                        else
                        {
                            bool reopen = _active == slot && slot.Manifest?.Views.Detail != manifest.Views.Detail;
                            slot.Manifest = manifest;
                            slot.Uri = uri;
                            SetFrame(slot, image);
                            if (reopen && _active == slot) OpenDetail(slot, _trigger);
                        }
                    }
                    failures = 0;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested && WidgetClient.IsSourceError(ex))
                {
                    if (detail) _popup?.Hide();
                    else
                    {
                        slot.Manifest = manifest = null;
                        slot.Uri = null;
                        if (current != null) SetFrame(slot, null);
                    }
                    current?.Dispose();
                    current = null;
                    seconds = RetryBackoff.DelaySeconds(++failures, RetrySeconds);
                }
                await Task.Delay(TimeSpan.FromSeconds(seconds), ct);
            }
        }
        catch (Exception ex) when (ct.IsCancellationRequested && WidgetClient.IsSourceError(ex)) { }
        finally
        {
            if (detail) current?.Dispose();
        }
    }

    void SetFrame(Slot slot, WidgetImage frame)
    {
        slot.Frame = frame;
        if (_active == slot && !slot.HasDetail) CloseDetail();
        if (_hovered == slot && frame == null) _hovered = null;
        RefreshFrames(slot);
    }

    void RefreshFrames(Slot updated = null)
    {
        if (updated?.Config.Anchor != "overlay")
            Bar = _showBar ? _slots.Find(s => s.Config.Anchor == "bar")?.Frame?.Bitmap : null;
        if (updated?.Config.Anchor != "bar")
            Overlays = _slots.Where(s => s.Config.Anchor == "overlay" && s.Frame != null)
                .Select(s => new PetComposer.Overlay(s.Frame.Bitmap, s.Bounds)).ToArray();
        _changed();
    }

    Slot Hit(Point point)
    {
        for (int i = _slots.Count - 1; i >= 0; i--)
        {
            var slot = _slots[i];
            if (slot.Frame == null) continue;
            if (slot.Config.Anchor == "bar")
            {
                // 与原生底栏的计数区点击范围相同。
                if (!_showBar || !PetComposer.CounterRect.Contains(
                    (int)Math.Round(point.X / _scale), (int)Math.Round(point.Y / _scale))) continue;
            }
            else
            {
                var bounds = slot.Bounds;
                if (!bounds.Contains(point)) continue;
                var image = slot.Frame.Bitmap;
                int x = (point.X - bounds.X) * image.Width / bounds.Width;
                int y = (point.Y - bounds.Y) * image.Height / bounds.Height;
                if (image.GetPixel(x, y).A <= 8) continue;
            }
            return slot.HasDetail ? slot : null;
        }
        return null;
    }

    // 返回光标是否停在可展开详情的叠图上；没有光标或被其他窗口挡住时传 null。
    internal bool Hover(Point? point)
    {
        var hit = point is { } p ? Hit(p) : null;
        if (hit != _hovered)
        {
            _hovered = hit;
            _hoverTimer.Stop();
            _hoverTimer.Interval = hit?.Config.Trigger == "hover" ? ShowDelayMs : CloseDelayMs;
            _hoverTimer.Start();
        }
        return hit?.Config.Anchor == "overlay";
    }

    void HoverElapsed()
    {
        _hoverTimer.Stop();
        if (_hovered == _active || _active != null && _trigger != "hover") return;
        if (_hovered?.Config.Trigger == "hover") OpenDetail(_hovered);
        else if (_active != null) CloseDetail();
    }

    // 返回按下的点击型模块的位置。底栏模块与原生底栏一样按下即切换详情；叠图在松开且没有拖动时才切换。
    internal string Press(Point point)
    {
        var hit = Hit(point);
        if (hit?.Config.Trigger != "click")
        {
            DismissDetail();
            return null;
        }
        if (hit.Config.Anchor == "bar") Click(point);
        return hit.Config.Anchor;
    }

    internal void Click(Point point)
    {
        var hit = Hit(point);
        if (hit != _active && hit?.Config.Trigger == "click") OpenDetail(hit);
        else DismissDetail();
    }

    // 悬停打开的详情只在鼠标离开时关闭。
    void DismissDetail()
    {
        if (_trigger != "hover") CloseDetail();
    }

    internal void CycleDetail()
    {
        if (!_visible) return;
        int start = _active == null ? 0 : _slots.IndexOf(_active) + 1;
        for (int i = start; i < _slots.Count; i++)
        {
            if (!_slots[i].HasDetail || _slots[i].Config.Anchor == "bar" && !_showBar) continue;
            OpenDetail(_slots[i], "hotkey");
            return;
        }
        CloseDetail();
    }

    void OpenDetail(Slot slot, string trigger = null)
    {
        CloseDetail();
        _active = slot;
        _trigger = trigger ?? slot.Config.Trigger;
        LoadDetail();
    }

    void LoadDetail(bool resize = false)
    {
        _detail?.Cancel();
        _detail?.Dispose();
        _detail = new CancellationTokenSource();
        _detailSize = WidgetPopup.Fit(_active.Manifest.Views.Detail, _owner);
        _ = WatchAsync(_active, _detail.Token, detail: true, resize: resize);
    }

    internal void CloseDetail()
    {
        _active = null;
        _trigger = null;
        _detail?.Cancel();
        _detail?.Dispose();
        _detail = null;
        _popup?.Dispose();
        _popup = null;
    }

    public void Dispose()
    {
        _hoverTimer.Dispose();
        CloseDetail();
        foreach (var slot in _slots) slot.Dispose();
    }
}

// 独立的只读详情使用 owned window，随主角移动，不激活也不拦截桌面点击。
internal sealed class WidgetPopup : Form
{
    readonly PetWindow _pet;
    readonly WidgetConfig _config;

    internal WidgetPopup(PetWindow pet, WidgetConfig config)
    {
        _pet = pet;
        _config = config;
        _pet.GeometryChanged += Place;
        Owner = pet;
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x080800A0; // WS_EX_NOACTIVATE | LAYERED | TOOLWINDOW | TRANSPARENT
            // owned window 只保证在主角上方，不会自动进入置顶层。基类构造时也会读取，此时还没有 Owner。
            if (Owner != null && PetWindow.HasTopMostStyle(Owner.Handle)) cp.ExStyle |= 0x00000008;
            return cp;
        }
    }

    // 与键盘窗口一样随主角缩放。
    internal static Size Fit(WidgetView view, PetWindow pet)
    {
        var area = Screen.FromControl(pet).WorkingArea;
        float scale = Math.Min(pet.Width / (float)PetComposer.WindowW, Math.Min(area.Width / (float)view.Width, area.Height / (float)view.Height));
        return new Size(Math.Max(1, (int)Math.Round(view.Width * scale)), Math.Max(1, (int)Math.Round(view.Height * scale)));
    }

    // 与所属模块居中对齐，放在桌宠上方或下方较近的一侧；放不下时换到空间较大的一侧。
    internal static Point Position(Rectangle area, Rectangle anchor, Rectangle occupied, Size size, int gap)
    {
        occupied = Rectangle.Union(occupied, anchor);
        int above = occupied.Top - area.Top, below = area.Bottom - occupied.Bottom;
        bool down = occupied.Bottom - anchor.Bottom <= anchor.Top - occupied.Top;
        if ((down ? below : above) < size.Height + gap) down = below >= above;
        int x = anchor.Left + (anchor.Width - size.Width) / 2;
        int y = down ? occupied.Bottom + gap : occupied.Top - gap - size.Height;
        return new Point(Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - size.Width)),
            Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - size.Height)));
    }

    internal void Place()
    {
        float scale = _pet.Width / (float)PetComposer.WindowW;
        var anchor = WidgetLayer.DetailAnchor(_config, scale);
        anchor.Offset(_pet.Location);
        Location = Position(Screen.FromControl(_pet).WorkingArea, anchor, _pet.OccupiedBounds(), Size, (int)(4 * scale));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _pet.GeometryChanged -= Place;
        base.Dispose(disposing);
    }

    internal void Display(Bitmap image)
    {
        Size = image.Size;
        Place();
        Layered.Apply(this, image);
        if (!Visible) Show();
    }
}
