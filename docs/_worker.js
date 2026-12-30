// Cloudflare Pages Advanced Mode Worker：
// 只对旧版 Native 的 /compatibility.json 请求覆盖强制下线字段，其他请求和浏览器状态页仍读取静态 JSON。
// 旧版客户端（<= 0.4.7）只有全局 killSwitch.forceOffline，无法理解版本阈值，所以由这里按 User-Agent 分流。

const BLOCK_HEADERS = {
  'content-type': 'application/json; charset=utf-8',
  'access-control-allow-origin': '*',
  'cache-control': 'public, max-age=0, must-revalidate',
  'x-content-type-options': 'nosniff',
  'referrer-policy': 'strict-origin-when-cross-origin',
  'vary': 'User-Agent',
};

function parseVersion(raw) {
  const match = String(raw || '').trim().match(/^v?(\d+(?:\.\d+){0,3})/i);
  if (!match) return null;
  return match[1].split('.').map(part => Number(part));
}

function compareVersions(a, b) {
  const length = Math.max(a.length, b.length);
  for (let i = 0; i < length; i++) {
    const av = i < a.length ? a[i] : 0;
    const bv = i < b.length ? b[i] : 0;
    if (av !== bv) return av < bv ? -1 : 1;
  }
  return 0;
}

function parseNativeClient(userAgent) {
  const text = String(userAgent || '');
  const match = text.match(/^\s*WuwatappoNative(?:\/([^\s;]+))?/i);
  if (!match) return null;
  return { version: parseVersion(match[1] || '') };
}

function applyLegacyOffline(data, legacy) {
  const reason = String(legacy.reason || data.killSwitch?.reason || '').trim();
  const reasonEn = String(legacy.reasonEn || legacy.reason || data.messageEn || '').trim();
  const reasonJa = String(legacy.reasonJa || legacy.reason || data.messageJa || '').trim();
  data.status = 'unsafe';
  data.killSwitch = {
    ...(data.killSwitch || {}),
    forceOffline: true,
    reason,
    reasonEn,
    reasonJa,
  };
  if (reason) data.message = reason;
  if (reasonEn) data.messageEn = reasonEn;
  if (reasonJa) data.messageJa = reasonJa;
  const cutoff = String(legacy.belowVersion || '').trim();
  if (cutoff) {
    data.native = { ...(data.native || {}), minSafe: cutoff };
  }
  return data;
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.pathname !== '/compatibility.json') return env.ASSETS.fetch(request);

    const client = parseNativeClient(request.headers.get('User-Agent'));
    // 浏览器状态页、脚本或其他客户端直接返回静态 JSON。
    if (!client) return env.ASSETS.fetch(request);

    const asset = await env.ASSETS.fetch(new Request(new URL('/compatibility.json', url).toString(), {
      method: 'GET',
      headers: { accept: 'application/json' },
    }));
    if (!asset.ok) return asset;

    const text = await asset.text();
    const passthrough = () => {
      const headers = new Headers(asset.headers);
      headers.set('vary', 'User-Agent');
      return new Response(text, {
        status: asset.status,
        statusText: asset.statusText,
        headers,
      });
    };
    let data;
    try {
      data = JSON.parse(text);
    } catch {
      return passthrough();
    }
    const legacy = data && typeof data === 'object' ? data.legacyOffline : null;
    if (!legacy || typeof legacy !== 'object') return passthrough();

    const cutoff = parseVersion(legacy.belowVersion || '0.4.8') || [0, 4, 8];
    // User-Agent 带 WuwatappoNative 前缀但没有版本号时，保守按旧版处理。
    const oldClient = !client.version || compareVersions(client.version, cutoff) < 0;
    if (!oldClient) return passthrough();

    return new Response(JSON.stringify(applyLegacyOffline(data, legacy), null, 2), {
      status: 200,
      headers: BLOCK_HEADERS,
    });
  },
};
