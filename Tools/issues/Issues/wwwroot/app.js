// Просмотрщик задач: проводка между индексом `/api/index`, моделью представления (view-model.js)
// и DOM. Логика фильтров, дедупликации и сортировки — в view-model.js, здесь только состояние,
// отрисовка и взаимодействие.

const VM = window.IssuesViewModel;
const STORAGE_KEY = 'issues.ui.v2';
const POLL_MS = 2000;
const DEFAULT_SPLIT = 38;
const ALL_SECTIONS = 'целиком';

const state = {
  index: null,
  model: null,
  view: null,
  rows: [],
  etag: null,
  loading: false,
  text: '',
  // По умолчанию показываем все статусы (решение автора 24.11.2026): первый запуск видит всё,
  // лишнее пользователь отключает чипами; сохранённые настройки не трогаем.
  queues: new Set(VM.QUEUES.map(item => item.name)),
  // Категории задач: null — выбраны все; набор — только перечисленные.
  categories: null,
  trees: new Set(),
  branches: new Set(),
  filtersInitialized: false,
  knownTrees: null,
  knownBranches: null,
  activeOnly: false,
  sortBy: 'number',
  sortDir: 'asc',
  splitTree: false,
  splitStatus: false,
  // Раскладка навигации по разделам файла: `sidebar` — списком справа (умолчание, задача 24),
  // `tabs` — сверху. Переключает маленькая кнопка-символ в начале панели разделов; сохранённый
  // выбор в localStorage важнее умолчания.
  sectionLayout: 'sidebar',
  density: 'cozy',
  expanded: new Set(),
  expandedSections: new Set(),
  selected: null,
  cursor: -1,
  split: DEFAULT_SPLIT,
  history: [],
  historyIndex: -1,
};

const nodes = {
  search: document.getElementById('search'),
  statuses: document.getElementById('statuses'),
  categories: document.getElementById('categories'),
  treesMenu: document.getElementById('treesMenu'),
  branchesMenu: document.getElementById('branchesMenu'),
  treesBtn: document.getElementById('treesBtn'),
  branchesBtn: document.getElementById('branchesBtn'),
  activeTree: document.getElementById('activeTree'),
  sortBtn: document.getElementById('sortBtn'),
  sortMenu: document.getElementById('sortMenu'),
  presetsMenu: document.getElementById('presetsMenu'),
  viewMenu: document.getElementById('viewMenu'),
  viewBtn: document.getElementById('viewBtn'),
  warningsWrap: document.getElementById('warningsWrap'),
  warningsCount: document.getElementById('warningsCount'),
  warningsMenu: document.getElementById('warningsMenu'),
  brand: document.getElementById('brand'),
  counter: document.getElementById('counter'),
  density: document.getElementById('density'),
  chips: document.getElementById('chips'),
  summary: document.getElementById('summary'),
  workspace: document.getElementById('workspace'),
  splitter: document.getElementById('splitter'),
  tree: document.getElementById('tree'),
  crumbs: document.getElementById('crumbs'),
  meta: document.getElementById('meta'),
  content: document.getElementById('content'),
  copyPath: document.getElementById('copyPath'),
  openEditor: document.getElementById('openEditor'),
  toasts: document.getElementById('toasts'),
};

let tooltips = [];

// ---------- настройки ----------

restoreSettings();
applySettingsToDom();

function restoreSettings() {
  try {
    const saved = JSON.parse(localStorage.getItem(STORAGE_KEY) || 'null');
    if (!saved) {
      return;
    }

    if (Array.isArray(saved.queues)) {
      state.queues = new Set(saved.queues);
    }

    if (Array.isArray(saved.categories)) {
      state.categories = new Set(saved.categories);
    }

    if (Array.isArray(saved.trees)) {
      state.trees = new Set(saved.trees);
      state.filtersInitialized = true;
    }

    if (Array.isArray(saved.branches)) {
      state.branches = new Set(saved.branches);
      state.filtersInitialized = true;
    }

    if (typeof saved.activeOnly === 'boolean') {
      state.activeOnly = saved.activeOnly;
    }

    if (typeof saved.sortBy === 'string') {
      state.sortBy = saved.sortBy;
    }

    if (typeof saved.sortDir === 'string') {
      state.sortDir = saved.sortDir;
    }

    if (typeof saved.splitTree === 'boolean') {
      state.splitTree = saved.splitTree;
    }

    if (typeof saved.splitStatus === 'boolean') {
      state.splitStatus = saved.splitStatus;
    }

    if (saved.sectionLayout === 'tabs' || saved.sectionLayout === 'sidebar') {
      state.sectionLayout = saved.sectionLayout;
    }

    if (typeof saved.density === 'string') {
      state.density = saved.density;
    }

    if (typeof saved.split === 'number' && saved.split > 15 && saved.split < 85) {
      state.split = saved.split;
    }

    if (Array.isArray(saved.expanded)) {
      state.expanded = new Set(saved.expanded);
    }

    if (Array.isArray(saved.sections)) {
      state.expandedSections = new Set(saved.sections);
    }
  } catch {
    // Битые настройки не повод не открывать страницу.
  }
}

function persistSettings() {
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify({
      queues: [...state.queues],
      categories: state.categories ? [...state.categories] : null,
      trees: [...state.trees],
      branches: [...state.branches],
      activeOnly: state.activeOnly,
      sortBy: state.sortBy,
      sortDir: state.sortDir,
      splitTree: state.splitTree,
      splitStatus: state.splitStatus,
      sectionLayout: state.sectionLayout,
      density: state.density,
      split: state.split,
      expanded: [...state.expanded],
      sections: [...state.expandedSections],
    }));
  } catch {
    // Приватный режим браузера: настройки просто не сохранятся.
  }
}

function applySettingsToDom() {
  document.body.dataset.density = state.density;
  nodes.density.setAttribute('aria-pressed', String(state.density === 'compact'));
  nodes.density.textContent = state.density === 'compact' ? 'плотно' : 'обычно';
  nodes.activeTree.setAttribute('aria-pressed', String(state.activeOnly));
  nodes.activeTree.classList.toggle('active', state.activeOnly);
  nodes.workspace.style.setProperty('--app-list-width', state.split + '%');
}

// ---------- индекс ----------

async function loadIndex(force) {
  if (state.loading) {
    return;
  }

  state.loading = true;
  try {
    const headers = {};
    if (state.etag && !force) {
      headers['If-None-Match'] = state.etag;
    }

    let response;
    try {
      response = await fetch('/api/index', { headers, cache: 'no-store' });
    } catch (error) {
      toast(`Сервер не отвечает: ${error.message}`, 'error');
      return;
    }

    if (response.status === 304) {
      return;
    }

    if (!response.ok) {
      toast(`Индекс не прочитан: ${response.status}`, 'error');
      return;
    }

    state.index = await response.json();
    applyProjectIdentity();
    state.etag = response.headers.get('ETag');
    state.model = VM.normalize(state.index);
    prepareFilters();
    renderAll();

    if (state.selected && !fileExists(state.selected.treeId, state.selected.relativePath)) {
      nodes.meta.textContent = `Файл больше не существует: ${state.selected.relativePath}`;
      state.selected = null;
      renderContent();
    }
  } finally {
    state.loading = false;
  }
}

// Фильтры деревьев и веток — явный выбор: «ничего не выбрано» значит «ничего не показано»,
// поэтому кнопки «все» и «снять всё» работают предсказуемо (замечание автора 22.10.2026).
function applyProjectIdentity() {
  const project = state.index && state.index.project;
  if (!project) {
    return;
  }

  // Название проекта — первым: по нему отличают окна разных проектов.
  document.title = `${project} \u2014 Issues`;
  if (nodes.brand) {
    nodes.brand.textContent = `${project} \u2014 Issues`;
    nodes.brand.title = state.index.repoPath || '';
  }
}

function treeIds() {
  return state.index ? state.index.trees.map(tree => tree.id) : [];
}

function branchNames() {
  return state.index
    ? [...new Set(state.index.trees.map(tree => tree.branch).filter(Boolean))].sort()
    : [];
}

function selectAllFilters() {
  state.trees = new Set(treeIds());
  state.branches = new Set(branchNames());
}

function sameSet(left, right) {
  if (!left || !right || left.size !== right.size) {
    return false;
  }

  for (const value of left) {
    if (!right.has(value)) {
      return false;
    }
  }

  return true;
}

