'use strict';
const $ = id => document.getElementById(id);
const labels = { live: '运行概览', pairings: '指定对战', policy: '对战区规则', history: '对局回放', standings: '天梯记录' };
const phases = { waiting_for_players: '等待加入', mulligan: '起手换牌', main_turn: '对战中', choice: '正在选择',
  ban: '禁用中', pick: '挑选中', building:'双方组牌', finished: '已结束', incomplete: '未结算', unreadable: '无法读取' };
const modes = { standard_casual: '标准普通', standard_ranked: '标准天梯', wild_ranked: '狂野天梯', classic_casual: '经典 2014' };
const errors = { player_offline: '指定玩家已经离线。', player_busy: '玩家正在对局或等待邀约。', challenge_self: '请选择两名不同的玩家。',
  assignment_not_supported:'玩家使用的程序版本过旧。', challenge_not_found:'找不到该邀请，请刷新。', realm_offline:'请先启动此对战区。',
  admissions_paused:'对战区暂停开房。', ruleset_mismatch:'双方没有匹配的规则版本。', request_id_reused:'请求编号已经用于另一场比赛。',
  active_rooms: '仍有对局或等待中的房间。请先暂停开房，待所有房间结束后停服。',
  invalid_realm: '请检查标识、端口及本机内网地址。', bind_failed: '端口已占用，或该 IP 不属于本机。',
  duplicate_or_excess_realm: '标识已存在或对战区数量达到上限。', match_not_found: '找不到这场对局。',
  unknown_banned_card: '存在无法识别的卡牌 ID。', unknown_banned_deck: '存在不属于本区的套牌 ID。',
  unknown_banned_hero: '请输入基础英雄 ID，例如 HERO_08。', invalid_ban: '请检查禁用项的格式。',
  ruleset_unavailable: '此引擎没有相应的规则包。', replay_invalid: '回放与当前引擎不匹配，或这局尚未结束。',
  not_enough_heroes:'职业禁选至少需要四个可用职业。', conflicting_draft:'两种禁选模式不能同时开启。',
  not_enough_decks: '禁选房至少要有四套可用套牌。', receipt_not_found: '这个版本没有对应的牌序记录。' };
