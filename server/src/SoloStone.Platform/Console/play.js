'use strict';
const $ = id => document.getElementById(id);
let endpoint = '';
function show(label, css) {
  $('state').className = 'state ' + css;
  $('health').textContent = label;
}
async function update() {
  try {
    const res = await fetch('/status.json', { cache:'no-store', signal:AbortSignal.timeout(5000) });
    if (!res.ok) throw Error();
    const data = await res.json();
    $('version').textContent = data.version.replace(/^platform-v/, 'v');
    const main = data.files.find(x => x.name === 'SoloStone-Play.exe');
    const small = data.files.find(x => x.name === 'SoloStone-Start.exe');
    $('small').hidden = $('direct').hidden = !small;
    if (small) $('size').textContent = ' · ' + Math.ceil(small.bytes / 1024) + ' KiB';
    if (main) $('bytes').textContent = ' · ' + (main.bytes / 1048576).toFixed(1) + ' MiB';
    endpoint = data.endpoint || '';
    $('copy').disabled = !endpoint;
    $('address').textContent = endpoint || '暂无可用对战区';
    if (data.accepting) show('对战服在线','ok');
    else if (data.online) show('暂停开房','hold');
    else show('对战区维护中','hold');
  } catch { show('状态暂不可用','hold'); if (!endpoint) $('address').textContent='暂时无法获取'; }
}
$('copy').onclick = async () => {
  if (!endpoint) return;
  let copied = false;
  try { await navigator.clipboard.writeText(endpoint); copied = true; }
  catch {
    const range = document.createRange();
    range.selectNodeContents($('address'));
    const selection = window.getSelection();
    selection.removeAllRanges();
    selection.addRange(range);
    try { copied = document.execCommand('copy'); } catch {}
    if (copied) selection.removeAllRanges();
  }
  $('copy').textContent = copied ? '已复制' : '请手动复制';
  setTimeout(() => { $('copy').textContent = '复制地址'; }, 2400);
};
async function versions() {
  const names = { 'SoloStone-Play.exe':'完整懒人包', 'SoloStone-Start.exe':'轻量启动器',
    'SoloStone-Player-Setup.exe':'纯玩家', 'SoloStone-Sandbox-Setup.exe':'单机增强', 'SoloStone-Players-win-x64.zip':'便携版' };
  const shelf = $('shelf');
  try {
    const response = await fetch('/versions.json', {cache:'no-store'});
    if (!response.ok) throw Error();
    const { current, versions } = await response.json();
    shelf.replaceChildren();
    for (const v of versions) {
      const article = document.createElement('details');
      const head = document.createElement('summary');
      head.textContent = v.version.replace(/^platform-v/,'v') + (v.version === current ? '   ·   当前推荐' : '');
      article.open = v.version === current;
      article.append(head);
      for (const f of v.files) {
        const row = document.createElement('div');
        const a = document.createElement('a');
        a.href = '/versions/' + encodeURIComponent(v.version) + '/' + encodeURIComponent(f.name);
        a.download = f.name;
        a.textContent = (names[f.name] || f.name) + ' ↓';
        const length = document.createElement('span');
        length.textContent = f.bytes >= 1048576 ? (f.bytes / 1048576).toFixed(1) + ' MiB' : Math.ceil(f.bytes/1024) + ' KiB';
        const sha = document.createElement('code');
        sha.textContent = f.sha256;
        sha.title = 'SHA-256';
        row.append(a,length,sha);
        article.append(row);
      }
      shelf.append(article);
    }
    if (location.pathname.startsWith('/versions') || location.hash === '#versions') $('versions').scrollIntoView();
  } catch { shelf.textContent = '版本列表暂时不可用。'; }
}
update();
versions();
setInterval(() => { if (!document.hidden) update(); }, 20000);