// При первом индексе отмечаем всё; новые деревья добавляем, если фильтр не был сужен.
// Исчезнувшие деревья и ветки убираем из выбора.
function prepareFilters() {
  const trees = treeIds();
  const branches = branchNames();

  if (!state.filtersInitialized) {
    state.trees = new Set(trees);
    state.branches = new Set(branches);
    state.filtersInitialized = true;
  } else {
    const treesWereAll = sameSet(state.trees, state.knownTrees);
    const branchesWereAll = sameSet(state.branches, state.knownBranches);
    state.trees = new Set([...state.trees].filter(id => trees.includes(id)));
    state.branches = new Set([...state.branches].filter(branch => branches.includes(branch)));
    if (treesWereAll) {
      state.trees = new Set(trees);
    }

    if (branchesWereAll) {
      state.branches = new Set(branches);
    }
  }

  state.knownTrees = new Set(trees);
  state.knownBranches = new Set(branches);
}

function filter() {
  return {
    queues: state.queues,
    categories: state.categories,
    trees: state.trees,
    branches: state.branches,
    activeOnly: state.activeOnly,
    text: state.text.trim(),
  };
}

// ---------- отрисовка ----------

function renderAll() {
  if (!state.index) {
    return;
  }

  const model = state.model;
  renderStatuses();
  renderCategories();
  renderFilterMenus(model);
  renderSortMenu();
  renderViewMenu();
  renderPresets();
  renderWarnings();
  renderChips();

  state.view = VM.buildView(model, filter(), state.sortBy, state.sortDir);
  nodes.counter.textContent = `${state.index.counter}/${state.index.maxNumber}`;
  rebuildView();
}

// Пересборка видимой части списка: фильтры, сортировка, итоговая строка и DOM.
function rebuildView() {
  state.view = VM.buildView(state.model, filter(), state.sortBy, state.sortDir);
  nodes.summary.textContent =
    `показано ${state.view.shown} из ${state.view.total} задач · деревьев ${state.index.trees.length}`
    + (state.index.warnings.length ? ` · предупреждений ${state.index.warnings.length}` : '');
  renderTree();
}

function renderStatuses() {
  const counts = state.model ? VM.countByQueue(state.model) : new Map();
  nodes.statuses.replaceChildren();
  for (const meta of VM.QUEUES) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'status-chip ' + (state.queues.has(meta.name) ? 'is-on' : 'is-off');
    button.textContent = meta.short;
    button.setAttribute('aria-pressed', String(state.queues.has(meta.name)));
    button.dataset.tooltip = `${meta.name} · ${counts.get(meta.name) || 0}`;
    button.addEventListener('click', () => {
      if (state.queues.has(meta.name)) {
        state.queues.delete(meta.name);
      } else {
        state.queues.add(meta.name);
      }

      changedSettings();
    });
    nodes.statuses.append(button);
  }

  initTooltips(nodes.statuses);
}

// Категории задач — тот же мультивыбор, что и у очередей: состояние null — выбраны все.
function renderCategories() {
  const counts = state.model ? VM.countByCategory(state.model) : new Map();
  const selected = state.categories ?? new Set(VM.CATEGORIES);
  nodes.categories.replaceChildren();
  for (const name of VM.CATEGORIES) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'status-chip ' + (selected.has(name) ? 'is-on' : 'is-off');
    button.textContent = name;
    button.setAttribute('aria-pressed', String(selected.has(name)));
    button.dataset.tooltip = `${name} — ${counts.get(name) || 0}`;
    button.addEventListener('click', () => {
      const next = new Set(selected);
      if (next.has(name)) {
        next.delete(name);
      } else {
        next.add(name);
      }

      state.categories = next;
      changedSettings();
    });
    nodes.categories.append(button);
  }

  const all = document.createElement('button');
  all.type = 'button';
  all.className = 'btn btn-sm btn-outline-info py-0';
  all.textContent = 'все';
  all.title = 'Показать все категории';
  all.addEventListener('click', () => {
    state.categories = null;
    changedSettings();
  });
  nodes.categories.append(all);

  const none = document.createElement('button');
  none.type = 'button';
  none.className = 'btn btn-sm btn-outline-secondary py-0';
  none.textContent = '∅';
  none.title = 'Снять все категории';
  none.addEventListener('click', () => {
    state.categories = new Set();
    changedSettings();
  });
  nodes.categories.append(none);
  initTooltips(nodes.categories);
}

function renderFilterMenus(model) {
  const counts = VM.countByTreeAndBranch(model, state.queues);
  renderCheckMenu(nodes.treesMenu, nodes.treesBtn, 'деревья',
    state.index.trees.map(tree => ({
      value: tree.id,
      label: tree.id + (tree.isDefault ? ' (основное)' : ''),
      hint: tree.branch || '',
      count: counts.trees.get(tree.id) || 0,
    })), state.trees);

  const branches = [...new Set(state.index.trees.map(tree => tree.branch).filter(Boolean))].sort();
  renderCheckMenu(nodes.branchesMenu, nodes.branchesBtn, 'ветки',
    branches.map(branch => ({ value: branch, label: branch, hint: '', count: counts.branches.get(branch) || 0 })),
    state.branches);
}

function renderCheckMenu(menu, button, title, items, selectedSet) {
  menu.replaceChildren();
  if (items.length === 0) {
    const empty = document.createElement('div');
    empty.className = 'text-secondary small';
    empty.textContent = 'нет данных';
    menu.append(empty);
    button.textContent = title;
    return;
  }

  const head = document.createElement('div');
  head.className = 'd-flex align-items-center gap-2 mb-1';

  const all = document.createElement('button');
  all.type = 'button';
  all.className = 'btn btn-sm btn-outline-info py-0';
  all.textContent = 'все';
  all.addEventListener('click', () => {
    for (const item of items) {
      selectedSet.add(item.value);
    }

    changedSettings();
  });
  head.append(all);

  const none = document.createElement('button');
  none.type = 'button';
  none.className = 'btn btn-sm btn-outline-secondary py-0';
  none.textContent = 'снять всё';
  none.addEventListener('click', () => {
    selectedSet.clear();
    changedSettings();
  });
  head.append(none);

  const note = document.createElement('span');
  note.className = 'text-secondary small ms-auto';
  note.textContent = `${selectedSet.size} из ${items.length}`;
  head.append(note);
  menu.append(head);

  for (const item of items) {
    const label = document.createElement('label');
    label.className = 'form-check d-flex align-items-center gap-2';
    const input = document.createElement('input');
    input.type = 'checkbox';
    input.className = 'form-check-input mt-0';
    input.checked = selectedSet.has(item.value);
    input.addEventListener('change', () => {
      if (input.checked) {
        selectedSet.add(item.value);
      } else {
        selectedSet.delete(item.value);
      }

      changedSettings();
    });
    label.append(input);

    const text = document.createElement('span');
    text.className = 'form-check-label text-truncate';
    text.textContent = item.label;
    if (item.hint) {
      text.title = item.hint;
    }

    label.append(text);

    const count = document.createElement('span');
    count.className = 'filter-count ms-auto';
    count.textContent = String(item.count);
    label.append(count);
    menu.append(label);
  }

  button.textContent = `${title} ${selectedSet.size}/${items.length}`;
  button.classList.toggle('active', selectedSet.size !== items.length);
}

// Короткие подписи на кнопке: полные названия остаются в пунктах меню.
const SORT_SHORT = { number: 'по номеру', date: 'по дате', status: 'по статусу' };

function renderSortMenu() {
  nodes.sortMenu.replaceChildren();
  for (const item of VM.SORTS) {
    const li = document.createElement('li');
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'dropdown-item d-flex align-items-center gap-2';
    button.textContent = item.title;
    const active = state.sortBy === item.name;
    if (active) {
      const mark = document.createElement('span');
      mark.className = 'ms-auto text-secondary';
      mark.textContent = state.sortDir === 'asc' ? '↑' : '↓';
      button.append(mark);
    }

    button.classList.toggle('active', active);
    button.addEventListener('click', () => {
      if (state.sortBy === item.name) {
        state.sortDir = state.sortDir === 'asc' ? 'desc' : 'asc';
      } else {
        state.sortBy = item.name;
        state.sortDir = item.dir;
      }

      changedSettings();
    });
    li.append(button);
    nodes.sortMenu.append(li);
  }

  nodes.sortBtn.textContent = `${SORT_SHORT[state.sortBy] || 'по номеру'} ${state.sortDir === 'asc' ? '↑' : '↓'}`;
}

// Слои раскладки вхождений внутри раскрытой задачи: по дереву и по очереди (требования 189).
function renderViewMenu() {
  nodes.viewMenu.replaceChildren();
  const items = [
    { name: 'splitTree', title: 'по деревьям', value: () => state.splitTree },
    { name: 'splitStatus', title: 'по статусам', value: () => state.splitStatus },
  ];

  for (const item of items) {
    const label = document.createElement('label');
    label.className = 'form-check d-flex align-items-center gap-2';
    const input = document.createElement('input');
    input.type = 'checkbox';
    input.className = 'form-check-input mt-0';
    input.checked = item.value();
    input.addEventListener('change', () => {
      if (item.name === 'splitTree') {
        state.splitTree = input.checked;
      } else {
        state.splitStatus = input.checked;
      }

      changedSettings();
    });
    label.append(input);
    const text = document.createElement('span');
    text.className = 'form-check-label';
    text.textContent = item.title;
    label.append(text);
    nodes.viewMenu.append(label);
  }

  nodes.viewBtn.textContent = 'группы';
  nodes.viewBtn.classList.toggle('active', state.splitTree || state.splitStatus);
}

