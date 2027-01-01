// Worker 规则降级测试：node tools/worker-rules-test.mjs
// 不联网：把 docs/_worker.js 作为 ES 模块加载，用内存中的静态 JSON 代替 env.ASSETS。
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '..');
const source = readFileSync(path.join(root, 'docs', '_worker.js'), 'utf8');
const { default: worker } = await import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

let failed = 0;
function check(cond, msg) {
  if (cond) {
    console.log('ok   ' + msg);
  } else {
    failed++;
    console.error('FAIL ' + msg);
  }
}

function assets(staticJson) {
  const text = JSON.stringify(staticJson);
  let hits = 0;
  return {
    get hits() { return hits; },
    async fetch(request) {
      hits++;
      if (new URL(request.url).pathname !== '/compatibility.json') {
        return new Response('other', { status: 200 });
      }
      return new Response(text, { status: 200, headers: { 'content-type': 'application/json', etag: '"x"' } });
    },
  };
}

async function call(userAgent, staticJson, pathname = '/compatibility.json') {
  const headers = userAgent == null ? {} : { 'user-agent': userAgent };
  const request = new Request('https://tappo.example' + pathname + '?v=1', { headers });
  const response = await worker.fetch(request, { ASSETS: assets(staticJson) });
  const body = await response.text();
  let json = null;
  try { json = JSON.parse(body); } catch { /* 非 JSON 原样返回 */ }
  return { status: response.status, body, json, headers: response.headers };
}

const rule = {
  id: 'legacy-before-0.4.8',
  below: '0.4.8',
  updateTo: '0.4.8.2',
  reason: '旧版原因',
  reasonEn: 'legacy reason',
  reasonJa: '旧版の理由',
};
const current = {
  schema: 1,
  status: 'safe',
  message: 'm',
  messageEn: 'mEn',
  messageJa: 'mJa',
  native: { latest: '0.4.8.2', minSafe: '0.4.8' },
  official: { cn: { latest: '1.0.7' } },
  protocol: { testedOfficial: '1.0.7' },
  offlineRules: [rule],
};

// 1. 旧版命中：注入旧版能理解的全局开关、原因和最低安全版本。
const old = await call('WuwatappoNative/0.4.7', current);
check(old.status === 200, '0.4.7 -> 200');
check(old.json?.status === 'unsafe', '0.4.7 -> status unsafe');
check(old.json?.killSwitch?.forceOffline === true, '0.4.7 -> killSwitch.forceOffline true');
check(old.json?.killSwitch?.reason === rule.reason && old.json?.killSwitch?.reasonEn === rule.reasonEn && old.json?.killSwitch?.reasonJa === rule.reasonJa,
  '0.4.7 -> trilingual killSwitch reason from the rule');
check(old.json?.message === rule.reason && old.json?.messageEn === rule.reasonEn && old.json?.messageJa === rule.reasonJa,
  '0.4.7 -> messages overwritten with the rule reason');
check(old.json?.native?.minSafe === '0.4.8.2' && old.json?.native?.latest === '0.4.8.2', '0.4.7 -> native.minSafe = rule.updateTo');
check(old.json?.schema === 1 && old.json?.protocol?.testedOfficial === '1.0.7', '0.4.7 -> other fields preserved');
check(old.headers.get('vary') === 'User-Agent' && (old.headers.get('cache-control') || '').includes('must-revalidate'),
  '0.4.7 -> block headers (vary + must-revalidate)');

// 2. 0.4.8.x 不停机：透传静态 JSON，且响应里没有 killSwitch。
for (const ua of ['WuwatappoNative/0.4.8', 'WuwatappoNative/0.4.8.2', 'WuwatappoNative/v0.4.8.1']) {
  const res = await call(ua, current);
  check(res.json && res.body === JSON.stringify(current), `${ua} -> passthrough body identical to static JSON`);
  check(res.json && !('killSwitch' in res.json) && res.json.status === 'safe', `${ua} -> no killSwitch, status safe`);
}

// 3. 新版客户端自行判定：透传，不改写。
for (const ua of ['WuwatappoNative/0.4.9', 'WuwatappoNative/0.4.9-beta.7', 'WuwatappoNative/1.0.0']) {
  const res = await call(ua, current);
  check(res.json && res.body === JSON.stringify(current) && !('killSwitch' in res.json), `${ua} -> new client passthrough`);
}

