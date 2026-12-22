# 自定义显示模块

在主桌宠的底栏或角色上显示时间、天气等内容。

内容由你运行的本机 HTTP 服务提供，可以[让 AI 编写](#让-ai-编写)，也可以用任何语言和框架[自己编写](#自己编写)。

## 让 AI 编写

把本文全文和以下提示词一起发给 AI，并替换 `<>` 中的内容，例如：

- 底栏显示上海气温，悬停时查看未来三天天气
- 角色旁边放一个番茄钟，用进度环显示剩余时间

```text
请按照「自定义显示模块」文档编写一个桌宠模块。

我想要：<显示什么、放在哪里、喜欢的样式，以及悬停时的反应>

选用最适合的语言和实现方式。
模块会常驻运行，CPU 和内存占用要低。
缺少只有我才知道的信息时先问我，其余由你决定。
模块在 Windows 上运行，监听 127.0.0.1:8766。
完成后说明如何安装依赖、启动服务和设置开机自动启动，并给出以 http://127.0.0.1:8766 开头的清单地址。
```

编写第二个模块时，把 8766 换成其他端口。

## 添加到桌宠

1. 启动模块服务，使用期间保持运行。
2. 在桌宠的「设置」中展开「桌宠与窗口」，找到「自定义显示模块」，依次点击「管理」和「添加显示模块」。
3. 输入清单地址，点击「预览」，再点击「保存」。

- 在「管理」中可以修改、停用或删除模块。
- 在「输入与录制」的「快捷键」中绑定「切换显示模块详情」，可用键盘依次查看各模块的详情，「展开详情」为「关闭」的模块除外。
- 模块只显示在主桌宠上，不出现在 OBS 采集窗口中。
- 底栏同时只能启用一个模块，底栏显示「未登录」或已隐藏时不会显示底栏模块。
- 服务停止后恢复原来的计数或时钟，重新启动后自动显示。

## 自己编写

服务需要响应两种 GET 请求：

- 清单地址返回 JSON
- 图片地址返回 PNG

图片不需要变化时，用静态文件服务提供这两个文件即可。

### 示例

以下是免安装的最小示范，只用来说明接口，实际模块不必使用 PowerShell。

把以下代码粘贴到 Windows 自带的 PowerShell 窗口并回车，再添加 `http://127.0.0.1:8765/widget`，底栏会显示时钟。

```powershell
Add-Type -AssemblyName System.Drawing
$manifest = '{ "version": 1, "name": "Clock", "refresh": 10, "views": { "compact": { "src": "/clock.png", "anchor": "bar" } } }'
$server = [Net.HttpListener]::new()
$server.Prefixes.Add('http://127.0.0.1:8765/')
$server.Start()
while ($true) {
    $context = $server.GetContext()
    if ($context.Request.Url.AbsolutePath -eq '/widget') {
        $body = [Text.Encoding]::UTF8.GetBytes($manifest)
    } else {
        $q = $context.Request.QueryString
        $image = [Drawing.Bitmap]::new([int]$q['width'], [int]$q['height'])
        $g = [Drawing.Graphics]::FromImage($image)
        $g.TextRenderingHint = 'AntiAlias'
        $font = [Drawing.Font]::new('Segoe UI', $image.Height * 0.6, 'Bold', 'Pixel')
        $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#' + $q['fg']))
        $g.DrawString((Get-Date -Format 'HH:mm'), $font, $brush, $image.Height * 0.3, $image.Height * 0.1)
        $png = [IO.MemoryStream]::new()
        $image.Save($png, [Drawing.Imaging.ImageFormat]::Png)
        $body = $png.ToArray()
        $g, $image, $font, $brush | ForEach-Object Dispose
    }
    $context.Response.OutputStream.Write($body, 0, $body.Length)
    $context.Response.Close()
}
```

关闭 PowerShell 窗口即停止。

### 清单

```json
{
  "version": 1,
  "name": "我的模块",
  "refresh": 60,
  "views": {
    "compact": { "src": "/image.png", "anchor": "bar" }
  }
}
```

| 字段 | 说明 |
| --- | --- |
| `version` | 固定为 `1` |
| `name` | 模块名称 |
| `refresh` | 取图间隔，单位为秒 |
| `views.compact.src` | 主图路径，相对于清单地址 |
| `views.compact.anchor` | `bar` 替换底栏计数区，`overlay` 叠在角色上 |
| `views.compact.width`、`height` | 叠图尺寸，单位为 100% 缩放时的像素，省略时为 136 × 32 |
| `views.compact.x`、`y` | 叠图位置，从桌宠窗口左上角算起，省略时在头顶并与底栏居中对齐 |
| `description` | 可选，编辑模块时显示的简介 |

- 底栏计数区为 136 × 32，自带背景，左端为圆角。
- 叠图须在 272 × 299 的范围内，默认角色约占 x 60–190、y 165–299。
- 叠图不影响桌宠的排列和贴边，超出角色和底栏的部分可能盖住伙伴或超出屏幕。
- `refresh`、`anchor`、尺寸、位置和详情图的 `trigger` 是添加模块时的初始值，之后以用户保存的为准。
- 清单的其他改动在「管理」中编辑该模块，重新预览并保存后生效。

### 取图参数

桌宠取图时会在地址后附加以下参数：

| 参数 | 说明 |
| --- | --- |
| `width`、`height` | 需要的图片尺寸，已计入缩放 |
| `bg`、`fg`、`accent` | 主桌宠底栏的背景色、文字色和图标色，为不带 `#` 的六位十六进制值 |

每次请求须在 10 秒内返回，需要联网的数据先在后台更新。

### 详情图

在 `views` 中加入 `detail`，`trigger` 为 `hover`（悬停展开）或 `click`（点击展开）：

```json
"detail": { "src": "/detail.png", "width": 202, "height": 80, "trigger": "hover" }
```

- `width`、`height` 的单位为 100% 缩放时的像素，省略时为 136 × 32，宽 202 时与整条底栏同宽。
- 详情图在桌宠上方或下方展开，与底栏或叠图居中对齐，不遮挡角色和键盘。
- 屏幕上下都放不下时，会遮挡部分角色。
- 详情图显示在透明窗口中，需自行绘制背景。
- 详情展开时才会取图，展开期间按 `refresh` 更新。
- 参数与主图相同。
- 添加模块后才加入详情图的，编辑时把「展开详情」改为「悬停」或「点击」。
- 鼠标停在可展开详情的叠图上时，不会出现表情轮盘，角色也不会变淡。
- 叠图的透明部分不响应鼠标，需要整块区域都能悬停或点击时，先铺一层背景色。

### 用户设置

在清单中加入 `settings`，编辑模块时会显示对应的控件。

`type` 只有以下四种，`default` 必填：

```json
"settings": [
  { "key": "ring", "label": "显示进度环", "type": "boolean", "default": true },
  { "key": "weight", "label": "线宽", "type": "range", "min": 1, "max": 5, "default": 3 },
  { "key": "clock", "label": "时间格式", "type": "select", "options": ["24h", "12h"], "default": "24h" },
  { "key": "color", "label": "进度颜色", "type": "color", "default": "#db8047" }
]
```

用户选择的值以 `setting.<key>` 附加到取图地址，例如 `setting.ring=true`、`setting.color=%23db8047`。

### 跳过未变化的图片

图片响应带有 `ETag`（值须加双引号，如 `"v1"`）时，桌宠下次取图会附上 `If-None-Match`。

图片没有变化就返回 `304 Not Modified`，不必重新绘制。

## 限制

| 项目 | 限制 |
| --- | --- |
| 地址 | `http://` 开头的本机地址，不跟随重定向 |
| 图片文件 | PNG，宽高各不超过 2048 像素，文件不超过 20 MB |
| `refresh` | 不小于 1 的整数 |
| `range` | `min`、`max` 和 `default` 为整数，`default` 在两者范围内 |
| `color` | `default` 为 `#` 加六位十六进制值 |
| `options` | 须包含 `default` |
| `key` | 以英文字母开头，只含英文字母、数字和下划线，不能重复 |

取图失败时隐藏对应的图片并自动重试。