let key = sessionStorage.getItem('ss.auth') || '';
let hidden = localStorage.getItem('ss.hide') === 'yes';
let tab = 'live', realmId = '', matchId = '', revision = null, status, version = 0, running = false;
let noticeTimer;
const current = () => status?.realms.find(r => r.settings.id === realmId);
const base = () => '/api/realms/' + encodeURIComponent(realmId);
const time = value => new Date(value).toLocaleString('zh-CN', {hour12:false});
const result = row => row.phase !== 'finished' ? '—' : row.winner === 1 ? 'A 胜' : row.winner === 2 ? 'B 胜' : '平局';
function el(tag, text, cls) {
  const node = document.createElement(tag);
  if (text != null) node.textContent = String(text);
  if (cls) node.className = cls;
  return node;
}
function box(cls, ...nodes) { const node = el('div', null, cls); node.append(...nodes); return node; }
function click(text, action, cls) {
  const b = el('button', text, cls);
  b.type = 'button';
  b.onclick = async () => {
    b.disabled = true;
    try { await action(); } catch (e) { notice(e.message, true); } finally { b.disabled = false; }
  };
  return b;
}
function pill(text, cls = '') { return el('span', text, 'tag ' + cls); }
function notice(message, bad = false) {
  clearTimeout(noticeTimer);
  $('message').textContent = message;
  $('message').hidden = !message;
  $('message').className = bad ? 'bad' : '';
  noticeTimer = setTimeout(() => $('message').hidden = true, 8500);
}
function lock() {
  key = '';
  pairingChoices.clear();
  sessionStorage.removeItem('ss.auth');
  version++;
  matchId = '';
  status = null;
  $('app').hidden = true;
  $('login').hidden = false;
  $('create').close();
  for (const id of ['detail','content','realms','actions','summary']) $(id).replaceChildren();
}
async function api(route, body) {
  const res = await fetch(route, {method: body == null ? 'GET' : 'POST', cache: 'no-store',
    headers: { 'Content-Type':'application/json', 'X-Operator-Key':key }, body: body == null ? undefined : JSON.stringify(body)});
  if (res.status === 401) { lock(); throw Error('管理密钥无效或平台已重启。'); }
  const raw = await res.text();
  let data;
  try { data = raw ? JSON.parse(raw) : null; } catch { throw Error('平台响应格式异常。'); }
  if (!res.ok) throw Error(errors[data?.error] || data?.error || '请检查输入内容。');
  return data;
}
function table(columns, rows, empty) {
  if (!rows.length) return box('empty', el('h3', empty[0]), el('p', empty[1]));
  const out = el('table');
  const header = out.createTHead().insertRow();
  for (const title of columns) header.append(el('th', title));
  const body = out.createTBody();
  for (const fields of rows) {
    const tr = body.insertRow();
    for (const item of fields) {
      const cell = tr.insertCell();
      if (item instanceof Node) cell.append(item); else cell.textContent = String(item ?? '—');
    }
  }
  return box('grid', out);
}
function openTab(next, id = realmId) {
  tab = next; realmId = id; matchId = ''; revision = null; version++;
  $('detail').hidden = true;
  $('detail').replaceChildren();
  $('content').replaceChildren();
  refresh();
}
function renderHeader(realm) {
  const s = realm.settings;
  $('protocol').textContent = '协议 v' + status.protocol + '   ·   本机管理';
  $('path').textContent = s.name + '   /   ' + (realm.endpoint || '已停止');
  $('title').textContent = labels[tab];
  $('privacy').textContent = hidden ? '显示完整牌序' : '隐藏敏感信息';
  $('realms').replaceChildren(...status.realms.map(row => {
    const b = click(row.settings.name, () => openTab('live', row.settings.id), row.settings.id === realmId ? 'active' : '');
    b.append(el('small', row.endpoint || row.problem || '已停止'));
    return b;
  }));
  for (const b of $('nav').children) b.classList.toggle('active', b.dataset.tab === tab);
  const playing = realm.rooms.filter(r => !['finished','waiting_for_players'].includes(r.phase)).length;
  const waiting = realm.rooms.filter(r => r.phase === 'waiting_for_players').length;
  const stats = [['在线连接',realm.connections], ['进行中',playing], ['等待加入',waiting], ['玩家 / 待确认邀约', (realm.online_players || 0) + ' / ' + (realm.pending_challenges || 0)]];
  $('summary').replaceChildren(...stats.map(([label, v]) => box('tile',el('span',label),el('b',v))));
  const enabled = realm.running;
  const controls = box('actions');
  if (enabled) controls.append(click(s.accepting ? '暂停开房' : '恢复开房', async () => {
    await api(base() + '/rules', {rules:s.rules, accepting:!s.accepting});
    await refresh();
  }));
  controls.append(click(enabled ? '停止对战区' : '启动对战区', async () => {
    await api(base() + '/power?enabled=' + !enabled, {});
    await refresh();
  },enabled ? 'danger' : 'primary'));
  $('actions').replaceChildren(box('actions', pill(enabled ? s.accepting ? '运行中' : '暂停开房' : '已停止', enabled && s.accepting ? '' : 'idle'),
    el('span', '重连保留 ' + s.reconnect_seconds + ' 秒'), ...s.rulesets.map(id => pill(id,'idle'))),controls);
  $('stamp').textContent = '刷新于 ' + new Date().toLocaleTimeString('zh-CN') + '   ·   引擎 ' + status.engine.slice(0,16) +
    '   ·   平台自 ' + time(status.started) + ' 运行';
}
function inspectButton(row) {
  if (['waiting_for_players','ban','pick','building','incomplete','unreadable'].includes(row.phase)) return '—';
  return click('查看对局', async () => {
    matchId = row.id; revision = null; version++;
    await renderDetail();
    $('detail').scrollIntoView({block:'nearest'});
  });
}
function live(realm) {
  const panel = box('panel', el('h2','实时房间'));
  const links = realm.rooms.map(r => [
    el('code',r.id.slice(0,8)), modes[r.mode], r.practice ? '陪练' : r.listed ? '公开' : '邀请',
    r.a + (r.a_online ? '' : ' · 断开'), r.b ? r.b + (r.b_online ? '' : ' · 断开') : '待加入',
    pill(phases[r.phase] || r.phase, r.phase === 'finished' ? 'idle' : ''), r.turn, result(r), inspectButton(r)]);
  panel.append(table(['房间','模式','可见性','座位 A','座位 B','阶段','回合','结果',''],links,
    ['还没有房间', realm.running ? '在玩家客户端填入 ' + realm.endpoint + ' 后创建房间。另一名玩家可从公开大厅加入，也可以输入邀请房间号。' : '启动此对战区后即可接入玩家。']));
  const r = realm.settings.rules;
  const rules = box('panel', box('tools', el('h2','生效中的平台规则'),click('管理规则', () => openTab('policy'))),
    el('p', '禁用卡牌 ' + (r.banned_cards || []).length + ' 张   ·   禁用职业 ' + (r.banned_heroes || []).length +
      ' 个   ·   禁用套牌 ' + (r.banned_decks || []).length + ' 套'),
    pill(r.hero_ban_pick ? '强制职业禁选，选后自组牌' : r.ban_pick ? '强制预设禁选' : '允许自由组牌，房主可追加禁选'));
  $('content').replaceChildren(panel,rules);
}
const pairingChoices = new Map();
function pairings(realm, desk) {
  const id = realm.settings.id;
  const endpoint = base() + '/pairings';
  const preferences = pairingChoices.get(id) || {first:'', second:'', mode:'standard_casual', draft:''};
  pairingChoices.set(id, preferences);
  const form = box('panel', el('h2','安排两名玩家对战'),
    el('p','选择同区上线的两名玩家。双方各自选牌并确认后开局，未确认的邀请 90 秒后自动取消。'));
  const grid = box('pair-grid');
  const choices = {};
  function field(label,name,entries) {
    const wrap = el('label',label);
    const select = el('select');
    choices[name] = select;
    for (const [value,text,disabled] of entries) {
      const option = new Option(text,value);
      option.disabled = !!disabled;
      select.append(option);
    }
    if (entries.some(([value,,busy])=>value===preferences[name]&&!busy)) select.value = preferences[name];
    select.onchange = () => {preferences[name] = select.value; preferences.retry = null;};
    wrap.append(select);
    grid.append(wrap);
  }
  const list = [['','选择已上线玩家'],...desk.players.map(p=>[p.id,p.name+' · '+p.id+(p.busy?' · 忙碌':''),p.busy])];
  field('座位 A','first',list);
  field('座位 B','second',list);
  field('对战模式','mode',desk.modes.map(m=>[m,modes[m]||m]));
  const rules = realm.settings.rules;
  field('对战限制','draft',[['',rules.hero_ban_pick?'继承职业禁选':rules.ban_pick?'继承套牌禁选':'继承对战区规则'],
    ['hero','职业禁选',rules.ban_pick],['deck','预设套牌禁选',rules.hero_ban_pick]]);
  const send = click('发送对战邀请',async()=>{
    const player_a=choices.first.value, player_b=choices.second.value;
    if(!player_a || !player_b || player_a===player_b) throw Error('请选择两个不同的在线玩家。');
    if(!preferences.retry) preferences.retry=crypto.randomUUID().replaceAll('-','');
    const body={request_id:preferences.retry,player_a,player_b,mode:choices.mode.value,
      rules:{ban_pick:choices.draft.value==='deck',hero_ban_pick:choices.draft.value==='hero'}};
    const created=await api(endpoint,body);
    preferences.retry=null;
    notice('邀请已发送，编号 '+created.id.slice(0,8));
    await refresh();
  },'primary');
  send.disabled=desk.players.filter(p=>!p.busy).length<2 || realm.settings.accepting===false;
  form.append(grid,box('tools',send,pill('在线 '+desk.players.length+' 人')));
  const states={pending:'等待确认',started:'已开局',declined:'已拒绝',cancelled:'已撤回',disconnected:'已离线',
    expired:'已过期',policy_changed:'规则变更',operator_cancelled:'运营取消'};
  const participant = (p,ok) => box('',el('strong',p.name),el('p',p.id.slice(0,12)),pill(ok?'已确认':'未确认',ok?'':'idle'));
  const rows=desk.requests.map(t=>{
    const match=realm.rooms.find(m=>m.id===t.match_id);
    const decision=t.state==='pending'?click('取消邀约',async()=>{
      await api(endpoint+'/'+t.id+'/cancel',{});await refresh();
    }):t.match_id?inspectButton(match||{id:t.match_id,phase:'finished'}):'—';
    return [pill(t.assigned?'平台':'玩家'),participant(t.player_a,t.ready_a),participant(t.player_b,t.ready_b),
      modes[t.mode]||t.mode, t.state==='pending'?time(t.expires):'—',match?phases[match.phase]||match.phase:states[t.state]||t.state,decision];
  });
  $('content').replaceChildren(form,box('panel',el('h2','当前邀请和最近记录'),
    table(['来源','座位 A','座位 B','模式','截止时间','状态','操作'],rows,['暂无约战','使用本页安排对战，或让两名玩家在客户端互相邀请。'])));
}
function policy(realm) {
  const s = realm.settings;
  const form = el('form', null, 'panel');
  form.append(el('h2','新房间的默认规则'),el('p','只影响此对战区中新建的房间。已经创建的房间及回放会沿用当时的规则。','rule-note'));
  for (const [name,title,example] of [['banned_heroes','禁用职业','HERO_08, HERO_03'],
    ['banned_cards','禁用卡牌','CORE_CS2_029'], ['banned_decks','禁用预设套牌','npc-zee-shaman']]) {
    const label = el('label',title);
    const input = el('textarea');
    input.name = name;
    input.value = (s.rules[name] || []).join(', ');
    input.placeholder = example;
    label.append(input);
    const kind = {banned_heroes:'hero',banned_decks:'deck',banned_cards:'card'}[name];
    const search = el('input');
    search.placeholder = '按名称或 ID 搜索';
    search.setAttribute('aria-label',title + '搜索');
    const choices = el('select');
    choices.setAttribute('aria-label',title + '候选');
    const find = async () => {
      const q = search.value;
      const matches = await api(base() + '/catalog/' + kind + '?q=' + encodeURIComponent(q));
      if (search.value !== q || !form.isConnected) return;
      choices.replaceChildren();
      for (const row of matches) {
        const entry = el('option',row.group + '  ·  ' + row.name + '  ·  ' + row.id);
        entry.value = row.id;
        choices.append(entry);
      }
      if (!matches.length) choices.append(new Option('没有匹配项',''));
    };
    const toggle = click('添加 / 移除', () => {
      if (!choices.value) return;
      const selected = new Set(input.value.split(/[\s,，;；]+/).filter(Boolean));
      if (selected.has(choices.value)) selected.delete(choices.value);
      else selected.add(choices.value);
      input.value = [...selected].join(', ');
    });
    search.onkeydown = event => {
      if (event.key === 'Enter') { event.preventDefault(); find().catch(e => notice(e.message,true)); }
    };
    form.append(label,box('catalog',search,click('检索',find),choices,toggle));
    find().catch(e => notice(e.message,true));
  }
  const label = el('label');
  const draft = el('input');
  draft.type = 'checkbox';
  draft.checked = s.rules.ban_pick;
  label.append(draft, '所有房间使用预设禁选。双方各禁一套，再按 B、A 顺序选牌。');
  const heroLabel = el('label');
  const heroDraft = el('input');
  heroDraft.type = 'checkbox';
  heroDraft.checked = !!s.rules.hero_ban_pick;
  draft.onchange = () => { if (draft.checked) heroDraft.checked = false; };
  heroDraft.onchange = () => { if (heroDraft.checked) draft.checked = false; };
  heroLabel.append(heroDraft, '所有房间使用职业禁选。双方选定职业后各自锁定套牌，允许自由组牌。');
  const button = el('button','应用到新房间','primary');
  button.disabled = !realm.running;
  form.append(label,heroLabel,el('p','用逗号、空格或换行分隔 ID。禁牌覆盖同身份重印版，禁套牌不受排序影响。'),button);
  form.onsubmit = async event => {
    event.preventDefault();
    const ids = name => [...new Set(form.elements[name].value.split(/[\s,，;；]+/).filter(Boolean))];
    const rules = { banned_heroes:ids('banned_heroes'), banned_cards:ids('banned_cards'), banned_decks:ids('banned_decks'), ban_pick:draft.checked, hero_ban_pick:heroDraft.checked };
    try {
      await api(base()+'/rules', { rules, accepting: s.accepting });
      notice('已保存，下一间新房使用更改后的规则。');
      await refresh();
    } catch (e) { notice(e.message,true); }
  };
  $('content').replaceChildren(form);
}
async function renderDetail() {
  const stamp = version;
  const id = matchId;
  if (!id) return;
  const route = base() + '/matches/' + encodeURIComponent(id);
  const data = await api(route + '?reveal=' + !hidden + (revision == null ? '' : '&revision=' + revision));
  if (stamp !== version || matchId !== id || data.revealed === hidden) return;
  const area = $('detail');
  const proof = data.receipt;
  const close = click('收起', () => { matchId = ''; version++; area.hidden = true; area.replaceChildren(); });
  const controls = box('actions');
  if (proof) {
    const prev = click('上一份', async () => { revision = proof.revision - 1; version++; await renderDetail(); });
    const next = click('下一份', async () => { revision = proof.revision + 1; version++; await renderDetail(); });
    prev.disabled = proof.revision === 0;
    next.disabled = proof.revision + 1 >= data.receipt_count;
    controls.append(prev, next, click(revision == null ? '跟随最新' : '回到最新', async () => {
      revision = null; version++; await renderDetail();
    }));
  }
  if (data.phase === 'finished') controls.append(click('验证回放', async () => {
    const r = await api(route + '/verify', {});
    notice('验证通过，' + r.receipts + ' 份牌序记录与服务端重放一致。');
    $('message').scrollIntoView({block:'nearest'});
  },'primary'));
  if (data.phase === 'finished') controls.append(click('核对玩家记录', () => {
    const file = el('input');
    file.type = 'file';
    file.accept = '.jsonl';
    file.onchange = async () => {
      const pick = file.files[0];
      if (!pick) return;
      try {
        if (pick.size > 2 * 1024 * 1024 || !pick.name.toLowerCase().endsWith('.jsonl'))
          throw Error('请选择不超过 2 MiB 的玩家 JSONL 记录。');
        const payload = await pick.text();
        if (stamp !== version || !key) return;
        const response = await fetch(route + '/compare', {method:'POST',cache:'no-store',body:payload,
          headers:{'X-Operator-Key':key, 'Content-Type':'text/plain'}});
        const outcome = await response.json();
        if (!response.ok) {
          const failure = /^(receipt_missing|receipt_mismatch|receipt_empty)_(\d+)$/.exec(outcome.error);
          throw Error(failure ? '牌序 #' + failure[2] + ' 缺失或与重放不一致。' : '请选择本局完整的玩家遮掩记录。');
        }
        notice('已重放并逐条核对，' + outcome.count + ' 份玩家摘要全部一致。');
      } catch (e) { notice(e.message, true); }
      $('message').scrollIntoView({block:'nearest'});
    };
    file.click();
  }));
  controls.append(close);
  area.replaceChildren(box('tools',el('h2','对局详情   ' + id.slice(0,8)),controls),
    el('p',(phases[data.phase] || data.phase) + '   ·   第 ' + data.turn + ' 回合   ·   版本 ' + data.version +
      '   ·   ' + (hidden ? '隐私模式，未请求手牌和牌堆' : '平台完整视图，仅限运营人员查看')));
  if (proof) {
    const stage = {submitted:'提交',shuffled:'洗牌',dealt:'发牌',mulligan:'换牌',changed:'牌堆变化'};
    area.append(el('p','第 ' + (proof.revision+1) + ' / ' + data.receipt_count + ' 份   ·   ' + stage[proof.stage] +
      '   ·   对局版本 ' + proof.version));
    const grid = box('proofs');
    for (const digest of proof.digests) {
      const cell = box('digest',el('h3', digest.scope));
      for (const [label,v] of [['SHA-256',digest.sha256],['MD5',digest.md5],['Salt',digest.salt]]) {
        cell.append(box('',el('small',label),el('code',v)));
      }
      grid.append(cell);
    }
    area.append(grid);
    if (proof.order && !hidden) {
      const hands = box('two');
      for (const seat of ['a','b']) {
        const side = data[seat];
        const list = proof.order[seat];
        hands.append(box('',el('h3',seat.toUpperCase() + '   ' + side.own.display_name),
          el('p','当前手牌   ' + (side.hand.map(c => c.name || c.card_id).join(' · ') || '空')),
          el('p',proof.stage === 'submitted' ? '提交清单（含备选栏）' : '所选时刻的牌堆，从顶到底'),
          el('pre',list.map((c,i) => (i+1) + '.  ' + c.card_id + '  #' + c.entity_id).join('\n') || '空牌堆', 'deck')));
      }
      area.append(hands);
    }
  }
  area.append(el('p','规则版本   ' + data.ruleset.ruleset_id + '   ·   引擎 ' + data.ruleset.engine_build.slice(0,16)));
  area.hidden = false;
}
async function refresh(auto = false) {
  if (!key || running && auto || auto && (tab === 'policy' ||
      tab === 'pairings' && $('content').contains(document.activeElement) && document.activeElement.tagName==='SELECT')) return;
  const stamp = version;
  running = true;
  try {
    const model = await api('/api/status');
    if (stamp !== version) return;
    status = model;
    if (!current()) realmId = status.realms[0].settings.id;
    const realm = current();
    renderHeader(realm);
    if (tab === 'live') live(realm);
    else if (tab === 'policy') policy(realm);
    else if (tab === 'pairings') {
      if (!realm.running) $('content').replaceChildren(box('empty',el('h2','对战区已停服'),el('p','启动当前区后再安排对局。')));
      else {
        const desk=await api(base()+'/pairings');
        if(stamp!==version)return;
        pairings(realm,desk);
      }
    }
    else if (tab === 'history') {
      const list = await api(base() + '/history');
      if (stamp !== version) return;
      $('content').replaceChildren(box('panel',el('h2','最近 100 场对局'),
        table(['更新时间','模式','座位 A','座位 B','状态','结果','版本',''],list.map(row => [
          time(row.updated),modes[row.mode],row.a,row.b,phases[row.phase],result(row),row.version,inspectButton(row)]),
          ['还没有对局记录','两名玩家进入对局后，服务端会将对局保存在此区的独立目录。'])));
    } else {
      const list = await api(base() + '/standings');
      if (stamp !== version) return;
      $('content').replaceChildren(box('panel',el('h2','本区天梯记录'),
        el('p','统计已结束的标准和狂野天梯对局。玩家标识由测试客户端生成，未关联外部账号。'),
        table(['模式','玩家标识','胜','负','平','净胜星'],list.map(row => [
          row.mode === 1 ? '标准天梯' : '狂野天梯',el('code',row.player_id),row.wins,row.losses,row.ties,row.stars]),
          ['暂无排位结果','普通房间不会产生天梯记录。'])));
    }
    if (matchId) await renderDetail();
  } catch (e) { if (key) notice(e.message,true); }
  finally { running = false; }
}
async function enter(value) {
  key = value;
  try {
    status = await api('/api/status');
    sessionStorage.setItem('ss.auth', key);
    $('key').value = '';
    $('login').hidden = true;
    $('app').hidden = false;
    $('denied').textContent = '';
    openTab('live',status.realms[0].settings.id);
  } catch (e) { lock(); $('denied').textContent = e.message; }
}
$('unlock').onsubmit = e => { e.preventDefault(); enter($('key').value.trim()); };
$('lock').onclick = lock;
for (const b of $('nav').children) b.onclick = () => openTab(b.dataset.tab);
$('refresh').onclick = () => refresh();
$('add').onclick = () => {
  const list = $('versions');
  list.replaceChildren(el('legend','开放规则版本'));
  for (const id of status.rulesets) {
    const label = el('label');
    const checkbox = el('input');
    checkbox.type = 'checkbox'; checkbox.value = id; checkbox.name = 'ruleset';
    checkbox.checked = status.rulesets.length === 1;
    label.append(checkbox,id); list.append(label);
  }
  $('createError').textContent = '';
  if (location.protocol === 'https:') $('create').elements.namedItem('bind').value = location.hostname;
  $('create').showModal();
};
$('cancel').onclick = () => $('create').close();
$('newRealm').onsubmit = async event => {
  event.preventDefault();
  const form = event.target;
  const data = new FormData(form);
  const settings = { id:data.get('id').trim(), name:data.get('name').trim(), bind:data.get('bind').trim(),
    port:Number(data.get('port')), reconnect_seconds:Number(data.get('reconnect')), rulesets:data.getAll('ruleset'),
    rules:{}, accepting:true, enabled:true };
  try {
    if (!settings.rulesets.length) throw Error('请至少选择一个已安装的规则版本。');
    await api('/api/realms', settings);
    $('create').close();
    form.reset();
    openTab('live',settings.id);
  } catch(e) { $('createError').textContent = e.message; }
};
$('privacy').onclick = () => {
  hidden = !hidden;
  version++;
  localStorage.setItem('ss.hide',hidden ? 'yes':'no');
  $('detail').replaceChildren();
  $('detail').hidden = true;
  if (current()) renderHeader(current());
  if (matchId) renderDetail().catch(e => notice(e.message,true));
};
setInterval(() => { if (!document.hidden && !$('create').open) refresh(true); }, 5000);
(async () => {
  const ticket = new URLSearchParams(location.hash.slice(1)).get('launch');
  if (ticket) {
    history.replaceState({},'',location.pathname);
    const res = await fetch('/session',{method:'POST',headers:{'X-Launch-Ticket':ticket}});
    if (res.ok) return enter((await res.json()).key);
    $('denied').textContent = '启动链接已使用或过期，请输入管理密钥。';
  }
  if (key) await enter(key);
})();