const PRESETS = [
  {
    name: 'В работе',
    apply() {
      state.queues = new Set(['In Progress', 'Review']);
      state.activeOnly = true;
      state.trees.clear();
      state.branches.clear();
      state.sortBy = 'status';
      state.sortDir = 'asc';
    },
  },
  {
    name: 'Свежие изменения',
    apply() {
      state.queues = new Set(['Backlog', 'Immediately', 'In Progress', 'Review']);
      state.activeOnly = false;
      state.sortBy = 'date';
      state.sortDir = 'desc';
    },
  },
  {
    name: 'Всё',
    apply() {
      state.queues = new Set(VM.QUEUES.map(item => item.name));
      state.activeOnly = false;
      state.trees.clear();
      state.branches.clear();
      state.sortBy = 'number';
      state.sortDir = 'asc';
    },
  },
];

function renderPresets() {
  nodes.presetsMenu.replaceChildren();
  for (const preset of PRESETS) {
    const li = document.createElement('li');
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'dropdown-item';
    button.textContent = preset.name;
    button.addEventListener('click', () => {
      preset.apply();
      changedSettings();
    });
    li.append(button);
    nodes.presetsMenu.append(li);
  }
}

function renderWarnings() {
  const warnings = state.index.warnings || [];
  nodes.warningsWrap.hidden = warnings.length === 0;
  nodes.warningsCount.textContent = String(warnings.length);
  nodes.warningsMenu.replaceChildren();
  for (const warning of warnings) {
    const row = document.createElement('div');
    row.className = 'warning';
    const where = [warning.issue, warning.tree, warning.path].filter(Boolean).join(' · ');
    row.textContent = (where ? where + ' — ' : '') + warning.message;
    nodes.warningsMenu.append(row);
  }
}

function renderChips() {
  nodes.chips.replaceChildren();
  const add = (label, clear) => {
    const chip = document.createElement('button');
    chip.type = 'button';
    chip.className = 'chip';
    chip.title = 'Убрать фильтр';
    const text = document.createElement('span');
    text.textContent = label;
    const cross = document.createElement('span');
    cross.className = 'chip-x';
    cross.textContent = '×';
    chip.append(text, cross);
    chip.addEventListener('click', () => {
      clear();
      changedSettings();
    });
    nodes.chips.append(chip);
  };

  if (state.activeOnly) {
    add('только со своим worktree', () => { state.activeOnly = false; });
  }

  if (state.categories && state.categories.size !== VM.CATEGORIES.length) {
    add(`категорий: ${state.categories.size}/${VM.CATEGORIES.length}`, () => {
      state.categories = null;
    });
  }

  if (state.trees.size !== treeIds().length) {
    add(`деревьев: ${state.trees.size}/${treeIds().length}`, () => {
      state.trees = new Set(treeIds());
    });
  }

  if (state.branches.size !== branchNames().length) {
    add(`веток: ${state.branches.size}/${branchNames().length}`, () => {
      state.branches = new Set(branchNames());
    });
  }

  if (state.text.trim()) {
    add(`поиск: ${state.text.trim()}`, () => {
      state.text = '';
      nodes.search.value = '';
    });
  }
}

function changedSettings() {
  persistSettings();
  applySettingsToDom();
  renderAll();
}

// ---------- дерево ----------

function renderTree() {
  if (!state.view) {
    return;
  }

  disposeTooltips();
  const scroll = nodes.tree.scrollTop;
  const focused = document.activeElement && document.activeElement.closest('.node-head');
  const focusIndex = focused ? Number(focused.dataset.index) : state.cursor;

  state.rows = [];
  const fragment = document.createDocumentFragment();

  if (state.view.roots.length === 0) {
    const empty = document.createElement('div');
    empty.className = 'empty';
    empty.textContent = 'Ничего не найдено: проверьте поиск, статусы и фильтры деревьев.';
    fragment.append(empty);
  }

  appendSections(fragment, 0);

  nodes.tree.replaceChildren(fragment);
  nodes.tree.scrollTop = scroll;
  state.cursor = focusIndex >= 0 && focusIndex < state.rows.length ? focusIndex : -1;
  if (state.cursor >= 0 && focused) {
    state.rows[state.cursor].head.focus({ preventScroll: true });
  }

  initTooltips(nodes.tree);
  initTooltips(nodes.statuses);
  renderContent();
}

// Разделы списка: раскладку считает модель (`VM.sectionize`), здесь только отрисовка.
// Во время поиска разделы раскрываются сами — иначе найденная задача остаётся спрятанной.
function appendSections(container, depth) {
  const sections = VM.sections(state.view, {
    status: state.splitStatus,
    tree: state.splitTree,
    treeOrder: treeIds(),
  });

  if (sections.length === 0) {
    for (const item of state.view.roots) {
      container.append(nodeElement(item, depth));
    }

    return;
  }

  appendSectionList(container, sections, depth, state.text.trim().length > 0);
}

function appendSectionList(container, sections, depth, forceOpen) {
  for (const section of sections) {
    const status = section.kind === 'status' ? VM.queueMeta(section.name) : null;
    const title = section.kind === 'status' ? section.name : section.treeId;
    const detail = section.kind === 'tree' ? branchOfTree(section.treeId) : '';
    container.append(sectionElement(title, section.count, depth, section.key,
      status ? status.cls : '', { detail }));

    if (!forceOpen && !state.expandedSections.has(section.key)) {
      continue;
    }

    if (section.trees) {
      appendSectionList(container, section.trees, depth + 1, forceOpen);
      continue;
    }

    for (const entry of section.entries) {
      container.append(nodeElement(entry.root, depth + 1, { childrenMap: entry.childrenMap }));
    }
  }
}

function branchOfTree(treeId) {
  const tree = VM.treeById(state.index, treeId);
  return tree && tree.branch ? tree.branch : '';
}

function sectionElement(text, count, depth, key, cls, options) {
  const opts = options || {};
  const collapsible = opts.collapsible !== false;
  const expanded = collapsible && state.expandedSections.has(key);
  const row = document.createElement('div');
  row.className = 'section';
  if (opts.detail) {
    row.classList.add('section-tree');
  }

  row.style.setProperty('--depth', String(depth));
  row.tabIndex = -1;
  row.dataset.section = key;
  row.setAttribute('role', 'treeitem');
  if (collapsible) {
    row.setAttribute('aria-expanded', String(expanded));
  }

  if (cls) {
    // Цвет раздела — цвет статуса; у разделов по дереву это вторичный серый.
    row.classList.add('text-' + cls);
  }

  const caret = document.createElement('span');
  caret.className = 'caret' + (collapsible ? '' : ' is-empty');
  caret.textContent = expanded ? '▾' : '▸';
  row.append(caret);

  const title = document.createElement('span');
  title.className = 'section-title';
  title.textContent = text;
  row.append(title);

  if (opts.detail) {
    const detail = document.createElement('span');
    detail.className = 'section-detail';
    detail.textContent = opts.detail;
    row.append(detail);
  }

  const badge = document.createElement('span');
  badge.className = `badge section-count text-bg-${cls || 'secondary'}`;
  badge.textContent = String(count);
  row.append(badge);

  if (collapsible) {
    const entry = { type: 'section', key, expandable: true, expanded, head: row };
    row.dataset.index = String(state.rows.length);
    state.rows.push(entry);
    row.addEventListener('click', () => toggleSection(key));
  }

  return row;
}

function toggleSection(key) {
  if (state.expandedSections.has(key)) {
    state.expandedSections.delete(key);
  } else {
    state.expandedSections.add(key);
  }

  persistSettings();
  renderTree();
}

