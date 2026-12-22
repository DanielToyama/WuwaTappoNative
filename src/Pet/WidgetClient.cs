using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using WuwatappoNative.Core;

namespace WuwatappoNative.Pet;

internal sealed record WidgetView(string Src, string Anchor, int? X, int? Y, string Trigger,
    int Width = PetComposer.CounterW, int Height = PetComposer.CounterH);
internal sealed record WidgetViews(WidgetView Compact, WidgetView Detail);
internal sealed record WidgetManifest(int Version, string Name, string Description, int Refresh,
    WidgetViews Views, WidgetField[] Settings);

internal sealed record WidgetField(string Key, string Label, string Type, JsonElement Default,
    int? Min, int? Max, string[] Options)
{
    internal bool Valid => (Type switch
    {
        "boolean" => Default.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "range" => Default.ValueKind == JsonValueKind.Number,
        "select" or "color" => Default.ValueKind == JsonValueKind.String,
        _ => false
    }) && Accepts(Initial);

    bool Accepts(string value) => Type switch
    {
        "boolean" => value is "true" or "false",
        "range" => int.TryParse(value, out int n) && n >= Min && n <= Max,
        "select" => Options?.Contains(value) == true,
        "color" => value != null && Regex.IsMatch(value, @"^#[0-9a-fA-F]{6}\z"),
        _ => false
    };

    string Initial => Default.ValueKind == JsonValueKind.String ? Default.GetString() : Default.GetRawText();

    internal string Resolve(WidgetConfig config)
    {
        string value = config.Values.GetValueOrDefault(Key);
        return Accepts(value) ? value : Initial;
    }
}

internal readonly record struct WidgetTheme(Color Background, Color Text, Color Accent);
internal sealed class WidgetImage(Bitmap bitmap, EntityTagHeaderValue tag, byte[] hash) : IDisposable
{
    internal readonly Bitmap Bitmap = bitmap;
    internal readonly byte[] Hash = hash;
    internal EntityTagHeaderValue ETag = tag;
    public void Dispose() => Bitmap.Dispose();
}

