// Cloudflare Pages Advanced Mode Worker：
// 静态 compatibility.json 只保留按版本的 offlineRules，不再有全局 killSwitch。
// 0.4.9 之前的旧版客户端看不懂规则，只会执行全局 killSwitch.forceOffline / status=unsafe，
// 所以这里对旧版 User-Agent 代为判定 offlineRules，命中时“退回”输出旧版能理解的全局开关。
// 新版客户端（自行读取规则）、浏览器状态页和其他路径直接透传静态 JSON。

const BLOCK_HEADERS = {
  'content-type': 'application/json; charset=utf-8',
  'access-control-allow-origin': '*',
  'cache-control': 'public, max-age=0, must-revalidate',
  'x-content-type-options': 'nosniff',
  'referrer-policy': 'strict-origin-when-cross-origin',
  'vary': 'User-Agent',
};

// 第一个会自行读取 offlineRules 的 Native 版本；低于它的客户端由这里代为判定。
const RULES_NATIVE_MIN = [0, 4, 9];

/** 解析 0.4.8 / v0.4.8.1 / 0.4.9-beta.7；测试版按 X.Y.Z-beta.N 处理。 */
function parseVersion(raw) {
  const match = String(raw || '').trim().match(/^v?(\d+(?:\.\d+){0,3})(?:-beta\.(\d+))?/i);
  if (!match) return null;
  return { nums: match[1].split('.').map(part => Number(part)), beta: match[2] ? Number(match[2]) : null };
}

/** 只比较数字部分：0.4.9-beta.7 与 0.4.9 视为同一基线。 */
function compareBase(a, b) {
  const length = Math.max(a.length, b.length);
  for (let i = 0; i < length; i++) {
    const av = i < a.length ? a[i] : 0;
    const bv = i < b.length ? b[i] : 0;
    if (av !== bv) return av < bv ? -1 : 1;
  }
  return 0;
}

/** 与客户端 UpdateVersion 一致：同一基线的正式版高于测试版，测试版之间按序号比较。 */
function compareVersions(a, b) {
  const byBase = compareBase(a.nums, b.nums);
  if (byBase !== 0) return byBase;
  if (a.beta === b.beta) return 0;
  if (a.beta == null) return 1;
  if (b.beta == null) return -1;
  return a.beta < b.beta ? -1 : 1;
}

function parseNativeClient(userAgent) {
  const text = String(userAgent || '');
  const match = text.match(/^\s*WuwatappoNative(?:\/([^\s;]+))?/i);
  if (!match) return null;
  return { version: parseVersion(match[1] || '') };
}

/** 读取 offlineRules；静态 JSON 尚未迁移时沿用旧字段 legacyOffline（仅作部署顺序保险）。 */
function readRules(data) {
  if (data && typeof data === 'object' && Array.isArray(data.offlineRules)) return data.offlineRules;
  const legacy = data && typeof data === 'object' ? data.legacyOffline : null;
  if (!legacy || typeof legacy !== 'object') return [];
  return [{
    below: legacy.belowVersion,
    reason: legacy.reason,
    reasonEn: legacy.reasonEn,
    reasonJa: legacy.reasonJa,
  }];
}

/** 规则至少要有一个界；from ≤ v ≤ to 且 v < below；某个界解析失败时整条规则忽略。按顺序首个命中。 */
function matchRule(rules, version) {
  if (!version) return null;
  for (const rule of rules) {
    if (!rule || typeof rule !== 'object') continue;
    const bounds = { from: rule.from, to: rule.to, below: rule.below };
    const parsed = {};
    let hasBound = false;
    let valid = true;
    for (const key of Object.keys(bounds)) {
      const raw = String(bounds[key] ?? '').trim();
      if (!raw) continue;
      const value = parseVersion(raw);
      if (!value) {
        valid = false;
        break;
      }
      parsed[key] = value;
      hasBound = true;
    }
    if (!valid || !hasBound) continue;
    if (parsed.from && compareVersions(version, parsed.from) < 0) continue;
    if (parsed.to && compareVersions(version, parsed.to) > 0) continue;
    if (parsed.below && compareVersions(version, parsed.below) >= 0) continue;
    return rule;
  }
  return null;
}

function applyLegacyOffline(data, rule) {
  const reason = String(rule.reason || '').trim();
  const reasonEn = String(rule.reasonEn || rule.reason || '').trim();
  const reasonJa = String(rule.reasonJa || rule.reason || '').trim();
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
  const minSafe = String(rule.updateTo || rule.below || '').trim();
  if (minSafe) {
    data.native = { ...(data.native || {}), minSafe };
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
    // 新版客户端自行读取 offlineRules 判定，这里不再改写。
    if (client.version && compareBase(client.version.nums, RULES_NATIVE_MIN) >= 0) return env.ASSETS.fetch(request);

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
    // User-Agent 带 WuwatappoNative 前缀但没有版本号时，保守按最旧版本处理。
    const rule = matchRule(readRules(data), client.version || { nums: [0], beta: null });
    if (!rule) return passthrough();

    return new Response(JSON.stringify(applyLegacyOffline(data, rule), null, 2), {
      status: 200,
      headers: BLOCK_HEADERS,
    });
  },
};