function nodeElement(item, depth, options) {
  const issue = item.issue;
  const childrenMap = options && options.childrenMap ? options.childrenMap : state.view.children;
  const childItems = childrenMap.get(issue.id) || [];
  // В режиме «своё дерево» файлы задачи не показываем: клик по задаче сразу открывает её файл
  // из собственного worktree (решение автора 22.10.2026).
  const showFiles = !state.activeOnly;
  const hasBody = (showFiles && (item.occurrences.length > 0 || item.materials.length > 0))
    || childItems.length > 0;
  const expanded = state.expanded.has(issue.id);

  const node = document.createElement('div');
  node.className = 'node node-task';
  node.dataset.depth = String(depth);
  node.style.setProperty('--depth', String(depth));
  node.setAttribute('role', 'treeitem');
  node.setAttribute('aria-level', String(depth + 1));
  node.setAttribute('aria-expanded', String(hasBody ? expanded : false));
  node.id = 'task-' + issue.id.replace(/\./g, '-');
  if (isSelectedIssue(issue, item.occurrences)) {
    node.classList.add('is-selected');
  }

  const row = {
    type: 'task',
    issue,
    occurrences: item.occurrences,
    materials: item.materials,
    expandable: hasBody,
    expanded,
    depth,
    node,
    head: null,
  };

  const head = document.createElement('div');
  head.className = 'node-head';
  head.tabIndex = -1;
  head.dataset.index = String(state.rows.length);
  state.rows.push(row);
  row.head = head;

  const caret = document.createElement('span');
  caret.className = 'caret' + (hasBody ? '' : ' is-empty');
  caret.textContent = expanded ? '▾' : '▸';
  caret.title = hasBody ? (expanded ? 'Свернуть (←)' : 'Развернуть (→)') : '';
  caret.addEventListener('click', event => {
    event.stopPropagation();
    if (hasBody) {
      toggleExpanded(issue.id);
    }
  });
  head.append(caret);

  const id = document.createElement('span');
  id.className = 'node-id';
  id.textContent = VM.displayNumber(issue);
  head.append(id);

  const title = document.createElement('span');
  title.className = 'node-title';
  title.textContent = VM.displayTitle(issue);
  title.title = issue.title;
  head.append(title);

  head.append(issueBadges(item));

  const date = document.createElement('span');
  date.className = 'node-date';
  date.dataset.time = String(issue.date || '');
  date.textContent = formatRelative(issue.date);
  if (issue.date) {
    date.title = new Date(issue.date).toLocaleString('ru-RU');
  }

  head.append(date);

  head.addEventListener('click', () => {
    selectIssue(issue, item.occurrences, item.materials);
    // В режиме «своё дерево» клик только открывает файл: раскрытие — кареткой или стрелкой.
    if (hasBody && !expanded && !state.activeOnly) {
      toggleExpanded(issue.id);
    }
  });
  head.addEventListener('dblclick', () => {
    const target = firstTarget(issue, item.occurrences, item.materials);
    if (target) {
      selectFile(target);
      openInEditorOrToast(target.treeId, 'Issues/' + target.relativePath);
    }
  });

  node.append(head);

  if (hasBody && expanded) {
    renderBody(item, depth + 1, node, options);
  }

  return node;
}

function renderBody(item, depth, node, options) {
  const { occurrences, materials } = item;

  if (!state.activeOnly && occurrences.length > 0) {
    if (state.splitTree && state.splitStatus) {
      for (const [treeKey, treeOccurrences] of groupBy(occurrences, treeGroupKey)) {
        node.append(groupElement(treeGroupLabel(treeKey), depth));
        for (const [queue, list] of groupBy(treeOccurrences, occurrence => occurrence.queue, VM.queueRank)) {
          node.append(groupElement(queue, depth + 1, VM.queueMeta(queue).cls));
          for (const occurrence of list) {
            node.append(occurrenceElement(item.issue, occurrence, depth + 2, { hideQueue: true, hideTree: true }));
          }
        }
      }
    } else if (state.splitTree) {
      for (const [treeKey, list] of groupBy(occurrences, treeGroupKey)) {
        node.append(groupElement(treeGroupLabel(treeKey), depth));
        for (const occurrence of list) {
          node.append(occurrenceElement(item.issue, occurrence, depth + 1, { hideTree: true }));
        }
      }
    } else if (state.splitStatus) {
      for (const [queue, list] of groupBy(occurrences, occurrence => occurrence.queue, VM.queueRank)) {
        node.append(groupElement(queue, depth, VM.queueMeta(queue).cls));
        for (const occurrence of list) {
          node.append(occurrenceElement(item.issue, occurrence, depth + 1, { hideQueue: true }));
        }
      }
    } else {
      for (const occurrence of occurrences) {
        node.append(occurrenceElement(item.issue, occurrence, depth));
      }
    }
  }

  if (!state.activeOnly) {
    for (const material of materials) {
      node.append(materialElement(item.issue, material, depth));
    }
  }

  const childrenMap = options && options.childrenMap ? options.childrenMap : state.view.children;
  for (const child of childrenMap.get(item.issue.id) || []) {
    node.append(nodeElement(child, depth, options));
  }
}

function occurrenceElement(issue, occurrence, depth, options) {
  const row = occurrenceRow(issue, occurrence, occurrence.trees[0], depth, 'node-file', options);
  row.head.dataset.queue = occurrence.queue;
  return row.node;
}

// Вхождение, один в один лежащее в нескольких деревьях, — одна строка с бейджем «деревьев N».
function occurrenceRow(issue, occurrence, tree, depth, extraClass, options) {
  const opts = options || {};
  const node = document.createElement('div');
  node.className = 'node ' + (extraClass || 'node-file');
  node.dataset.depth = String(depth);
  node.style.setProperty('--depth', String(depth));
  node.setAttribute('role', 'treeitem');
  node.setAttribute('aria-level', String(depth + 1));

  const head = document.createElement('div');
  head.className = 'node-head';
  head.tabIndex = -1;
  head.dataset.index = String(state.rows.length);

  const file = { treeId: tree.treeId, relativePath: tree.relativePath };
  const row = {
    type: 'file',
    issue,
    file,
    depth,
    node,
    head,
  };
  state.rows.push(row);

  if (isSelectedFile(file.treeId, file.relativePath)) {
    node.classList.add('is-selected');
  }

  const caret = document.createElement('span');
  caret.className = 'caret is-empty';
  head.append(caret);

  const title = document.createElement('span');
  title.className = 'node-title';
  // Имя файла совпадает с заголовком задачи — в строке достаточно пометки «файл»; полный путь в подсказке.
  title.textContent = opts.label || 'файл';
  title.title = occurrence.trees.map(item => `${item.treeId} · ${item.branch || '—'} · ${item.relativePath}`).join('\n');
  head.append(title);

  const badges = document.createElement('span');
  badges.className = 'badges';
  if (!opts.hideQueue) {
    badges.append(queueBadge(occurrence.queue));
  }

  if (!opts.hideTree) {
    // Дерево видно всегда, когда строки не сгруппированы: иначе непонятно, откуда взят файл.
    const badge = document.createElement('span');
    badge.className = 'badge-tree';
    badge.textContent = tree.treeId;
    badge.dataset.tooltip = occurrence.trees.map(item => `${item.treeId} · ${item.branch || '—'}`).join('\n');
    badges.append(badge);
    if (occurrence.trees.length > 1) {
      const more = document.createElement('span');
      more.className = 'badge-tree';
      more.textContent = `+${occurrence.trees.length - 1}`;
      more.dataset.tooltip = occurrence.trees.slice(1)
        .map(item => `${item.treeId} · ${item.branch || '—'}`).join('\n');
      badges.append(more);
    }
  }

  if (occurrence.isDirty) {
    const badge = document.createElement('span');
    badge.className = 'badge-tree badge-dirty';
    badge.textContent = 'правки';
    badge.dataset.tooltip = 'В файле есть незакоммиченные изменения';
    badges.append(badge);
  }

  head.append(badges);

  const date = document.createElement('span');
  date.className = 'node-date';
  date.dataset.time = String(Date.parse(occurrence.modifiedAt) || '');
  date.textContent = formatRelative(occurrence.modifiedAt);
  date.title = new Date(occurrence.modifiedAt).toLocaleString('ru-RU');
  head.append(date);

  head.addEventListener('click', () => selectFile(file));
  head.addEventListener('dblclick', () => {
    selectFile(file);
    openInEditorOrToast(file.treeId, 'Issues/' + file.relativePath);
  });

  node.append(head);
  return row;
}

function materialElement(issue, material, depth) {
  const occurrence = {
    queue: material.queue,
    hash: material.hash || '',
    modifiedAt: material.modifiedAt,
    isDirty: false,
    trees: [material],
  };
  const row = occurrenceRow(issue, occurrence, material, depth, 'node-file',
    { label: fileName(material.relativePath) });
  row.node.classList.add('node-material');
  const badges = row.head.querySelector('.badges');
  const kind = document.createElement('span');
  kind.className = 'badge-tree';
  kind.textContent = 'материал';
  badges.prepend(kind);
  return row.node;
}

function groupElement(text, depth, cls) {
  const row = document.createElement('div');
  row.className = 'group';
  row.style.setProperty('--depth', String(depth));
  row.textContent = text;
  if (cls) {
    row.classList.add('text-' + cls);
  }

  return row;
}