internal sealed class WidgetClient : IDisposable
{
    const int MaxImageSide = 2048; // 解码后单张不超过 16 MB
    const int HeadTop = 160; // 叠图未指定位置时放在头顶，多数角色的头顶在此线以下
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict
    };
    internal static WidgetClient Shared { get; } = new();
    readonly HttpClient _http;

    internal WidgetClient(HttpMessageHandler handler = null)
    {
        _http = new HttpClient(handler ?? new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false
        })
        {
            Timeout = TimeSpan.FromSeconds(10),
            MaxResponseContentBufferSize = ThemeBackgroundStore.MaxSourceBytes
        };
    }

    internal static Uri Local(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "http" && u.IsLoopback ? u : null;

    static bool Fits(int x, int y, int width, int height) =>
        width is > 0 and <= PetComposer.WindowW && height is > 0 and <= PetComposer.InfoY
        && x >= 0 && x <= PetComposer.WindowW - width && y >= 0 && y <= PetComposer.InfoY - height;

    internal static bool Valid(WidgetConfig c) => Local(c.Url) != null && !string.IsNullOrWhiteSpace(c.Name)
        && c.Anchor is "bar" or "overlay" && c.Trigger is "hover" or "click" or "off"
        && Fits(c.X, c.Y, c.Width, c.Height) && c.Refresh >= 1 && c.Opacity is >= 10 and <= 100 && c.Values != null;

    internal static WidgetConfig[] Parse(JsonNode items)
    {
        var list = items?.Deserialize<WidgetConfig[]>(Json);
        if (list == null || list.Any(w => w == null || !Valid(w))
            || list.Count(w => w.Enabled && w.Anchor == "bar") > 1)
            throw new InvalidDataException(Localization.T("widgets.config", "显示模块配置无效，底栏只能启用一个模块"));
        return list;
    }

    internal static bool IsSourceError(Exception e) => e is HttpRequestException or IOException or InvalidDataException
        or JsonException or OperationCanceledException or ArgumentException or OutOfMemoryException
        or System.Runtime.InteropServices.ExternalException;

    static Uri Source(Uri origin, WidgetView view)
    {
        if (string.IsNullOrWhiteSpace(view?.Src) || !Uri.TryCreate(origin, view.Src, out var uri)
            || uri.GetLeftPart(UriPartial.Authority) != origin.GetLeftPart(UriPartial.Authority))
            throw new InvalidDataException(Localization.T("widgets.source", "图片须使用同一本机服务的路径"));
        return uri;
    }

    async Task<HttpResponseMessage> GetAsync(Uri uri, EntityTagHeaderValue tag, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (tag != null) request.Headers.IfNoneMatch.Add(tag);
        var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.OK || tag != null && response.StatusCode == HttpStatusCode.NotModified) return response;
        using (response)
            throw new HttpRequestException(Localization.F("widgets.http", "模块服务返回 HTTP {0}", (int)response.StatusCode),
                null, response.StatusCode);
    }

    internal async Task<WidgetManifest> ManifestAsync(string url, CancellationToken ct)
    {
        var origin = Local(url) ?? throw new InvalidDataException(Localization.T("widgets.address", "请输入 http://127.0.0.1 开头的本机地址"));
        using var response = await GetAsync(origin, null, ct).ConfigureAwait(false);
        using var json = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        WidgetManifest m;
        try { m = JsonSerializer.Deserialize<WidgetManifest>(json, Json); }
        catch (JsonException ex) { throw new InvalidDataException(Localization.T("widgets.manifest", "显示模块清单无效"), ex); }
        var c = m?.Views?.Compact;
        var d = m?.Views?.Detail;
        if (c != null) c = c with
        {
            X = c.X ?? Math.Max(0, KeyboardWindow.AlignedLeftForPet(0, PetComposer.WindowW, c.Width)),
            Y = c.Y ?? Math.Max(0, HeadTop - c.Height)
        };
        if (m?.Version != 1 || string.IsNullOrWhiteSpace(m.Name) || c == null
            || m.Refresh < 1 || c.Anchor is not ("bar" or "overlay")
            || !Fits(c.X.Value, c.Y.Value, c.Width, c.Height)
            || d != null && (d.Width < 1 || d.Height < 1 || d.Trigger is not ("hover" or "click")))
            throw new InvalidDataException(Localization.T("widgets.manifest", "显示模块清单无效"));
        Source(origin, c);
        if (d != null) Source(origin, d);
        var fields = m.Settings ?? Array.Empty<WidgetField>();
        var keys = new HashSet<string>();
        if (fields.Any(f => f == null || !Regex.IsMatch(f.Key ?? "", @"^[a-zA-Z][a-zA-Z0-9_]*\z")
            || !keys.Add(f.Key) || string.IsNullOrWhiteSpace(f.Label) || !f.Valid))
            throw new InvalidDataException(Localization.T("widgets.fields", "模块设置声明无效"));
        return m with { Views = m.Views with { Compact = c }, Settings = fields };
    }

    static string PreviewError(Exception ex) => ex switch
    {
        InvalidDataException or HttpRequestException { StatusCode: not null } => ex.Message,
        OperationCanceledException => Localization.T("widgets.timeout", "显示模块 10 秒内没有响应"),
        HttpRequestException { HttpRequestError: not HttpRequestError.ConfigurationLimitExceeded } or IOException =>
            Localization.T("widgets.unavailable", "无法连接显示模块，请检查本机服务和地址"),
        _ => PngError
    };

    static string PngError => Localization.T("widgets.png", "请提供不超过 2048 × 2048、20 MB 的 PNG 图片");

    internal async Task<object> PreviewAsync(string url, WidgetConfig draft, WidgetTheme theme)
    {
        WidgetManifest manifest;
        try { manifest = await ManifestAsync(url, CancellationToken.None).ConfigureAwait(false); }
        catch (Exception ex) when (IsSourceError(ex)) { throw new InvalidDataException(PreviewError(ex), ex); }
        var view = manifest.Views.Compact;
        var config = draft != null && Valid(draft) && draft.Url == url ? draft : new WidgetConfig
        {
            Url = url, Name = manifest.Name, Enabled = draft?.Enabled ?? true, Anchor = view.Anchor,
            X = view.X.Value, Y = view.Y.Value, Width = view.Width, Height = view.Height,
            Refresh = manifest.Refresh, Trigger = manifest.Views.Detail?.Trigger ?? "off"
        };
        config = config with { Values = manifest.Settings.ToDictionary(f => f.Key, f => f.Resolve(config)) };
        var size = config.Anchor == "bar" ? PetComposer.CounterRect.Size : new Size(config.Width, config.Height);
        var uri = ImageUri(config, manifest, view, size, theme);
        string png = null, error = null;
        try
        {
            using var image = await ImageAsync(uri, size, config.Opacity, null, CancellationToken.None).ConfigureAwait(false);
            using var stream = new MemoryStream();
            image.Bitmap.Save(stream, ImageFormat.Png);
            png = Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length);
        }
        catch (Exception ex) when (IsSourceError(ex)) { error = PreviewError(ex); }
        return new
        {
            manifest = JsonSerializer.SerializeToNode(manifest, Json),
            config = JsonSerializer.SerializeToNode(config, Json),
            bounds = new { width = PetComposer.WindowW, height = PetComposer.InfoY },
            background = ColorTranslator.ToHtml(Color.FromArgb(theme.Background.ToArgb())),
            png,
            error
        };
    }

    internal static Uri ImageUri(WidgetConfig cfg, WidgetManifest manifest, WidgetView view,
        Size size, WidgetTheme theme)
    {
        var src = Source(Local(cfg.Url), view);
        int longest = Math.Max(size.Width, size.Height);
        if (longest > MaxImageSide)
        {
            double scale = MaxImageSide / (double)longest;
            size = new Size(Math.Max(1, (int)Math.Round(size.Width * scale)), Math.Max(1, (int)Math.Round(size.Height * scale)));
        }
        var uri = new StringBuilder(src.GetLeftPart(UriPartial.Query));
        uri.Append(src.Query.Length == 0 ? '?' : '&');
        uri.Append($"width={size.Width}&height={size.Height}&bg={theme.Background.ToArgb() & 0xffffff:x6}");
        uri.Append($"&fg={theme.Text.ToArgb() & 0xffffff:x6}&accent={theme.Accent.ToArgb() & 0xffffff:x6}");
        foreach (var field in manifest.Settings)
            uri.Append("&setting.").Append(field.Key).Append('=').Append(Uri.EscapeDataString(field.Resolve(cfg)));
        return new Uri(uri.ToString());
    }

    internal async Task<WidgetImage> ImageAsync(Uri uri, Size size, int opacity, WidgetImage previous, CancellationToken ct)
    {
        using var response = await GetAsync(uri, previous?.ETag, ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotModified) return null;
        // 响应已整个缓冲，直接读取，不再复制。
        using var png = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var hash = SHA256.HashData(png);
        if (previous != null && hash.AsSpan().SequenceEqual(previous.Hash))
        {
            previous.ETag = response.Headers.ETag;
            return null;
        }
        var bitmap = await Task.Run(() => Decode(png, size, opacity), ct).ConfigureAwait(false);
        return new WidgetImage(bitmap, response.Headers.ETag, hash);
    }

    // 只读文件头检查尺寸，像素在绘制时才解码。
    static Bitmap Decode(Stream png, Size size, int opacity)
    {
        png.Position = 0;
        using var image = Image.FromStream(png, useEmbeddedColorManagement: false, validateImageData: false);
        if (!image.RawFormat.Equals(ImageFormat.Png) || image.Width > MaxImageSide || image.Height > MaxImageSide)
            throw new InvalidDataException(PngError);
        var result = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        try
        {
            using var g = Graphics.FromImage(result);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using var attr = new ImageAttributes();
            attr.SetWrapMode(WrapMode.TileFlipXY); // 缩放时边缘不混入透明像素
            if (opacity < 100) attr.SetColorMatrix(new ColorMatrix { Matrix33 = opacity / 100f });
            g.DrawImage(image, new Rectangle(Point.Empty, size), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attr);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    public void Dispose() => _http.Dispose();
}
