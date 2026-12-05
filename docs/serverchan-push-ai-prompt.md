# ServerChan / Webhook 生命周期推送 · AI 提示词

这个文档给需要自己搭中转服务的用户使用。Native 只向你在设置里填写的 URL 发送生命周期事件，不执行外部脚本，也不需要 TappoHang 的 Cookie。

## Native 发送的事件

| event | action | 触发时机 |
|---|---|---|
| `start` | `offline` | Native 启动、建立官方联机前 |
| `exit` | `online` | Native 正常退出、关机/注销 |
| `chest` | `chest` | 任意一侧宝箱开启成功（手动或自动） |
| `ping` | `ping` | 设置页「发送测试」 |

默认 `POST` JSON：

```json
{
  "event": "start",
  "action": "offline",
  "source": "desktop",
  "client": "WuwaTappoNative",
  "region": "cn",
  "ts": 1764570000000,
  "title": "WuwaTappoNative 已启动",
  "desp": "桌面端已启动（cn），若配置了云挂机可自动让位。"
}
```

开箱事件额外字段：

```json
{
  "event": "chest",
  "action": "chest",
  "id": "nat_1764648000000_a1b2c3d4",
  "place": "left",
  "assetId": 12345,
  "assetName": "role_1512_...",
  "assetType": "character_skin",
  "rarity": "epic",
  "title": "WuwaTappoNative 开箱出金！",
  "desp": "左侧宝箱获得【史诗(金)】..."
}
```

`id` 与排行榜开箱事件 ID 一致，可用于去重；`place` 为 `left`/`right`；`rarity` 为 `common`/`uncommon`/`rare`/`epic`。

直连 ServerChan 官方（`sctapi.ftqq.com` / `sc.ftqq.com`）时，Native 只发送 `rare`/`epic` 开箱，避免普通材料刷屏；其他自定义 Webhook 会全量发送，由服务端自行过滤。

如果 URL 里包含 `{title}` 或 `{desp}`，Native 会改用 `GET`，并把占位符替换成 URL 编码后的文本，用于 Bark 这类 URL 模板服务。

成功响应建议返回 `2xx`；JSON 里可以带 `code: 0`、`ok: true`、`message` 或 `stateText`。

## 提示词 A：Cloudflare Worker 中转

把下面内容复制给 AI，并替换 `<你的 ServerChan SendKey>`：

```text
请帮我写一个 Cloudflare Worker：
1. 接收 POST JSON，字段为 event/action/source/client/region/ts/title/desp；
2. 只处理 event = start / exit / chest / ping，其他返回 400；
3. start/exit 转发到 ServerChan：
   https://sctapi.ftqq.com/<你的 ServerChan SendKey>.send
   使用 POST JSON，title 和 desp 使用请求里的字段；
4. chest 只转发 rarity 为 rare/epic 的事件，title/desp 同样使用请求字段；
5. ping 不转发，直接返回 {"ok":true,"code":0,"message":"pong"}；
6. 不要把请求 URL、SendKey、请求头写进日志；
7. 返回 {"ok":true,"code":0} 或对应错误，整个 Worker 代码要能直接部署。
```

## 提示词 B：本地 Python 服务

```text
请用 Python FastAPI 写一个本地 Webhook 服务：
- POST /hook 接收 Native 的 start/exit/chest/ping JSON；
- 打印事件时只打印 event/action/region/ts，不打印完整请求体里的任何 URL；
- start 调用本地挂机脚本的 offline 命令，exit 调用 online 命令；
- chest 打印 place/assetId/assetName/rarity，可按需要调用播报脚本；
- ping 返回 {"ok":true,"code":0,"message":"pong"}；
- 默认只监听 127.0.0.1:8787；
- 提供 systemd/Windows 计划任务启动说明。
```

## 提示词 C：接入 Bark / 飞书 / Discord

```text
请写一个中转服务，把 Native 的 start/exit/chest 事件转发到 <Bark/飞书/Discord>：
- 保留 event/action/region/ts 语义；
- Bark 用 URL 模板或 POST；
- 飞书/Discord 使用各自机器人 webhook 格式；
- 对 Native 始终返回 {"ok":true,"code":0}；
- 不要记录 Native 的 Webhook URL 或任何密钥。
```

## 安全要求

- Native 保存的 Webhook URL 含私人密钥，不要把它提交到 Git、贴到公开聊天或发到日志。
- 建议使用 HTTPS；本地服务只监听 `127.0.0.1` 或需要的局域网地址。
- 中转服务应校验 `event` 只取 `start`、`exit`、`chest`、`ping`，不要执行请求体里的任意命令。
- 不要把官方登录 token、Cuid、设备号或 Cookie 发给任何中转服务；Native 也不会发送这些字段。

## 以及...??
- 我们的交流群：1130030892