function issueBadges(item) {
  const issue = item.issue;
  const badges = document.createElement('span');
  badges.className = 'badges';

  // Статусы в строке: у подзадачи один, у головной задачи — свои и подзадач (см. VM.statusBadges).
  for (const queue of VM.statusBadges(item, state.view)) {
    badges.append(queueBadge(queue));
  }

  const activeTrees = (state.model.active.get(VM.rootNumberOf(issue.id)) || []);
  if (activeTrees.length > 0) {
    const badge = document.createElement('span');
    badge.className = 'badge-tree';
    badge.textContent = 'WT';
    badge.dataset.tooltip = activeTrees.map(tree => tree.id).join('\n');
    badges.append(badge);
  }

  return badges;
}

function queueBadge(queue) {
  const meta = VM.queueMeta(queue);
  const badge = document.createElement('span');
  badge.className = `badge badge-queue text-bg-${meta.cls}`;
  badge.textContent = meta.short;
  badge.dataset.tooltip = meta.name;
  return badge;
}

function groupBy(items, keyFn, rankFn) {
  const groups = new Map();
  for (const item of items) {
    const key = keyFn(item);
    const list = groups.get(key) || [];
    list.push(item);
    groups.set(key, list);
  }

  const entries = [...groups.entries()];
  if (rankFn) {
    entries.sort((left, right) => rankFn(left[0]) - rankFn(right[0]));
  }

  return entries;
}

// Ключ группировки по дереву: вхождение, лежащее в нескольких деревьях одним файлом, попадает
// в группу «несколько деревьев», чтобы не дублировать строку.
function treeGroupKey(occurrence) {
  return occurrence.trees.length === 1 ? occurrence.trees[0].treeId : '*multi*';
}

function treeGroupLabel(key) {
  if (key === '*multi*') {
    return 'несколько деревьев';
  }

  const tree = VM.treeById(state.index, key);
  return tree ? `${key} · ${tree.branch || '—'}` : key;
}

// ---------- выбор и раскрытие ----------

function toggleExpanded(issueId) {
  if (state.expanded.has(issueId)) {
    state.expanded.delete(issueId);
  } else {
    state.expanded.add(issueId);
  }

  persistSettings();
  renderTree();
}

function selectIssue(issue, occurrences, materials) {
  const target = firstTarget(issue, occurrences, materials);
  if (target) {
    selectFile(target, issue.id);
    return;
  }

  rememberIssue(issue.id);
}

// Цель открытия: в режиме «своё дерево» — файл именно из worktree задачи, иначе первое вхождение.
function firstTarget(issue, occurrences, materials) {
  if (state.activeOnly && issue) {
    const own = (state.model.active.get(VM.rootNumberOf(issue.id)) || [])[0];
    if (own) {
      for (const occurrence of occurrences) {
        const match = occurrence.trees.find(item => item.treeId === own.id);
        if (match) {
          return { treeId: match.treeId, relativePath: match.relativePath };
        }
      }
    }
  }

  if (occurrences.length > 0) {
    const tree = occurrences[0].trees[0];
    return { treeId: tree.treeId, relativePath: tree.relativePath };
  }

  if (materials.length > 0) {
    return { treeId: materials[0].treeId, relativePath: materials[0].relativePath };
  }

  return null;
}

function selectFile(file, issueId) {
  state.selected = { treeId: file.treeId, relativePath: file.relativePath };
  const id = issueId || issueOf(file);
  rememberIssue(id);
  markSelection();
  openFile(file.treeId, file.relativePath);
}

function issueOf(file) {
  if (!state.index) {
    return null;
  }

  for (const issue of state.index.issues) {
    if (issue.occurrences.some(item => item.treeId === file.treeId && item.relativePath === file.relativePath)
      || issue.materials.some(item => item.treeId === file.treeId && item.relativePath === file.relativePath)) {
      return issue.id;
    }
  }

  return null;
}

function isSelectedFile(treeId, relativePath) {
  return state.selected
    && state.selected.treeId === treeId && state.selected.relativePath === relativePath;
}

function isSelectedIssue(issue, occurrences) {
  if (!state.selected) {
    return false;
  }

  if (state.selected.issueId === issue.id) {
    return true;
  }

  return occurrences.some(occurrence => occurrence.trees.some(tree =>
    tree.treeId === state.selected.treeId && tree.relativePath === state.selected.relativePath));
}

function markSelection() {
  for (const element of nodes.tree.querySelectorAll('.node.is-selected')) {
    element.classList.remove('is-selected');
  }

  if (!state.selected) {
    return;
  }

  for (const row of state.rows) {
    if (row.type === 'section') {
      continue;
    }

    const match = row.type === 'file'
      ? isSelectedFile(row.file.treeId, row.file.relativePath)
      : isSelectedIssue(row.issue, row.occurrences);
    if (match) {
      row.node.classList.add('is-selected');
      if (row.type === 'task') {
        break;
      }
    }
  }
}

function rememberIssue(issueId) {
  if (!issueId) {
    return;
  }

  if (state.selected) {
    state.selected.issueId = issueId;
  }

  const current = state.history[state.historyIndex];
  if (current === issueId) {
    return;
  }

  state.history = state.history.slice(0, state.historyIndex + 1);
  state.history.push(issueId);
  state.historyIndex = state.history.length - 1;
  if (state.history.length > 100) {
    state.history.shift();
    state.historyIndex -= 1;
  }

  // Адрес обновляет renderContent: он знает выбранный раздел файла.
}

function goHistory(step) {
  const next = state.historyIndex + step;
  if (next < 0 || next >= state.history.length) {
    return;
  }

  state.historyIndex = next;
  openIssue(state.history[next]);
}

// Открытие задачи по номеру: используется ссылкой `#189.5` и историей переходов.
function openIssue(issueId) {
  if (!state.model || !issueId) {
    return null;
  }

  const issue = state.model.issues.get(issueId);
  if (!issue) {
    return null;
  }

  const parts = issueId.split('.');
  for (let index = 1; index < parts.length; index += 1) {
    state.expanded.add(parts.slice(0, index).join('.'));
  }

  state.expanded.add(issueId);
  persistSettings();

  let item = {
    issue,
    occurrences: VM.visibleOccurrences(issue, filter()),
    materials: VM.visibleMaterials(issue, filter()),
  };
  if (item.occurrences.length === 0 && item.materials.length === 0) {
    // Задача скрыта фильтрами: снимаем ограничения по деревьям и ветками, её очереди включаем.
    selectAllFilters();
    for (const occurrence of issue.occurrences) {
      state.queues.add(occurrence.queue);
    }

    applySettingsToDom();
    item = {
      issue,
      occurrences: VM.visibleOccurrences(issue, filter()),
      materials: VM.visibleMaterials(issue, filter()),
    };
  }

  persistSettings();
  // Разделы по умолчанию свёрнуты — раскрываем те, в которые попадает задача из ссылки.
  const rank = item.occurrences.reduce((min, occurrence) =>
    Math.min(min, VM.queueRank(occurrence.queue)), VM.QUEUES.length + 1);
  const treeId = item.occurrences.length > 0
    ? item.occurrences[0].trees[0].treeId
    : (item.materials.length > 0 ? item.materials[0].treeId : '—');
  if (state.splitStatus) {
    state.expandedSections.add('s:' + rank);
  }

  if (state.splitTree) {
    state.expandedSections.add((state.splitStatus ? 's:' + rank + '|' : '') + 't:' + treeId);
  }

  persistSettings();
  renderAll();

  const row = state.rows.find(candidate => candidate.type === 'task' && candidate.issue.id === issueId);
  if (row) {
    state.cursor = Number(row.head.dataset.index);
    row.node.scrollIntoView({ block: 'center' });
    row.head.focus({ preventScroll: true });
  }

  selectIssue(issue, item.occurrences, item.materials);
  return issue;
}

// ---------- файл в правой панели ----------

