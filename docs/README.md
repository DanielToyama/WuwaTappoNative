# 项目主页

`docs/` 通过 Cloudflare Pages 发布（原 GitHub Pages 地址会 301 跳转到新站），地址：

- 项目主页（含版本状态）：<https://tappo.danieluu.top/>
- 状态 JSON：<https://tappo.danieluu.top/compatibility.json>

## 页面语言

`index.html` 内置中文 / English / 日本語 三种界面：

- 默认固定中文，不按浏览器语言自动切换（避免搜索引擎误判）；右上角可手动切换。
- 手动选择后保存到 `localStorage`，也可以通过 `?lang=zh|en|ja` 指定并分享。
- 页面文案、状态说明、日期格式和页面的 SEO metadata 会随语言切换。
- 翻译文案在 `i18n.js`；修改页面文案时请同步更新三套字典。

## 更新状态

直接编辑 `compatibility.json` 并提交到 `main`，Cloudflare Pages 会自动更新；不需要发布新的 Native 版本。

官方 `official.cn.latest` / `official.global.latest` 由 `.github/workflows/update-compatibility.yml` 每 6 小时从官方更新清单同步一次，用于状态页展示；客户端还会直接读取官方 `latest_host.json`，因此不依赖 Actions 的同步延迟。`native.latest`、`native.minSafe` 和兼容性状态仍由发布流程手动维护。官方清单和人工判断不一致时，可用 `messageLocked` / `minOtaLocked` 固定人工维护的值。

常用字段：

| 字段 | 说明 |
|---|---|
| `status` | `safe` / `warning` / `unsafe` / `maintenance` |
| `message` | 状态页和客户端显示的说明 |
| `messageEn` / `messageJa` | 状态页英文/日文说明；缺失时回退 `message` |
| `messageLocked` | 为 `true` 时，自动同步脚本不覆盖手动维护的 `message` |
| `official.cn.minOtaLocked` / `official.global.minOtaLocked` | 为 `true` 时，自动同步脚本不覆盖该区服的 `minOta` |
| `native.latest` | 当前已发布的最新 Native 版本，每次发版更新 |
| `native.minSafe` | 仍兼容当前官方协议的最低版本；只在兼容基线变化时更新，不随普通修复版提升 |
| `official.cn.latest` | 当前官方国服最新版本 |
| `official.global.latest` | 当前官方国际服最新版本，没有清单时可为 `null` |
| `official.global.inheritCn` | 为 `true` 时页面沿用国服的版本判断，并标注“沿用国服判断（未单独校验）” |
| `protocol.testedOfficial` | 当前协议已验证的官方版本；客户端会将其作为“不低于本地编译基线”的验证基线，维护者可在官方更新后直接提升，无需等待 Native 再发版 |
| `protocol.breaking` | 是否检测到破坏性协议变更 |
| `offlineRules[]` | **按版本的强制停机规则**（0.4.9 起客户端自行判定）。命中即停止联网、桌宠变灰度“需要更新”并弹出不可关闭的更新弹窗。没有全局开关 |
| `offlineRules[].id` | 规则标识，仅用于日志 |
| `offlineRules[].below` / `from` / `to` | 版本范围：`版本 < below`、`版本 >= from`、`版本 <= to`，至少填一个；按数组顺序首个命中；`X.Y.Z-beta.N` 视为低于 `X.Y.Z` |
| `offlineRules[].updateTo` | 更新到此版本即可恢复联网；弹窗会提示 |
| `offlineRules[].reason` / `reasonEn` / `reasonJa` | 三语停机原因，弹窗与状态页按界面语言显示 |

客户端会请求同一份 JSON，并直接读取官方版本清单；拉取失败时保留上次结果，不阻塞本地功能。**普通更新（只是有新版本）不受 `offlineRules` 影响**，仍只在设置页显示更新横幅。

`docs/_worker.js` 是 Cloudflare Pages Advanced Mode Worker：静态 JSON 里没有全局开关，而 0.4.9 之前的旧版客户端只认识全局 `killSwitch.forceOffline`，无法理解版本规则，所以 Worker 对 UA 为 `WuwatappoNative/<版本>` 且版本 < 0.4.9 的请求代为判定 `offlineRules`，命中时才输出旧版能理解的 `status=unsafe` + `killSwitch.forceOffline=true` + 原因；新版客户端（自行判定）、浏览器状态页和其他路径直接透传静态 JSON。新客户端的 UA 带完整显示版本（如 `WuwatappoNative/0.4.9-beta.7`），旧客户端只有三段版本号（如 `WuwatappoNative/0.4.8`）。

当前唯一规则是 `below: 0.4.8`（即 ≤0.4.7 停止联网），与 0.4.8 发版时一致；0.4.8.x 及之后均为可选更新。以后需要按版本强制更新时，只需在 `offlineRules` 追加一条规则（含 `updateTo` 与三语原因）并提交到 `main`，无需发布新客户端。Worker 的判定逻辑可用 `node tools/worker-rules-test.mjs` 离线回归。

发布新版本时更新 `native.latest`；只有协议/服务器兼容基线发生变化时，才提升 `native.minSafe`。普通 bug 修复、界面调整和安装器修改不需要推进最低兼容版本。