// 4. 没有版本号的 UA 保守按最旧版本处理。
const noVersion = await call('WuwatappoNative', current);
check(noVersion.json?.killSwitch?.forceOffline === true, 'version-less UA -> treated as legacy and blocked by a below-rule');
const garbage = await call('WuwatappoNative/abc', current);
check(garbage.json?.killSwitch?.forceOffline === true, 'unparseable version UA -> treated as legacy and blocked');

// 5. 浏览器 / 脚本直接读取静态 JSON；其他路径不拦截。
const browser = await call('Mozilla/5.0 (Windows NT 10.0)', current);
check(browser.json && browser.body === JSON.stringify(current), 'browser UA -> static JSON');
const other = await call('WuwatappoNative/0.4.7', current, '/index.html');
check(other.body === 'other', 'other paths -> served by ASSETS untouched');

// 6. 静态 JSON 尚未迁移：回退 legacyOffline；两者都没有时透传。
const legacyOnly = { schema: 1, status: 'safe', native: {}, legacyOffline: { belowVersion: '0.4.8', reason: 'legacy', reasonEn: 'legacy en', reasonJa: 'legacy ja' } };
const legacyHit = await call('WuwatappoNative/0.4.7', legacyOnly);
check(legacyHit.json?.killSwitch?.forceOffline === true && legacyHit.json?.killSwitch?.reason === 'legacy' && legacyHit.json?.native?.minSafe === '0.4.8',
  'legacyOffline fallback -> 0.4.7 blocked, minSafe = belowVersion');
const legacyPass = await call('WuwatappoNative/0.4.8', legacyOnly);
check(legacyPass.json && !('killSwitch' in legacyPass.json), 'legacyOffline fallback -> 0.4.8 passthrough');
const none = await call('WuwatappoNative/0.4.7', { schema: 1, status: 'safe', native: {} });
check(none.json && !('killSwitch' in none.json) && none.json.status === 'safe', 'no rules -> passthrough even for very old clients');
// 静态内容不是合法 JSON 时透传。
const brokenAssets = { async fetch() { return new Response('{not json', { status: 200 }); } };
const brokenRes = await worker.fetch(new Request('https://tappo.example/compatibility.json', { headers: { 'user-agent': 'WuwatappoNative/0.4.7' } }), { ASSETS: brokenAssets });
check(brokenRes.status === 200 && (await brokenRes.text()) === '{not json', 'invalid static JSON -> passthrough');

// 7. 规则语义与客户端一致：范围、测试版排序、首个命中、无界/非法界忽略。
//    Worker 只代 0.4.9 之前的客户端判定，所以范围用例都落在旧版版本段。
const ranged = {
  schema: 1,
  status: 'safe',
  native: {},
  offlineRules: [
    { id: 'bad-empty', reason: 'never' },
    { id: 'bad-bound', below: 'x.y', reason: 'never' },
    { id: 'range', from: '0.4.5', to: '0.4.6-beta.9', updateTo: '0.4.7', reason: 'range hit', reasonEn: 'range en', reasonJa: 'range ja' },
    { id: 'old', below: '0.4.3-beta.1', updateTo: '0.4.3', reason: 'old hit' },
  ],
};
const expect = [
  ['WuwatappoNative/0.4.2', 'old hit'],
  ['WuwatappoNative/0.4.3-beta.1', null],
  ['WuwatappoNative/0.4.4', null],
  ['WuwatappoNative/0.4.5', 'range hit'],
  ['WuwatappoNative/0.4.6-beta.9', 'range hit'],
  ['WuwatappoNative/0.4.6-beta.10', null],
  ['WuwatappoNative/0.4.7', null],
];
for (const [ua, reason] of expect) {
  const res = await call(ua, ranged);
  check(reason == null ? (!res.json?.killSwitch) : res.json?.killSwitch?.reason === reason, `${ua} -> ${reason == null ? 'passthrough' : reason}`);
}
const first = {
  schema: 1,
  status: 'safe',
  native: {},
  offlineRules: [
    { id: 'first', below: '0.4.8', updateTo: '0.4.8.2', reason: 'first' },
    { id: 'second', below: '0.4.8', updateTo: '9.9.9', reason: 'second' },
  ],
};
const firstRes = await call('WuwatappoNative/0.4.7', first);
check(firstRes.json?.killSwitch?.reason === 'first' && firstRes.json?.native?.minSafe === '0.4.8.2', 'first matching rule wins');

if (failed) {
  console.error(`\n${failed} worker rule check(s) failed.`);
  process.exit(1);
}
console.log('\nPASS: worker degrades offlineRules to the legacy kill switch only for pre-0.4.9 clients.');