async function openFile(treeId, relativePath) {
  const path = 'Issues/' + relativePath;
  const url = `/api/file?tree=${encodeURIComponent(treeId)}&path=${encodeURIComponent(path)}`;

  let response;
  try {
    response = await fetch(url, { cache: 'no-store' });
  } catch (error) {
    toast(`Сервер не отвечает: ${error.message}`, 'error');
    return;
  }

  if (!response.ok) {
    const error = await response.json().catch(() => ({ error: String(response.status) }));
    nodes.meta.textContent = `Не прочитано: ${error.error}`;
    state.current = null;
    renderContent();
    return;
  }

  state.current = await response.json();
  const tree = VM.treeById(state.index, state.current.tree);
  const entry = fileEntry(treeId, relativePath);
  const queue = entry && entry.queue ? entry.queue : '';
  const issueId = state.selected && state.selected.issueId;

  // Заголовок — только «где мы»: номер, очередь, дерево и ветка. Имя файла и путь дублировали бы
  // заголовок задачи, поэтому путь живёт в подсказке.
  nodes.crumbs.replaceChildren();
  const appendCrumb = element => {
    if (nodes.crumbs.childNodes.length > 0) {
      const sep = document.createElement('span');
      sep.className = 'crumb-sep';
      sep.textContent = '›';
      nodes.crumbs.append(sep);
    }

    nodes.crumbs.append(element);
  };

  if (issueId) {
    const issue = state.model && state.model.issues.get(issueId);
    const span = document.createElement('span');
    span.className = 'crumb-issue';
    span.textContent = issue ? VM.displayNumber(issue) : issueId;
    appendCrumb(span);
  }

  if (queue) {
    const badge = document.createElement('span');
    badge.className = `badge text-bg-${VM.queueMeta(queue).cls}`;
    badge.textContent = queue;
    appendCrumb(badge);
  }

  // Дерево — тот же бейдж, что «WT» в строке: префикс «WT: » говорит, что это рабочее дерево,
  // а цвет текста и рамки остаётся цветом заголовка (задача 203).
  const treeSpan = document.createElement('span');
  treeSpan.className = 'badge-tree crumb-tree';
  treeSpan.textContent = `WT: ${treeId}`;
  treeSpan.title = treeId;
  appendCrumb(treeSpan);

  if (tree && tree.branch) {
    const branch = document.createElement('span');
    branch.className = 'crumb-branch';
    branch.textContent = tree.branch;
    appendCrumb(branch);
  }

  nodes.crumbs.title = state.current.path;

  const modifiedAt = new Date(state.current.modifiedAt).toLocaleString('ru-RU');
  nodes.meta.replaceChildren();
  const changed = document.createElement('span');
  changed.textContent = `изменён ${modifiedAt}`;
  const gap = document.createElement('span');
  gap.className = 'crumb-sep';
  gap.textContent = '·';
  const sha = document.createElement('span');
  sha.className = 'crumb-sha';
  sha.textContent = `SHA-256 ${state.current.hash.slice(0, 12)}…`;
  nodes.meta.append(changed, gap, sha);
  nodes.meta.title = state.current.path + '\n' + state.current.hash;
  renderContent();
}

function renderContent() {
  nodes.openEditor.disabled = !state.current;
  nodes.copyPath.disabled = !state.current;
  if (!state.current) {
    nodes.content.replaceChildren();
    return;
  }

  const sections = state.current.sections || [];
  const header = document.createElement('div');
  header.className = 'doc-header';
  header.innerHTML = state.current.headerHtml || '';

  if (sections.length === 0) {
    nodes.content.replaceChildren(header);
    nodes.content.classList.remove('doc-all');
    highlightCode();
    updateLocationHash('');
    return;
  }

  const activeSlug = activeSectionSlug(sections);
  const nav = buildSectionNav(sections, activeSlug);
  const panels = buildSectionPanels(sections, activeSlug);

  nodes.content.replaceChildren();
  nodes.content.classList.toggle('doc-all', activeSlug === ALL_SECTIONS);
  if (state.sectionLayout === 'sidebar') {
    const body = document.createElement('div');
    body.className = 'doc-body';
    const main = document.createElement('div');
    main.className = 'doc-main';
    main.append(header, panels);
    body.append(main, nav);
    nodes.content.append(body);
  } else {
    nodes.content.append(header);
    const top = document.createElement('div');
    top.className = 'doc-top';
    top.append(nav);
    const subtabs = buildSubTabs(sections, activeSlug);
    if (subtabs) {
      top.append(subtabs);
    }

    nodes.content.append(top, panels);
  }

  highlightCode();
  updateLocationHash(activeSlug);
}

// Подсветка блоков кода: один раз на блок, после каждой перерисовки содержимого.
// Повторный вызов не оборачивает токены заново — Highlight.js помечает обработанный код
// атрибутом data-highlighted. Блоки без языка распознаются автоматически, `language-text`
// остаётся без раскраски: это зарегистрированный plaintext.
function highlightCode() {
  if (typeof hljs === 'undefined') {
    return;
  }

  for (const block of nodes.content.querySelectorAll('pre code')) {
    if (block.dataset.highlighted) {
      continue;
    }

    const declared = [...block.classList].find(name => name.startsWith('language-'));
    const language = declared ? declared.slice('language-'.length) : '';
    if (language && !hljs.getLanguage(language)) {
      continue;
    }

    hljs.highlightElement(block);
  }
}

function activeSectionSlug(sections) {
  const { issueId, section } = VM.parseLocationHash(window.location.hash);
  const currentId = state.selected && state.selected.issueId;
  if (issueId === currentId && section) {
    if (section === ALL_SECTIONS) {
      return ALL_SECTIONS;
    }

    const match = sections.find(item => item.slug === section);
    if (match) {
      return match.slug;
    }
  }

  return ALL_SECTIONS;
}

function buildSectionNav(sections, activeSlug) {
  const tabs = state.sectionLayout === 'tabs';
  const nav = document.createElement(tabs ? 'div' : 'aside');
  nav.className = tabs ? 'doc-tabs' : 'doc-side';
  nav.setAttribute('aria-label', 'Разделы задачи');
  if (tabs) {
    nav.setAttribute('role', 'tablist');
  }

  const list = tabs ? nav : nav.appendChild(document.createElement('nav'));
  if (!tabs) {
    list.className = 'doc-nav';
  }

  const appendButton = (slug, title, extraClass, controls) => {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = (tabs ? 'doc-tab' : 'doc-nav-item') + (extraClass ? ' ' + extraClass : '');
    button.textContent = title;
    button.dataset.section = slug;
    const selected = slug === activeSlug;
    if (tabs) {
      button.id = 'doc-tab-' + slug;
      button.setAttribute('role', 'tab');
      if (controls) {
        button.setAttribute('aria-controls', controls);
      }

      button.tabIndex = selected ? 0 : -1;
    } else {
      button.setAttribute('aria-current', selected ? 'true' : 'false');
    }

    button.setAttribute('aria-selected', String(selected));
    button.classList.toggle('is-active', selected);
    button.addEventListener('click', () => selectSection(slug));
    list.append(button);
  };

  const toggle = document.createElement('button');
  toggle.type = 'button';
  toggle.className = 'doc-layout-toggle';
  toggle.textContent = tabs ? '⇅' : '⇄';
  toggle.title = tabs ? 'Разделы списком справа' : 'Разделы вкладками сверху';
  toggle.setAttribute('aria-label', toggle.title);
  toggle.addEventListener('click', () => {
    state.sectionLayout = tabs ? 'sidebar' : 'tabs';
    changedSettings();
  });
  list.append(toggle);

  appendButton(
    ALL_SECTIONS,
    'Целиком',
    tabs ? 'doc-tab-all' : 'doc-nav-item-all',
    sections.map(section => 'doc-panel-' + section.slug).join(' '));

  const appendSubsections = section => {
    const subsections = section.subsections || [];
    if (subsections.length === 0) {
      return;
    }

    const subs = document.createElement('div');
    subs.className = 'doc-nav-subs';
    for (const subsection of subsections) {
      const button = document.createElement('button');
      button.type = 'button';
      button.className = 'doc-nav-sub';
      button.textContent = subsection.title;
      button.dataset.anchor = subsection.anchor;
      button.addEventListener('click', () => selectSubsection(section.slug, subsection.anchor));
      subs.append(button);
    }

    list.append(subs);
  };

  for (const section of sections) {
    appendButton(section.slug, section.title, '', 'doc-panel-' + section.slug);
    if (!tabs) {
      appendSubsections(section);
    }
  }

  if (tabs) {
    nav.addEventListener('keydown', event => {
      if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight'
        && event.key !== 'Home' && event.key !== 'End') {
        return;
      }

      const buttons = [...nav.querySelectorAll('.doc-tab')];
      const current = buttons.indexOf(document.activeElement);
      if (current < 0) {
        return;
      }

      event.preventDefault();
      let next = current;
      if (event.key === 'ArrowLeft') {
        next = (current - 1 + buttons.length) % buttons.length;
      } else if (event.key === 'ArrowRight') {
        next = (current + 1) % buttons.length;
      } else if (event.key === 'Home') {
        next = 0;
      } else {
        next = buttons.length - 1;
      }

      buttons[next].focus();
      selectSection(buttons[next].dataset.section);
    });
  }

  return nav;
}

