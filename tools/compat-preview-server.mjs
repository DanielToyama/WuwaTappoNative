// 本地兼容性状态服务（仅测试用，不联网、只监听 127.0.0.1）：
//   node tools/compat-preview-server.mjs [--port 39117] [--force <版本>] [--update-to <版本>]
// 配合 WuwatappoNative.exe --compat-url=http://127.0.0.1:39117/compatibility.json 使用，
// 不改线上 compatibility.json 就能在真实客户端里验证“必须更新”形态。
//
//   不带 --force            返回没有停机规则的正常状态（普通更新照旧，只在设置页提示）
//   --force 0.4.9-beta.8    生成一条命中该版本（及更低版本）的规则，客户端进入“必须更新”
//   --update-to 0.4.9.1     弹窗里提示要更新到的版本（默认取 native.latest）
import http from 'node:http';
import readline from 'node:readline';

const args = process.argv.slice(2);
const read = (name, fallback) => {
  const i = args.indexOf(name);
  return i >= 0 && args[i + 1] != null ? args[i + 1] : fallback;
};
const port = Number(read('--port', '39117'));
const forceVersion = read('--force', '').trim();
const latest = read('--update-to', '0.4.8.2').trim();

const base = {
  schema: 1,
  updatedAt: new Date().toISOString(),
  status: 'safe',
  message: '本地测试状态：没有停机规则。普通更新照常只在设置页提示。',
  messageEn: 'Local test status: no offline rule. Normal updates stay in the settings banner.',
  messageJa: 'ローカルテスト状態：停止ルールはありません。通常の更新は設定ページにのみ表示されます。',
  native: { latest, minSafe: '0.4.8' },
  official: {
    cn: { latest: '1.0.7', minOta: '1.0.7' },
    global: { latest: '1.0.7', minOta: '1.0.7', inheritCn: false },
  },
  protocol: { testedOfficial: '1.0.7', generation: 1, breaking: false },
  offlineRules: [],
};

let forced = false;
function payload() {
  const data = JSON.parse(JSON.stringify(base));
  data.updatedAt = new Date().toISOString();
  data.offlineRules = forced && forceVersion
    ? [{
        id: 'preview-force',
        from: '0.0.1',
        to: forceVersion,
        updateTo: latest,
        reason: `【本地测试】当前版本 ${forceVersion} 及更低版本被要求更新到 ${latest} 或更高版本后才能联网。这是一条测试规则，来自 compat-preview-server。`,
        reasonEn: `[Local test] Version ${forceVersion} and earlier must update to ${latest} or later before going online. This is a test rule from compat-preview-server.`,
        reasonJa: `【ローカルテスト】バージョン ${forceVersion} 以前は ${latest} 以降に更新するまでオンライン停止です。compat-preview-server のテストルールです。`,
      }]
    : [];
  return data;
}

if (forceVersion) forced = true;

const server = http.createServer((req, res) => {
  const url = new URL(req.url, 'http://127.0.0.1');
  if (url.pathname !== '/compatibility.json') {
    res.writeHead(404, { 'content-type': 'text/plain; charset=utf-8' });
    res.end('not found');
    return;
  }
  const body = JSON.stringify(payload(), null, 2);
  res.writeHead(200, {
    'content-type': 'application/json; charset=utf-8',
    'cache-control': 'no-store',
    'access-control-allow-origin': '*',
  });
  res.end(body);
  const ua = String(req.headers['user-agent'] || '(no ua)');
  console.log(`${new Date().toLocaleTimeString()}  ${url.search ? 'refresh' : 'request'}  ${forced ? 'FORCED' : 'normal'}  UA=${ua}`);
});

server.listen(port, '127.0.0.1', () => {
  console.log(`compat-preview-server listening on http://127.0.0.1:${port}/compatibility.json`);
  console.log(`  mode: ${forced ? `FORCED (<= ${forceVersion} -> update to ${latest})` : 'normal (no offline rules)'}`);
  console.log('  press Enter to toggle forced/normal, Ctrl+C to stop');
  console.log(`  launch the app with:  WuwatappoNative.exe --compat-url=http://127.0.0.1:${port}/compatibility.json`);
  console.log('  (the client re-checks about every 15s in --compat-url mode, so toggling shows within seconds)');
});

// 回车切换强制 / 正常，方便反复对比两种形态。
readline.createInterface({ input: process.stdin }).on('line', () => {
  forced = !forced;
  console.log(`  -> ${forced ? 'FORCED' : 'normal'}`);
});
