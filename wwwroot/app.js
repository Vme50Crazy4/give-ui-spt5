/*
 * Give UI - browser front end.
 *
 * Everything is served by the SPT web host itself, so the page works whenever the
 * local server runs (also while a raid is in progress). All write actions are turned
 * into the very same chat commands the game uses, so the outcome is identical.
 */
(() => {
  'use strict';

  const API = {
    server: '/give-ui/api/server',
    profiles: '/give-ui/api/profiles',
    items: (lang) => `/give-ui/api/items/${lang}`,
    commands: '/give-ui/api/commands',
    profile: '/launcher/give-ui/api/profile',
    command: '/launcher/give-ui/api/command',
    givePreset: '/launcher/give-ui/api/give-preset',
    giveStashItem: '/launcher/give-ui/api/give-profile-item',
    tarcoin: '/launcher/give-ui/api/tarcoin',
  };

  // SPT zlib-compresses every response unless the client opts out with this header.
  const BASE_HEADERS = { responsecompressed: '0' };

  const ICONS = 'https://assets.tarkov.dev/';

  const TABS = [
    ['items', '物品'],
    ['presets', '预设'],
    ['stash', '仓库'],
    ['traders', '商人'],
    ['skills', '技能'],
    ['profile', '档案'],
    ['extras', '杂项'],
    ['mail', '邮件'],
  ];

  const LANG_LABELS = {
    ch: '中文',
    en: 'English',
    ru: 'Русский',
    jp: '日本語',
    kr: '한국어',
    fr: 'Français',
    ge: 'Deutsch',
    pl: 'Polski',
  };

  const SEASONS = [
    ['itsonlysnowalan', '冬季', '强制冬季雪景'],
    ['givemesunshine', '夏季', '强制夏季晴天'],
    ['veryspooky', '万圣节', '强制万圣节活动'],
    ['hohoho', '圣诞节', '强制圣诞节活动'],
  ];

  const state = {
    server: null,
    profiles: [],
    sessionId: localStorage.getItem('giveui.session') || '',
    lang: localStorage.getItem('giveui.lang') || '',
    catalogue: null,
    items: [],
    presets: [],
    skills: [],
    catTree: null,
    catSel: null,
    catOpen: new Set(),
    itemCats: new Map(),
    catsFailed: false,
    profile: null,
    tab: (() => {
      const fromHash = (location.hash || '').replace(/^#/, '');
      const stored = localStorage.getItem('giveui.tab');
      const known = (key) => Boolean(key) && TABS.some(([name]) => name === key);

      if (known(fromHash)) return fromHash;
      return known(stored) ? stored : 'items';
    })(),
    pageSize: 120,
    shown: 120,
    query: '',
    presetQuery: '',
    stashQuery: '',
    itemById: new Map(),
  };

  const $ = (selector) => document.querySelector(selector);

  function el(tag, attrs, ...children) {
    const node = document.createElement(tag);

    if (attrs) {
      for (const [key, value] of Object.entries(attrs)) {
        if (value === undefined || value === null || value === false) continue;

        if (key === 'class') node.className = value;
        else if (key === 'html') node.innerHTML = value;
        else if (key.startsWith('on') && typeof value === 'function') node.addEventListener(key.slice(2), value);
        else if (key === 'dataset') Object.assign(node.dataset, value);
        else node.setAttribute(key, value === true ? '' : value);
      }
    }

    for (const child of children) {
      if (child === undefined || child === null || child === false) continue;
      node.append(child instanceof Node ? child : document.createTextNode(String(child)));
    }

    return node;
  }

  function fmt(number) {
    return Number(number || 0).toLocaleString('en-US');
  }

  function debounce(fn, delay) {
    let handle = 0;
    return (...args) => {
      clearTimeout(handle);
      handle = setTimeout(() => fn(...args), delay);
    };
  }

  /* ------------------------------------------------------------------ */
  /* transport                                                           */
  /* ------------------------------------------------------------------ */

  async function api(method, url, body) {
    const options = { method, headers: { ...BASE_HEADERS } };

    if (body !== undefined) {
      options.headers['Content-Type'] = 'application/json';
      options.body = JSON.stringify(body);
    }

    const response = await fetch(url, options);
    const text = await response.text();

    if (!response.ok) {
      throw new Error(`HTTP ${response.status}: ${text.slice(0, 200)}`);
    }

    if (!text) {
      throw new Error(`空响应 (HTTP ${response.status})`);
    }

    try {
      return JSON.parse(text);
    } catch {
      throw new Error(`响应不是 JSON: ${text.slice(0, 200)}`);
    }
  }

  async function get(url) {
    return api('GET', url);
  }

  async function post(url, body) {
    return api('POST', url, body);
  }

  /* ------------------------------------------------------------------ */
  /* feedback                                                            */
  /* ------------------------------------------------------------------ */

  function toast(message, kind) {
    const node = el('div', { class: `toast ${kind || ''}` }, message);
    $('#toasts').append(node);

    setTimeout(() => {
      node.style.transition = 'opacity .2s';
      node.style.opacity = '0';
      setTimeout(() => node.remove(), 220);
    }, 3600);
  }

  function log(message, kind) {
    const bar = $('#log');
    const line = el(
      'div',
      { class: `line ${kind || ''}` },
      `${new Date().toLocaleTimeString('zh-CN', { hour12: false })}  ${message}`,
    );

    bar.append(line);
    bar.scrollTop = bar.scrollHeight;

    while (bar.children.length > 200) {
      bar.firstChild.remove();
    }
  }

  function overlay(text) {
    const existing = $('#overlay');
    if (existing) existing.remove();

    if (!text) return;

    document.body.append(
      el('div', { id: 'overlay', class: 'overlay' }, el('div', { class: 'spinner' }), el('div', {}, text)),
    );
  }

  function fail(prefix, error) {
    log(`${prefix}: ${error.message}`, 'bad');
    toast(`${prefix}: ${error.message}`, 'bad');
  }

  /* ------------------------------------------------------------------ */
  /* commands                                                            */
  /* ------------------------------------------------------------------ */

  async function runCommand(text, bot) {
    if (!state.sessionId) {
      toast('请先选择档案', 'bad');
      return null;
    }

    try {
      const result = await post(API.command, { sessionId: state.sessionId, bot: bot || 'commando', text });

      if (!result.ok) {
        log(`命令失败 ${text}: ${result.message}`, 'bad');
        toast(result.message || '命令失败', 'bad');
        return result;
      }

      log(`已执行: ${text}`, 'ok');
      toast(`已执行: ${text}`, 'ok');
      return result;
    } catch (error) {
      fail(`命令失败 ${text}`, error);
      return null;
    }
  }

  async function giveItem(tpl, name, amount) {
    const quantity = Math.max(1, Number(amount) || 1);
    const result = await runCommand(`spt give ${tpl} ${quantity}`);

    if (result && result.ok) {
      log(`发放 ${quantity} x ${name} (${tpl})`, 'ok');
    }
  }

  async function givePreset(presetId, name) {
    if (!state.sessionId) return;

    try {
      const result = await post(API.givePreset, { sessionId: state.sessionId, presetId });

      if (result.ok) {
        log(`发放预设 ${name}: ${result.message}`, 'ok');
        toast(`已发放预设 ${name}`, 'ok');
      } else {
        log(`发放预设失败 ${name}: ${result.message}`, 'bad');
        toast(result.message || '发放失败', 'bad');
      }
    } catch (error) {
      fail(`发放预设失败 ${name}`, error);
    }
  }

  async function giveStashItem(itemId, name) {
    if (!state.sessionId) return;

    try {
      const result = await post(API.giveStashItem, { sessionId: state.sessionId, itemId });

      if (result.ok) {
        log(`复制仓库物品 ${name}: ${result.message}`, 'ok');
        toast(`已复制 ${name}`, 'ok');
      } else {
        log(`复制失败 ${name}: ${result.message}`, 'bad');
        toast(result.message || '复制失败', 'bad');
      }
    } catch (error) {
      fail(`复制失败 ${name}`, error);
    }
  }

  async function changeTarcoin(action, amount, label) {
    if (!state.sessionId) return;

    const value = Math.trunc(Number(amount));

    if (!Number.isFinite(value) || value < 0) {
      toast('请输入有效的数量', 'bad');
      return;
    }

    try {
      const result = await post(API.tarcoin, { sessionId: state.sessionId, action, amount: value });

      if (result.ok) {
        if (state.profile) state.profile.tarcoins = result.balance;
        log(`塔科夫币 ${label || action} ${fmt(value)} → 余额 ${fmt(result.balance)}`, 'ok');
        toast(`塔科夫币余额：${fmt(result.balance)}`, 'ok');
        render();
      } else {
        log(`塔科夫币修改失败: ${result.message}`, 'bad');
        toast(result.message || '塔科夫币修改失败', 'bad');
      }
    } catch (error) {
      fail('塔科夫币修改失败', error);
    }
  }

  /* ------------------------------------------------------------------ */
  /* data                                                                */
  /* ------------------------------------------------------------------ */

  async function loadServer() {
    state.server = await get(API.server);

    if (!state.lang) {
      state.lang = state.server.languages.includes(state.server.locale) ? state.server.locale : 'en';
    }

    renderBrand();
    renderLanguages();
  }

  function renderLanguages() {
    const select = $('#lang');
    select.innerHTML = '';

    for (const code of state.server.languages) {
      select.append(el('option', { value: code, selected: code === state.lang }, LANG_LABELS[code] || code));
    }

    select.value = state.lang;
  }

  async function loadProfiles() {
    const data = await get(API.profiles);
    state.profiles = data.profiles || [];

    if (!state.profiles.some((profile) => profile.id === state.sessionId)) {
      state.sessionId = state.profiles.length ? state.profiles[0].id : '';
      localStorage.setItem('giveui.session', state.sessionId);
    }

    renderProfileSelect();
  }

  async function loadCatalogue() {
    const started = performance.now();
    const data = await get(API.items(state.lang));

    state.items = data.items || [];
    state.presets = data.presets || [];
    state.skills = data.skills || [];
    state.itemById = new Map(state.items.map((item) => [item[0], item]));

    await loadCategories();

    log(
      `物品库已加载: ${fmt(state.items.length)} 件物品 / ${fmt(state.presets.length)} 个预设 (${state.lang}, ${Math.round(
        performance.now() - started,
      )}ms)`,
      'ok',
    );
  }

  /* ------------------------------------------------------------------ */
  /* category tree (client side)                                         */
  /* ------------------------------------------------------------------ */

  // The server index only exposes the coarse SPT root groups (组合物品 / 可堆叠物品 …),
  // which are useless for finding something. categories.json is generated from the SPT
  // template database and carries the real ancestry of every item instead.
  function categoryFile() {
    return !state.lang || state.lang === 'ch' ? 'categories.json' : `categories.${state.lang}.json`;
  }

  async function loadCategories() {
    state.catTree = null;
    state.catSel = null;
    state.catOpen = new Set();
    state.itemCats = new Map();
    state.catsFailed = false;

    // ch ships categories.json, every other locale falls back to the English names
    const sources = [...new Set([categoryFile(), 'categories.en.json', 'categories.json'])];

    for (const file of sources) {
      try {
        const response = await fetch(file, { cache: 'no-cache' });

        if (!response.ok) continue;

        const data = await response.json();

        if (!data || !Array.isArray(data.paths) || !data.items) continue;

        state.catTree = buildCategoryTree(data);
        // open the root and every top-level group so the sub categories are visible at once
        state.catOpen = new Set(['', ...state.catTree.children.map((child) => `/${child.name}`)]);

        for (const [tpl, index] of Object.entries(data.items)) {
          state.itemCats.set(tpl, data.paths[index] || []);
        }

        applyCatFromUrl();
        return;
      } catch (error) {
        /* try the next source */
      }
    }

    state.catsFailed = true;
  }

  function buildCategoryTree(data) {
    const names = data.names || {};
    const make = (name) => ({ name, items: new Set(), children: [] });

    const root = make(state.lang && state.lang !== 'ch' ? 'All items' : '全部物品');
    const known = new Map([['', root]]);

    // 先按 path 下标把物品归堆，再按 paths 的顺序建树：
    // categories.json 里 paths 的先后就是分类的显示顺序（同功能条目相邻）。
    const byPath = new Map();

    for (const [tpl, index] of Object.entries(data.items)) {
      if (!byPath.has(index)) byPath.set(index, []);

      byPath.get(index).push(tpl);
    }

    const order = Array.from(byPath.keys()).sort((a, b) => a - b);

    for (const index of order) {
      const path = data.paths[index] || [];
      const tpls = byPath.get(index) || [];
      let node = root;
      let key = '';

      for (const tpl of tpls) root.items.add(tpl);

      for (const id of path) {
        const name = names[id] || id;

        key = `${key}/${name}`;

        let child = known.get(key);

        if (!child) {
          child = make(name);
          known.set(key, child);
          node.children.push(child);
        }

        for (const tpl of tpls) child.items.add(tpl);
        node = child;
      }
    }

    // 顺序完全由 categories.json 的 paths 决定：生成器已把同功能的条目排在一起
    //（瞄具一组、枪口一组…），这里不再按件数重排，只在件数变化时保持原序。
    const TOP_ORDER = [
      '武器', '武器配件', '装备', '装备配件', '弹药', '容器',
      '食物和饮料', '药品', '钥匙', '通行证文件', '其他',
      'Weapon', 'Weapons', 'Weapon mod', 'Weapon mods', 'Equipment', 'Equipment mods',
      'Ammo', 'Containers', 'Food and drink', 'Meds', 'Key', 'Keys', 'Passes', 'Battle pass docs', 'Other',
    ];
    const topWeight = (name) => {
      const i = TOP_ORDER.indexOf(name);
      return i < 0 ? TOP_ORDER.length : i;
    };

    root.children.sort((a, b) => topWeight(a.name) - topWeight(b.name));

    return root;
  }

  function findCategoryByPath(node, parts) {
    let current = node;

    for (const part of parts) {
      const next = current.children.find((child) => child.name === part);

      if (!next) return null;

      current = next;
    }

    return current;
  }

  // deep link: index.html?cat=武器/突击步枪
  function applyCatFromUrl() {
    const parts = (new URLSearchParams(location.search).get('cat') || '').split('/').filter(Boolean);

    if (!parts.length || !state.catTree) return;

    const node = findCategoryByPath(state.catTree, parts);

    if (!node) return;

    let key = '';

    state.catOpen.add('');

    for (const part of parts) {
      key = `${key}/${part}`;
      state.catOpen.add(key);
    }

    state.catSel = node;
    state.tab = 'items';
    renderTabs();
    render();
  }

  async function loadProfile() {
    if (!state.sessionId) {
      state.profile = null;
      return;
    }

    state.profile = await post(API.profile, { sessionId: state.sessionId });
  }

  async function refresh() {
    try {
      await loadProfiles();
      await loadProfile();
      render();
    } catch (error) {
      fail('刷新失败', error);
    }
  }

  /* ------------------------------------------------------------------ */
  /* chrome                                                              */
  /* ------------------------------------------------------------------ */

  function renderBrand() {
    if (!state.server) return;

    $('#version').textContent = `SPT ${state.server.version} · mod ${state.server.modVersion}`;
  }

  function renderProfileSelect() {
    const select = $('#profile');
    select.innerHTML = '';

    for (const profile of state.profiles) {
      select.append(
        el(
          'option',
          { value: profile.id, selected: profile.id === state.sessionId },
          `${profile.nickname} · Lv${profile.level} · ${profile.side}`,
        ),
      );
    }

    if (!state.profiles.length) {
      select.append(el('option', { value: '' }, '未找到档案'));
    }
  }

  function renderTabs() {
    const bar = $('#tabs');
    bar.innerHTML = '';

    for (const [key, label] of TABS) {
      const badge = key === 'items' ? state.items.length : key === 'presets' ? state.presets.length : 0;

      bar.append(
        el(
          'button',
          {
            class: key === state.tab ? 'active' : '',
            onclick: () => {
              state.tab = key;
              localStorage.setItem('giveui.tab', key);
              history.replaceState(null, '', `#${key}`);
              renderTabs();
              render();
            },
          },
          label,
          badge ? el('span', { class: 'badge' }, fmt(badge)) : null,
        ),
      );
    }
  }

  function render() {
    const view = $('#view');
    view.innerHTML = '';

    if (!state.server) {
      view.append(el('div', { class: 'empty' }, '正在连接本地服务器…'));
      return;
    }

    if (!state.sessionId) {
      view.append(el('div', { class: 'empty' }, '未找到存档，请先进入游戏一次以创建档案。'));
      return;
    }

    const needsProfile = !['items', 'presets'].includes(state.tab);

    if (needsProfile && !state.profile) {
      view.append(el('div', { class: 'empty' }, '正在读取档案…'));
      return;
    }

    const renderers = {
      items: renderItems,
      presets: renderPresets,
      stash: renderStash,
      traders: renderTraders,
      skills: renderSkills,
      profile: renderProfile,
      extras: renderExtras,
      mail: renderMail,
    };

    try {
      (renderers[state.tab] || renderItems)(view);
    } catch (error) {
      view.append(el('div', { class: 'empty' }, `渲染出错：${error.message}`));
      log(`渲染出错：${error.message}`, 'bad');
    }
  }

  /* ------------------------------------------------------------------ */
  /* items                                                               */
  /* ------------------------------------------------------------------ */

  function filteredItems() {
    const query = state.query.trim().toLowerCase();

    return state.items.filter((item) => {
      if (state.catSel && !state.catSel.items.has(item[0])) return false;
      if (!query) return true;

      return (
        item[1].toLowerCase().includes(query) ||
        item[2].toLowerCase().includes(query) ||
        item[0].includes(query)
      );
    });
  }

  function itemCard(item) {
    const [tpl, name, short, width, height, stack] = item;
    const quantity = el('input', { type: 'number', min: '1', max: String(stack || 1), value: '1' });
    const button = el(
      'button',
      {
        class: 'primary',
        onclick: () => giveItem(tpl, name, quantity.value),
      },
      '发放',
    );

    return el(
      'div',
      { class: 'card' },
      el(
        'div',
        { class: 'thumb' },
        el('img', {
          src: `${ICONS}${tpl}-base-image.webp`,
          loading: 'lazy',
          alt: '',
          onerror: (event) => event.target.remove(),
        }),
      ),
      el(
        'div',
        { class: 'body' },
        el('div', { class: 'name', title: name }, name),
        el('div', { class: 'meta', title: tpl }, `${short || '—'} · ${width}x${height} · 堆叠 ${fmt(stack)}`),
        el('div', { class: 'give' }, quantity, button),
      ),
    );
  }

  function renderItems(view) {
    const search = el('input', {
      type: 'text',
      placeholder: '搜索物品名称 / 简称 / 模板 ID',
      value: state.query,
      oninput: (event) => {
        state.query = event.target.value;
        state.shown = state.pageSize;
        scheduleItemResults();
      },
    });

    const main = el(
      'div',
      { class: 'items-main' },
      el(
        'div',
        { class: 'toolbar' },
        search,
        el('span', { class: 'crumb', id: 'cat-crumb' }),
        el('span', { class: 'hint' }, '物品会以系统邮件形式发到你的档案，进游戏后在「消息」里领取。'),
      ),
      el('div', { id: 'items-results' }),
    );

    view.append(el('div', { class: 'items-layout' }, categoryPanel(), main));

    updateCrumb();
    renderItemResults();
  }

  /* ---------- category sidebar ---------- */

  function categoryPanel() {
    const panel = el('aside', { class: 'catpanel', id: 'cat-panel' });

    renderCategoryRows(panel);
    return panel;
  }

  function renderCategoryRows(panel) {
    panel.innerHTML = '';

    if (!state.catTree) {
      panel.append(
        el('div', { class: 'hint' }, state.catsFailed ? '分类数据缺失，可直接使用搜索。' : '正在加载分类…'),
      );
      return;
    }

    panel.append(categoryRow(state.catTree, '', 0, true));

    const walk = (node, path, depth) => {
      if (!state.catOpen.has(path) || !node.children.length) return;

      for (const child of node.children) {
        const childPath = `${path}/${child.name}`;

        panel.append(categoryRow(child, childPath, depth, false));
        walk(child, childPath, depth + 1);
      }
    };

    walk(state.catTree, '', 1);

    const activeRow = panel.querySelector('.catrow.active');

    if (activeRow) activeRow.scrollIntoView({ block: 'nearest' });
  }

  function categoryRow(node, path, depth, isRoot) {
    const hasKids = node.children.length > 0;
    const open = state.catOpen.has(path);
    const active = state.catSel === node;
    const twist = el('span', { class: 'tw' }, hasKids ? (open ? '▼' : '▶') : '');

    const row = el(
      'div',
      { class: `catrow d${Math.min(depth, 3)}${active ? ' active' : ''}`, title: node.name },
      twist,
      el('span', { class: 'nm' }, node.name),
      el('span', { class: 'ct' }, fmt(node.items.size)),
    );

    row.addEventListener('click', (event) => {
      if (hasKids && event.target === twist) {
        toggleCategory(path);
        return;
      }

      selectCategory(node, path, hasKids);
    });

    if (isRoot) row.classList.add('root');

    return row;
  }

  function toggleCategory(path) {
    if (state.catOpen.has(path)) state.catOpen.delete(path);
    else state.catOpen.add(path);

    const panel = $('#cat-panel');

    if (panel) renderCategoryRows(panel);
  }

  function selectCategory(node, path, hasKids) {
    state.catSel = state.catSel === node ? null : node;

    if (state.catSel && hasKids) state.catOpen.add(path);

    state.shown = state.pageSize;
    updateCrumb();
    renderItemResults();

    const panel = $('#cat-panel');

    if (panel) renderCategoryRows(panel);
  }

  function updateCrumb() {
    const crumb = $('#cat-crumb');

    if (!crumb) return;

    const total = state.catTree ? state.catTree.items.size : state.items.length;

    crumb.textContent = state.catSel
      ? `${state.catSel.name} · ${fmt(state.catSel.items.size)} 件`
      : `全部物品 · ${fmt(total)} 件`;
  }

  let itemResultsTimer = 0;

  function scheduleItemResults() {
    clearTimeout(itemResultsTimer);
    itemResultsTimer = setTimeout(renderItemResults, 80);
  }

  function renderItemResults() {
    const container = $('#items-results');

    if (!container) return;

    container.innerHTML = '';

    const matches = filteredItems();

    if (!matches.length) {
      container.append(el('div', { class: 'empty' }, '没有匹配的物品'));
      return;
    }

    const grid = el('div', { class: 'grid' });

    for (const item of matches.slice(0, state.shown)) {
      grid.append(itemCard(item));
    }

    container.append(grid);

    if (matches.length > state.shown) {
      container.append(
        el(
          'div',
          { class: 'more' },
          el(
            'button',
            {
              onclick: () => {
                state.shown += state.pageSize;
                renderItemResults();
              },
            },
            `加载更多（剩余 ${fmt(matches.length - state.shown)}）`,
          ),
        ),
      );
    }
  }

  /* ------------------------------------------------------------------ */
  /* presets                                                             */
  /* ------------------------------------------------------------------ */

  function renderPresets(view) {
    const search = el('input', {
      type: 'text',
      placeholder: '搜索预设名称 / 武器',
      value: state.presetQuery,
      oninput: (event) => {
        state.presetQuery = event.target.value;
        schedulePresetResults();
      },
    });

    view.append(
      el(
        'div',
        { class: 'toolbar' },
        search,
        el('span', { class: 'hint' }, `共 ${fmt(state.presets.length)} 个武器/装备预设，含配件一起发放。`),
      ),
      el('div', { id: 'preset-results' }),
    );

    renderPresetResults();
  }

  let presetResultsTimer = 0;

  function schedulePresetResults() {
    clearTimeout(presetResultsTimer);
    presetResultsTimer = setTimeout(renderPresetResults, 80);
  }

  function renderPresetResults() {
    const container = $('#preset-results');

    if (!container) return;

    container.innerHTML = '';

    const query = state.presetQuery.trim().toLowerCase();
    const matches = state.presets.filter(
      (preset) =>
        !query ||
        preset[1].toLowerCase().includes(query) ||
        (preset[4] || '').toLowerCase().includes(query) ||
        preset[0].includes(query),
    );

    if (!matches.length) {
      container.append(el('div', { class: 'empty' }, '没有匹配的预设'));
      return;
    }

    const table = el(
      'table',
      null,
      el('thead', null, el('tr', null, el('th', null, '预设'), el('th', null, '类型'), el('th', null, '基础物品'), el('th', null, ''))),
    );
    const body = el('tbody');

    for (const preset of matches.slice(0, 400)) {
      const [id, name, type, rootTpl, rootName] = preset;

      body.append(
        el(
          'tr',
          null,
          el('td', null, el('div', {}, name || '(未命名)'), el('div', { class: 'hint' }, id)),
          el('td', null, type || '—'),
          el('td', null, rootName || rootTpl),
          el(
            'td',
            null,
            el(
              'div',
              { class: 'row-actions' },
              el('button', { class: 'primary', onclick: () => givePreset(id, name) }, '发放'),
            ),
          ),
        ),
      );
    }

    table.append(body);
    container.append(table);

    if (matches.length > 400) {
      container.append(el('div', { class: 'hint' }, `匹配 ${fmt(matches.length)} 个，仅显示前 400 个，请细化搜索。`));
    }
  }

  /* ------------------------------------------------------------------ */
  /* stash                                                               */
  /* ------------------------------------------------------------------ */

  function renderStash(view) {
    const profile = state.profile;

    view.append(
      el(
        'div',
        { class: 'stats' },
        el('div', { class: 'stat' }, el('div', { class: 'label' }, '档案'), el('div', { class: 'value' }, profile.nickname)),
        el('div', { class: 'stat' }, el('div', { class: 'label' }, '等级'), el('div', { class: 'value' }, profile.level)),
        el('div', { class: 'stat' }, el('div', { class: 'label' }, '阵营'), el('div', { class: 'value' }, profile.side)),
        el(
          'div',
          { class: 'stat' },
          el('div', { class: 'label' }, '仓库行数'),
          el('div', { class: 'value' }, profile.stashRows),
        ),
        el(
          'div',
          { class: 'stat' },
          el('div', { class: 'label' }, '物品总数'),
          el('div', { class: 'value' }, fmt(profile.stashItems.length)),
        ),
      ),
    );

    view.append(
      el(
        'div',
        { class: 'panel' },
        el('h3', null, '仓库操作'),
        el(
          'div',
          { class: 'row' },
          el(
            'button',
            { class: 'primary', onclick: () => runCommand('givemespace', 'spt') },
            '增加一行仓库空间',
          ),
          el('span', { class: 'hint' }, '在 SPT 好友对话框中执行 givemespace'),
        ),
      ),
    );

    view.append(
      el(
        'div',
        { class: 'toolbar' },
        el('input', {
          type: 'text',
          placeholder: '搜索仓库中的物品（名称 / 模板 ID / 实例 ID）',
          value: state.stashQuery,
          oninput: (event) => {
            state.stashQuery = event.target.value;
            scheduleStashResults();
          },
        }),
        el('span', { class: 'hint' }, '从仓库里复制一件物品（连同它装的配件/弹药）发到邮件。'),
      ),
      el('div', { id: 'stash-results' }),
    );

    renderStashResults();
  }

  let stashResultsTimer = 0;

  function scheduleStashResults() {
    clearTimeout(stashResultsTimer);
    stashResultsTimer = setTimeout(renderStashResults, 80);
  }

  function renderStashResults() {
    const container = $('#stash-results');
    const profile = state.profile;

    if (!container || !profile) return;

    container.innerHTML = '';

    const query = state.stashQuery.trim().toLowerCase();

    const rows = profile.stashItems
      .map((row) => {
        const item = state.itemById.get(row[1]);
        return {
          id: row[0],
          tpl: row[1],
          count: row[2],
          name: item ? item[1] : row[1],
          short: item ? item[2] : '',
        };
      })
      .filter((row) => !query || row.name.toLowerCase().includes(query) || row.tpl.includes(query) || row.id.includes(query));

    container.append(el('div', { class: 'hint' }, `匹配 ${fmt(rows.length)} 件`));

    if (!rows.length) {
      container.append(el('div', { class: 'empty' }, '没有匹配的物品'));
      return;
    }

    const table = el(
      'table',
      null,
      el(
        'thead',
        null,
        el('tr', null, el('th', null, '物品'), el('th', null, '数量'), el('th', null, '模板 ID'), el('th', null, '')),
      ),
    );
    const body = el('tbody');

    for (const row of rows.slice(0, 400)) {
      body.append(
        el(
          'tr',
          null,
          el('td', null, el('div', {}, row.name), row.short ? el('div', { class: 'hint' }, row.short) : null),
          el('td', { class: 'num' }, fmt(row.count)),
          el('td', { class: 'hint' }, row.tpl),
          el(
            'td',
            null,
            el(
              'div',
              { class: 'row-actions' },
              el('button', { onclick: () => giveStashItem(row.id, row.name) }, '复制一个'),
            ),
          ),
        ),
      );
    }

    table.append(body);
    container.append(table);

    if (rows.length > 400) {
      container.append(el('div', { class: 'hint' }, `仅显示前 400 件，共 ${fmt(rows.length)} 件。`));
    }
  }

  /* ------------------------------------------------------------------ */
  /* traders                                                             */
  /* ------------------------------------------------------------------ */

  function renderTraders(view) {
    const traders = state.profile.traders || [];

    view.append(
      el(
        'div',
        { class: 'toolbar' },
        el('button', { onclick: refresh }, '刷新数据'),
        el('span', { class: 'hint' }, '命令格式：spt trader <商人昵称> rep <数值> / spend <数值>'),
      ),
    );

    const table = el(
      'table',
      null,
      el(
        'thead',
        null,
        el(
          'tr',
          null,
          el('th', null, '商人'),
          el('th', null, '声望'),
          el('th', null, '消费额'),
          el('th', null, '忠诚'),
          el('th', null, '设置声望'),
          el('th', null, '设置消费额'),
        ),
      ),
    );
    const body = el('tbody');
    const total = traders.length;

    for (const trader of traders.slice(0, 60)) {
      const settable = Boolean(trader.nickname);
      const title = trader.full || trader.display || trader.nickname || trader.id;
      const subtitle = settable
        ? trader.display && trader.display !== title
          ? `${trader.display} · 命令昵称 ${trader.nickname}`
          : `命令昵称 ${trader.nickname}`
        : '该商人无法通过命令修改';
      const repInput = el('input', { type: 'number', step: '0.01', class: 'mini', placeholder: String(trader.rep) });
      const spendInput = el('input', { type: 'number', step: '1', class: 'mini', placeholder: String(trader.spend) });

      body.append(
        el(
          'tr',
          null,
          el(
            'td',
            null,
            el('div', {}, title),
            el('div', { class: 'hint' }, subtitle),
          ),
          el('td', { class: 'num' }, trader.rep.toFixed(2)),
          el('td', { class: 'num' }, fmt(trader.spend)),
          el('td', { class: 'num' }, trader.loyalty),
          el(
            'td',
            null,
            el(
              'div',
              { class: 'row-actions' },
              repInput,
              el(
                'button',
                {
                  disabled: !settable,
                  onclick: () => runCommand(`spt trader ${trader.nickname} rep ${Number(repInput.value)}`),
                },
                '设置',
              ),
            ),
          ),
          el(
            'td',
            null,
            el(
              'div',
              { class: 'row-actions' },
              spendInput,
              el(
                'button',
                {
                  disabled: !settable,
                  onclick: () => runCommand(`spt trader ${trader.nickname} spend ${Number(spendInput.value)}`),
                },
                '设置',
              ),
            ),
          ),
        ),
      );
    }

    table.append(body);
    view.append(table);

    if (total > 60) {
      view.append(el('div', { class: 'hint' }, `共 ${total} 个商人，仅列出前 60 个。`));
    }
  }

  /* ------------------------------------------------------------------ */
  /* skills                                                              */
  /* ------------------------------------------------------------------ */

  function renderSkills(view) {
    const names = new Map(state.skills.map((skill) => [skill[0], skill]));

    const table = el(
      'table',
      null,
      el('thead', null, el('tr', null, el('th', null, '技能'), el('th', null, '当前进度'), el('th', null, '设置等级 (1-51)'), el('th', null, '命令'))),
    );
    const body = el('tbody');

    for (const skill of state.profile.skills) {
      const meta = names.get(skill.id);
      const key = meta ? meta[1] : `skill${skill.id}`;
      const display = meta ? meta[2] : `未知技能 #${skill.id}`;
      const input = el('input', { type: 'number', min: '1', max: '51', class: 'mini', placeholder: '51' });

      body.append(
        el(
          'tr',
          null,
          el('td', null, el('div', {}, display), el('div', { class: 'hint' }, key)),
          el('td', { class: 'num' }, (skill.progress / 100).toFixed(2)),
          el(
            'td',
            null,
            el(
              'div',
              { class: 'row-actions' },
              input,
              el(
                'button',
                { onclick: () => runCommand(`spt profile skill ${key} ${Number(input.value)}`) },
                '设置',
              ),
            ),
          ),
          el('td', { class: 'hint' }, `spt profile skill ${key} …`),
        ),
      );
    }

    table.append(body);
    view.append(table);
  }

  /* ------------------------------------------------------------------ */
  /* profile                                                             */
  /* ------------------------------------------------------------------ */

  function renderProfile(view) {
    const profile = state.profile;
    const levelInput = el('input', {
      type: 'number',
      min: '1',
      max: String(state.server.maxLevel),
      class: 'mini',
      placeholder: String(profile.level),
    });

    view.append(
      el(
        'div',
        { class: 'stats' },
        el('div', { class: 'stat' }, el('div', { class: 'label' }, '昵称'), el('div', { class: 'value' }, profile.nickname)),
        el(
          'div',
          { class: 'stat' },
          el('div', { class: 'label' }, '等级'),
          el('div', { class: 'value' }, profile.level, el('small', null, ` / ${state.server.maxLevel}`)),
        ),
        el('div', { class: 'stat' }, el('div', { class: 'label' }, '阵营'), el('div', { class: 'value' }, profile.side)),
        el(
          'div',
          { class: 'stat' },
          el('div', { class: 'label' }, '经验'),
          el('div', { class: 'value' }, fmt(profile.experience)),
        ),
        el(
          'div',
          { class: 'stat' },
          el('div', { class: 'label' }, '塔科夫币（TarCoin）'),
          el('div', { class: 'value' }, fmt(profile.tarcoins || 0)),
        ),
        el('div', { class: 'stat' }, el('div', { class: 'label' }, '会话 ID'), el('div', { class: 'value', style: 'font-size:12px' }, profile.id)),
      ),
    );

    view.append(
      el(
        'div',
        { class: 'panel' },
        el('h3', null, '等级'),
        el(
          'div',
          { class: 'row' },
          levelInput,
          el('button', { class: 'primary', onclick: () => runCommand(`spt profile level ${Number(levelInput.value)}`) }, '设置为该等级'),
          el('span', { class: 'hint' }, `范围 1 - ${state.server.maxLevel}`),
        ),
      ),
    );

    view.append(
      el(
        'div',
        { class: 'panel' },
        el('h3', null, '武器预设（存档内）'),
        profile.weaponBuilds.length
          ? el(
              'div',
              { class: 'row' },
              ...profile.weaponBuilds.map((build) =>
                el('button', { onclick: () => givePreset(build.id, build.name) }, build.name),
              ),
            )
          : el('div', { class: 'hint' }, '没有保存的武器预设'),
      ),
    );

    const tarcoinInput = el('input', {
      type: 'number',
      min: '0',
      max: '99999999',
      step: '1',
      class: 'mini',
      placeholder: '数量',
      value: '1000',
      style: 'width:120px',
    });

    view.append(
      el(
        'div',
        { class: 'panel' },
        el('h3', null, '塔科夫币（TarCoin）'),
        el(
          'div',
          { class: 'row' },
          el('span', { class: 'hint' }, '当前余额'),
          el('strong', { id: 'tarcoin-balance', style: 'font-size:20px;color:#fff' }, fmt(profile.tarcoins || 0)),
          ...[1000, 10000, 100000, 500000].map((n) =>
            el('button', { class: 'primary', onclick: () => changeTarcoin('add', n, '增加') }, `+${fmt(n)}`),
          ),
        ),
        el(
          'div',
          { class: 'row' },
          tarcoinInput,
          el('button', { class: 'primary', onclick: () => changeTarcoin('add', tarcoinInput.value, '增加') }, '增加'),
          el('button', { onclick: () => changeTarcoin('sub', tarcoinInput.value, '扣除') }, '扣除'),
          el('button', { onclick: () => changeTarcoin('set', tarcoinInput.value, '设为') }, '设为该余额'),
        ),
        el(
          'div',
          { class: 'hint', style: 'margin-top:8px' },
          '这是 Expansions Hub 里的账号余额（不是仓库里的 TarCoin 物品）。修改后立即写入存档，并通过游戏内通知刷新显示；游戏里已打开商店页面时余额会跟着变。',
        ),
      ),
    );

    view.append(
      el(
        'div',
        { class: 'panel' },
        el('h3', null, '装备预设（存档内）'),
        profile.equipmentBuilds.length
          ? el(
              'div',
              { class: 'row' },
              ...profile.equipmentBuilds.map((build) =>
                el('button', { onclick: () => givePreset(build.id, build.name) }, build.name),
              ),
            )
          : el('div', { class: 'hint' }, '没有保存的装备预设'),
      ),
    );
  }

  /* ------------------------------------------------------------------ */
  /* extras                                                              */
  /* ------------------------------------------------------------------ */

  function localize(text) {
    if (!text) return '';

    if (!text.includes('<')) return text;

    for (const lang of [state.lang, 'en']) {
      const match = new RegExp(`<${lang}>([\\s\\S]*?)</${lang}>`).exec(text);

      if (match) return match[1].trim();
    }

    const any = /<[a-z]{2}(?:-[a-z]{2})?>([\s\S]*?)<\/[a-z]{2}(?:-[a-z]{2})?>/.exec(text);

    return any ? any[1].trim() : text;
  }

  function giftDescription(gift) {
    const parts = [];

    if (gift.items) parts.push(`${fmt(gift.items)} 件物品`);
    if (gift.tarcoins) parts.push(`${fmt(gift.tarcoins)} 塔科夫币`);

    const message = localize(gift.message || '');

    if (message && message !== gift.id) parts.push(message.length > 90 ? `${message.slice(0, 90)}…` : message);

    return parts.join(' · ');
  }

  function renderExtras(view) {
    view.append(
      el(
        'div',
        { class: 'panel' },
        el('h3', null, '季节 / 活动'),
        el(
          'div',
          { class: 'row' },
          ...SEASONS.map(([command, label, hint]) =>
            el(
              'button',
              { onclick: () => runCommand(command, 'spt'), title: hint },
              label,
            ),
          ),
        ),
        el('div', { class: 'hint', style: 'margin-top:8px' }, '通过 SPT 好友对话框执行，需要重启服务器或进图后才会完全生效。'),
      ),
    );

    view.append(
      el(
        'div',
        { class: 'panel' },
        el('h3', null, '仓库'),
        el(
          'div',
          { class: 'row' },
          el('button', { class: 'primary', onclick: () => runCommand('givemespace', 'spt') }, '增加一行仓库空间'),
          el('span', { class: 'hint' }, `当前已购买行数：${state.profile.stashRows}`),
        ),
      ),
    );

    const gifts = (state.server.gifts || []).slice().sort((a, b) => String(a.id).localeCompare(String(b.id)));

    view.append(
      el(
        'div',
        { class: 'panel' },
        el('h3', null, `礼物（${fmt(gifts.length)}）`),
        ...gifts.map((gift) =>
          el(
            'div',
            { class: 'gift' },
            el(
              'div',
              { class: 'grow' },
              el('div', { class: 'title' }, gift.id),
              el('div', { class: 'desc' }, giftDescription(gift) || '礼物码'),
            ),
            el('button', { class: 'primary', onclick: () => runCommand(gift.id, 'spt') }, '领取'),
          ),
        ),
      ),
    );
  }

  /* ------------------------------------------------------------------ */
  /* mail                                                                */
  /* ------------------------------------------------------------------ */

  function renderMail(view) {
    const mail = state.profile.mail || [];

    view.append(
      el(
        'div',
        { class: 'toolbar' },
        el('button', { onclick: refresh }, '刷新邮件'),
        el('span', { class: 'hint' }, '最近 40 条系统邮件，这里是发放操作的回执。'),
      ),
    );

    if (!mail.length) {
      view.append(el('div', { class: 'empty' }, '暂无系统邮件'));
      return;
    }

    const table = el(
      'table',
      null,
      el(
        'thead',
        null,
        el('tr', null, el('th', null, '时间'), el('th', null, '内容'), el('th', null, '附件'), el('th', null, '对话 ID')),
      ),
    );
    const body = el('tbody');

    for (const message of mail) {
      body.append(
        el(
          'tr',
          null,
          el('td', { class: 'hint' }, new Date((message.time || 0) * 1000).toLocaleString('zh-CN', { hour12: false })),
          el('td', null, message.text || '(空)'),
          el('td', { class: 'num' }, message.items ? fmt(message.items) : '—'),
          el('td', { class: 'hint' }, message.dialog),
        ),
      );
    }

    table.append(body);
    view.append(table);
  }

  /* ------------------------------------------------------------------ */
  /* boot                                                                */
  /* ------------------------------------------------------------------ */

  async function boot() {
    document.querySelector('#profile').addEventListener('change', async (event) => {
      state.sessionId = event.target.value;
      localStorage.setItem('giveui.session', state.sessionId);

      try {
        await loadProfile();
        render();
      } catch (error) {
        fail('切换档案失败', error);
      }
    });

    document.querySelector('#lang').addEventListener('change', async (event) => {
      state.lang = event.target.value;
      localStorage.setItem('giveui.lang', state.lang);
      overlay('正在加载物品数据库…');

      try {
        await loadCatalogue();
        render();
      } catch (error) {
        fail('加载物品数据库失败', error);
      } finally {
        overlay(null);
      }
    });

    document.querySelector('#refresh').addEventListener('click', refresh);

    try {
      await loadServer();
      document.querySelector('#lang').value = state.lang;
      await loadProfiles();
    } catch (error) {
      fail('连接 SPT 服务器失败', error);
      render();
      return;
    }

    renderTabs();

    try {
      render();
    } catch (error) {
      log(`渲染出错：${error.message}`, 'bad');
    }

    overlay('正在加载物品数据库…');

    try {
      await loadCatalogue();
      await loadProfile();
    } catch (error) {
      fail('初始化失败', error);
    } finally {
      overlay(null);
    }

    renderTabs();
    render();
  }

  window.addEventListener('DOMContentLoaded', boot);
})();