function buildSectionPanels(sections, activeSlug) {
  const panels = document.createElement('div');
  panels.className = 'doc-panels';
  const tabs = state.sectionLayout === 'tabs';

  for (const section of sections) {
    const panel = document.createElement('section');
    panel.className = 'doc-panel';
    panel.id = 'doc-panel-' + section.slug;
    panel.innerHTML = section.html;
    if (tabs) {
      panel.setAttribute('role', 'tabpanel');
      panel.setAttribute('aria-labelledby', 'doc-tab-' + section.slug);
    } else {
      panel.setAttribute('role', 'region');
      panel.setAttribute('aria-label', section.title);
    }

    panel.hidden = activeSlug !== ALL_SECTIONS && section.slug !== activeSlug;
    panels.append(panel);
  }

  return panels;
}

function buildSubTabs(sections, activeSlug) {
  const section = sections.find(item => item.slug === activeSlug);
  const subsections = section && section.subsections ? section.subsections : [];
  if (subsections.length === 0) {
    return null;
  }

  const nav = document.createElement('nav');
  nav.className = 'doc-subtabs';
  nav.setAttribute('aria-label', 'Подразделы раздела «' + section.title + '»');
  for (const subsection of subsections) {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'doc-subtab';
    button.textContent = subsection.title;
    button.dataset.anchor = subsection.anchor;
    button.addEventListener('click', () => {
      scrollToAnchor(subsection.anchor);
      markActiveSubsection(subsection.anchor);
    });
    nav.append(button);
  }

  return nav;
}

function selectSubsection(sectionSlug, anchor) {
  if (!nodes.content.classList.contains('doc-all')) {
    selectSection(sectionSlug);
  }

  scrollToAnchor(anchor);
  markActiveSubsection(anchor);
}

function scrollToAnchor(anchor) {
  const target = document.getElementById(anchor);
  if (!target) {
    return;
  }

  const panel = nodes.content.querySelector('.doc-top');
  const offset = panel ? panel.getBoundingClientRect().height + 8 : 8;
  const targetTop = target.getBoundingClientRect().top
    - nodes.content.getBoundingClientRect().top
    + nodes.content.scrollTop;
  nodes.content.scrollTop = Math.max(0, targetTop - offset);
}

function markActiveSubsection(anchor) {
  for (const button of nodes.content.querySelectorAll('[data-anchor]')) {
    button.classList.toggle('is-active', button.dataset.anchor === anchor);
  }
}

function selectSection(slug) {
  const sections = state.current && state.current.sections;
  if (!sections || sections.length === 0) {
    return;
  }

  const all = slug === ALL_SECTIONS || !sections.some(item => item.slug === slug);
  const target = all ? ALL_SECTIONS : slug;
  for (const panel of nodes.content.querySelectorAll('.doc-panel')) {
    panel.hidden = !all && panel.id !== 'doc-panel-' + target;
  }

  nodes.content.classList.toggle('doc-all', all);
  for (const button of nodes.content.querySelectorAll('[data-section]')) {
    const selected = button.dataset.section === target;
    button.classList.toggle('is-active', selected);
    button.setAttribute('aria-selected', String(selected));
    if (button.classList.contains('doc-nav-item')) {
      button.setAttribute('aria-current', selected ? 'true' : 'false');
    }

    if (button.classList.contains('doc-tab')) {
      button.tabIndex = selected ? 0 : -1;
    }
  }

  for (const button of nodes.content.querySelectorAll('[data-anchor]')) {
    button.classList.remove('is-active');
  }

  if (state.sectionLayout === 'tabs') {
    const top = nodes.content.querySelector('.doc-top');
    const current = top ? top.querySelector('.doc-subtabs') : null;
    const next = buildSubTabs(sections, target);
    if (next && top) {
      if (current) {
        current.replaceWith(next);
      } else {
        top.append(next);
      }
    } else if (current) {
      current.remove();
    }
  }

  nodes.content.scrollTop = 0;
  updateLocationHash(target);
}

function updateLocationHash(slug) {
  const issueId = state.selected && state.selected.issueId;
  if (!issueId) {
    return;
  }

  const hash = VM.formatLocationHash(issueId, slug === ALL_SECTIONS ? '' : slug);
  if (window.location.hash === hash) {
    return;
  }

  try {
    window.history.replaceState(null, '', hash);
  } catch {
    // file:// и некоторые режимы не дают менять адрес — не критично.
  }
}

function fileExists(treeId, relativePath) {
  return Boolean(fileEntry(treeId, relativePath));
}

function fileEntry(treeId, relativePath) {
  if (!state.index) {
    return null;
  }

  for (const issue of state.index.issues) {
    for (const occurrence of issue.occurrences) {
      if (occurrence.treeId === treeId && occurrence.relativePath === relativePath) {
        return occurrence;
      }
    }

    for (const material of issue.materials) {
      if (material.treeId === treeId && material.relativePath === relativePath) {
        return material;
      }
    }
  }

  return null;
}

// ---------- клавиатура ----------

function focusRow(index) {
  const rows = state.rows;
  if (rows.length === 0) {
    return;
  }

  state.cursor = Math.min(Math.max(index, 0), rows.length - 1);
  const row = rows[state.cursor];
  row.head.scrollIntoView({ block: 'nearest' });
  row.head.focus({ preventScroll: true });
}

function currentRow() {
  return state.cursor >= 0 && state.cursor < state.rows.length ? state.rows[state.cursor] : null;
}

nodes.tree.addEventListener('keydown', event => {
  const row = currentRow();
  switch (event.key) {
    case 'ArrowDown':
      event.preventDefault();
      focusRow(state.cursor < 0 ? 0 : state.cursor + 1);
      return;
    case 'ArrowUp':
      event.preventDefault();
      focusRow(state.cursor < 0 ? 0 : state.cursor - 1);
      return;
    case 'Home':
      event.preventDefault();
      focusRow(0);
      return;
    case 'End':
      event.preventDefault();
      focusRow(state.rows.length - 1);
      return;
    case 'ArrowRight':
      event.preventDefault();
      if (row && row.type === 'section') {
        if (!row.expanded) {
          toggleSection(row.key);
        }

        return;
      }

      if (row && row.type === 'task' && row.expandable && !row.expanded) {
        toggleExpanded(row.issue.id);
      }

      return;
    case 'ArrowLeft':
      event.preventDefault();
      if (row && row.type === 'section') {
        if (row.expanded) {
          toggleSection(row.key);
        }

        return;
      }

      if (row && row.type === 'task' && row.expandable && row.expanded) {
        toggleExpanded(row.issue.id);
      }

      return;
    case 'Enter':
      event.preventDefault();
      if (!row) {
        return;
      }

      if (row.type === 'section') {
        toggleSection(row.key);
        return;
      }

      if (row.type === 'file') {
        selectFile(row.file);
      } else if (row.issue) {
        selectIssue(row.issue, row.occurrences, row.materials);
        if (row.expandable && !row.expanded && !state.activeOnly) {
          toggleExpanded(row.issue.id);
        }
      }

      return;
    case ' ':
      event.preventDefault();
      if (row && row.type === 'section') {
        toggleSection(row.key);
      } else if (row && row.type === 'task' && row.expandable) {
        toggleExpanded(row.issue.id);
      }

      return;
    default:
  }
});

nodes.tree.addEventListener('focusin', event => {
  const head = event.target.closest('.node-head');
  if (head) {
    state.cursor = Number(head.dataset.index);
  }
});

document.addEventListener('keydown', event => {
  const typing = event.target instanceof HTMLInputElement || event.target instanceof HTMLTextAreaElement;

  if (event.key === '/' && !typing) {
    event.preventDefault();
    nodes.search.focus();
    nodes.search.select();
    return;
  }

  if (event.key === 'Escape') {
    if (typing) {
      nodes.search.value = '';
      state.text = '';
      changedSettings();
      nodes.tree.focus();
    } else if (state.selected) {
      state.selected = null;
      markSelection();
      renderContent();
    } else if (state.categories) {
      state.categories = null;
      changedSettings();
    }

    return;
  }

  if (event.key === 'r' && !typing && !event.ctrlKey && !event.altKey) {
    event.preventDefault();
    loadIndex(true);
    return;
  }

  if (event.altKey && event.key === 'ArrowLeft') {
    event.preventDefault();
    goHistory(-1);
    return;
  }

  if (event.altKey && event.key === 'ArrowRight') {
    event.preventDefault();
    goHistory(1);
    return;
  }

  if (event.ctrlKey && event.key === 'Enter' && state.current) {
    event.preventDefault();
    openInEditorOrToast(state.current.tree, state.current.path);
  }
});

// ---------- сплиттер ----------

let dragStart = null;

nodes.splitter.addEventListener('pointerdown', event => {
  dragStart = { x: event.clientX, width: nodes.workspace.getBoundingClientRect().width };
  nodes.splitter.setPointerCapture(event.pointerId);
  nodes.splitter.classList.add('is-dragging');
  event.preventDefault();
});

nodes.splitter.addEventListener('pointermove', event => {
  if (!dragStart) {
    return;
  }

  const ratio = ((event.clientX - nodes.workspace.getBoundingClientRect().left) / dragStart.width) * 100;
  state.split = Math.min(85, Math.max(15, ratio));
  nodes.workspace.style.setProperty('--app-list-width', state.split + '%');
});

nodes.splitter.addEventListener('pointerup', event => {
  if (!dragStart) {
    return;
  }

  dragStart = null;
  nodes.splitter.releasePointerCapture(event.pointerId);
  nodes.splitter.classList.remove('is-dragging');
  persistSettings();
});

nodes.splitter.addEventListener('dblclick', () => {
  state.split = DEFAULT_SPLIT;
  applySettingsToDom();
  persistSettings();
});

nodes.splitter.addEventListener('keydown', event => {
  if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') {
    return;
  }

  event.preventDefault();
  state.split = Math.min(85, Math.max(15, state.split + (event.key === 'ArrowLeft' ? -2 : 2)));
  applySettingsToDom();
  persistSettings();
});

// ---------- события шапки ----------

let searchTimer = null;
nodes.search.addEventListener('input', () => {
  state.text = nodes.search.value;
  clearTimeout(searchTimer);
  searchTimer = setTimeout(() => {
    renderChips();
    // Поиск меняет состав списка, поэтому пересобираем представление, а не только DOM.
    rebuildView();
  }, 150);
});

nodes.activeTree.addEventListener('click', () => {
  state.activeOnly = !state.activeOnly;
  changedSettings();
});

nodes.density.addEventListener('click', () => {
  state.density = state.density === 'compact' ? 'cozy' : 'compact';
  changedSettings();
});

nodes.copyPath.addEventListener('click', async () => {
  if (!state.current) {
    return;
  }

  try {
    await navigator.clipboard.writeText(state.current.path);
    toast('Путь скопирован: ' + state.current.path);
  } catch {
    nodes.meta.textContent += '\nНе удалось скопировать путь (нет доступа к буферу).';
  }
});

nodes.openEditor.addEventListener('click', () => {
  if (state.current) {
    openInEditorOrToast(state.current.tree, state.current.path);
  }
});

nodes.content.addEventListener('click', event => {
  const link = event.target.closest('a[data-file]');
  if (!link) {
    return;
  }

  event.preventDefault();
  openLinkedFile(link.dataset.file);
});

document.addEventListener('visibilitychange', () => {
  if (!document.hidden) {
    loadIndex();
  }
});

window.addEventListener('hashchange', () => {
  const { issueId, section } = VM.parseLocationHash(window.location.hash);
  if (!issueId) {
    return;
  }

  if (!state.selected || state.selected.issueId !== issueId) {
    openIssue(issueId);
    return;
  }

  if (section) {
    selectSection(section);
  } else if (state.current && state.current.sections && state.current.sections.length > 0) {
    selectSection(ALL_SECTIONS);
  }
});

// ---------- ссылки внутри markdown ----------

// Ссылка открывает файл приложением Windows по умолчанию — тем же путём, что кнопка
// «Открыть в редакторе». Файл мог переехать (`issues move`): тогда ищем задачу по номеру из имени,
// открываем актуальное вхождение и говорим об этом.
async function openLinkedFile(href) {
  if (!state.current || !state.index || !state.model) {
    return;
  }

  const target = linkedTarget(href);
  const error = await openInEditor(state.current.tree, target);
  if (!error) {
    return;
  }

  // Обход по номеру — только для файлов задач `Issues/*.md`: документы и прочие ошибки так не лечатся.
  if (!target.toLowerCase().endsWith('.md') || !target.startsWith('Issues/')) {
    toast(`Файл не открыт: ${error}`, 'error');
    return;
  }

  const match = fileName(target).match(/^\d+(?:\.\d+)*/);
  const issue = match ? state.model.issues.get(match[0]) : null;
  const found = issue ? nearestFile(issue) : null;
  if (!found) {
    toast(`Файл не открыт: ${error}`, 'error');
    return;
  }

  const fallbackError = await openInEditor(found.treeId, 'Issues/' + found.relativePath);
  if (fallbackError) {
    toast(`Файл не открыт: ${fallbackError}`, 'error');
    return;
  }

  toast(`Ссылка устарела: открыт ${found.relativePath}`);
}

// Цель ссылки — путь от корня дерева: база — текущий файл, поэтому относительные пути считаются
// от его каталога; якорь (`#…`) отбрасывается.
function linkedTarget(href) {
  const base = window.location.origin + '/'
    + state.current.path.split('/').map(encodeURIComponent).join('/');
  try {
    return new URL(href, base).pathname.split('/').map(decodeURIComponent).join('/').slice(1);
  } catch {
    return '';
  }
}

// Файл для битой ссылки: сначала то же дерево, иначе — самое свежее по дате изменения.
function nearestFile(issue) {
  for (const occurrence of issue.occurrences) {
    const own = occurrence.trees.find(item => item.treeId === state.current.tree);
    if (own) {
      return own;
    }
  }

  return issue.occurrences
    .flatMap(occurrence => occurrence.trees)
    .sort((left, right) => Date.parse(right.modifiedAt) - Date.parse(left.modifiedAt))[0] || null;
}

// ---------- вспомогательные ----------

/// Открытие файла приложением по умолчанию (ассоциация Windows). Возвращает текст ошибки или null.
async function openInEditor(treeId, treePath) {
  let response;
  try {
    response = await fetch('/api/open', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'X-Issues-Ui': '1',
      },
      body: JSON.stringify({ tree: treeId, path: treePath }),
    });
  } catch (error) {
    return error.message;
  }

  if (response.ok) {
    return null;
  }

  const error = await response.json().catch(() => ({ error: String(response.status) }));
  return error.error || String(response.status);
}

// Кнопка, двойной клик и Ctrl+Enter: ошибку показываем сразу.
function openInEditorOrToast(treeId, treePath) {
  openInEditor(treeId, treePath).then(error => {
    if (error) {
      toast(`Редактор не открыт: ${error}`, 'error');
    }
  });
}

function fileName(relativePath) {
  const parts = String(relativePath).split('/');
  return parts[parts.length - 1];
}

function formatRelative(value) {
  const time = typeof value === 'number' ? value : Date.parse(value);
  if (!time) {
    return '';
  }

  const seconds = Math.round((time - Date.now()) / 1000);
  const abs = Math.abs(seconds);
  if (abs < 60) {
    return 'только что';
  }

  const formatter = new Intl.RelativeTimeFormat('ru', { numeric: 'auto' });
  if (abs < 3600) {
    return formatter.format(Math.round(seconds / 60), 'minute');
  }

  if (abs < 86400) {
    return formatter.format(Math.round(seconds / 3600), 'hour');
  }

  if (abs < 86400 * 30) {
    return formatter.format(Math.round(seconds / 86400), 'day');
  }

  return new Date(time).toLocaleDateString('ru-RU');
}

// Относительные даты в строках обновляем редко: перерисовывать список каждую секунду незачем.
setInterval(() => {
  for (const element of nodes.tree.querySelectorAll('.node-date[data-time]')) {
    const time = Number(element.dataset.time);
    if (time > 0) {
      element.textContent = formatRelative(time);
    }
  }
}, 30000);

function toast(message, kind) {
  const item = document.createElement('div');
  item.className = 'toast-item' + (kind ? ' is-' + kind : '');
  item.textContent = message;
  nodes.toasts.append(item);
  setTimeout(() => item.remove(), kind === 'error' ? 9000 : 5000);
}

function initTooltips(root) {
  if (!window.bootstrap || !window.bootstrap.Tooltip) {
    return;
  }

  for (const element of root.querySelectorAll('[data-tooltip]')) {
    if (element.dataset.tooltipReady === '1') {
      continue;
    }

    element.dataset.tooltipReady = '1';
    tooltips.push(new window.bootstrap.Tooltip(element, {
      title: element.dataset.tooltip,
      placement: 'top',
      trigger: 'hover focus',
      delay: { show: 400, hide: 0 },
    }));
  }
}

function disposeTooltips() {
  for (const tooltip of tooltips) {
    tooltip.dispose();
  }

  tooltips = [];
  // Снимаем отметку «уже инициализирован»: элементы (бейджи статусов) переживают перерисовку списка,
  // и без сброса их tooltips больше не создавались бы.
  for (const element of document.querySelectorAll('[data-tooltip-ready]')) {
    delete element.dataset.tooltipReady;
  }
}

// ---------- старт ----------

setInterval(() => {
  if (!document.hidden) {
    loadIndex();
  }
}, POLL_MS);

const startHash = VM.parseLocationHash(window.location.hash);
loadIndex(true).then(() => {
  if (startHash.issueId) {
    openIssue(startHash.issueId);
  }
});
