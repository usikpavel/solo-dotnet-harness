// Модель представления просмотрщика: чистая логика без DOM и сети.
// Всё, что здесь есть, проверяется в node (файл грузится и в браузере, и в node).
(function (global) {
  'use strict';

  // Порядок статусов — решение автора 22.10.2026: Backlog -> Immediately -> In Progress -> Review ->
  // Done -> Delayed -> Declined. Он же порядок сортировки «по минимальному статусу».
  const QUEUES = [
    { name: 'Backlog', short: 'BL', cls: 'light', hint: 'плановые задачи' },
    { name: 'Immediately', short: 'IM', cls: 'danger', hint: 'срочный ремонт' },
    { name: 'In Progress', short: 'IP', cls: 'primary', hint: 'в работе' },
    { name: 'Review', short: 'RV', cls: 'info', hint: 'ждёт ревью автора' },
    { name: 'Done', short: 'DN', cls: 'success', hint: 'выполнено и принято' },
    { name: 'Delayed', short: 'DL', cls: 'warning', hint: 'отложено' },
    { name: 'Declined', short: 'DC', cls: 'light', hint: 'отклонено' },
  ];

  // Очереди, скрытые при первом открытии страницы.
  const DEFAULT_OFF = ['Done', 'Delayed', 'Declined'];

  // Категории задач: порядок совпадает с сервером (IssueCategories.All).
  const CATEGORIES = ['Bug', 'Feat', 'Refactor', 'Arch', 'Infra', 'Research', 'Docs', 'Test', 'Report', 'Other'];

  const SORTS = [
    { name: 'number', title: 'по номеру задачи', dir: 'asc' },
    { name: 'date', title: 'по дате изменения', dir: 'desc' },
    { name: 'status', title: 'по минимальному статусу', dir: 'asc' },
  ];

  function queueMeta(name) {
    return QUEUES.find(item => item.name === name)
      || { name, short: name.slice(0, 2).toUpperCase(), cls: 'secondary', hint: name };
  }

  function queueRank(name) {
    const index = QUEUES.findIndex(item => item.name === name);
    return index < 0 ? QUEUES.length : index;
  }

  function categoryRank(name) {
    const index = CATEGORIES.indexOf(name);
    return index < 0 ? CATEGORIES.length : index;
  }

  function sortMeta(name) {
    return SORTS.find(item => item.name === name) || SORTS[0];
  }

  function rootNumberOf(issueId) {
    const dot = issueId.indexOf('.');
    return dot < 0 ? issueId : issueId.slice(0, dot);
  }

  // Номер задачи в каноническом виде: имена файлов и ветки у нас с ведущими нулями (`009`),
  // а идентификатор задачи в индексе — без них (`9`). Сравнивать их напрямую нельзя.
  // Части составного номера тоже канонизируются: `009.8` → `9.8`.
  function canonicalNumber(value) {
    return String(value || '').split('.').map(part =>
      /^\d+$/.test(part) ? String(Number(part)) : part).join('.');
  }

  // Дерево «своё» для задачи: ветка `issue/NNN-…` или каталог `NNN-…` (так их называет Tools/worktree).
  // Сравниваем номера как числа: ветка бывает `issue/009-…`, а идентификатор задачи — `9`.
  function isTaskTree(tree, number) {
    return numbersOfTree(tree).has(canonicalNumber(number));
  }

  // Номер задачи -> дерево, созданное под неё (считается «активным», пока дерево в списке git worktree).
  function activeWorktrees(index) {
    const result = new Map();
    for (const tree of index.trees) {
      for (const number of numbersOfTree(tree)) {
        const list = result.get(number) || [];
        list.push(tree);
        result.set(number, list);
      }
    }

    return result;
  }

  function numbersOfTree(tree) {
    const found = new Set();
    const branch = String(tree.branch || '').match(/^issue\/(\d+)-/);
    if (branch) {
      found.add(canonicalNumber(branch[1]));
    }

    const id = String(tree.id || '').match(/^(\d+)-/);
    if (id) {
      found.add(canonicalNumber(id[1]));
    }

    return found;
  }

  // Разбор ведущего номера заголовка: номер в том виде, как он записан в файле («009.8»), и длина
  // префикса. Сравнение с id — через canonicalNumber: в индексе id без ведущих нулей.
  function titlePrefix(issue) {
    const original = String(issue.title || '').trim();
    const match = original.match(
      /^(?:(?:задача|подзадача)\s*[-–—:]?\s*)?(\d+(?:\.\d+)*)\.?\s*(?:[-–—:]\s*)?/i);
    if (!match || canonicalNumber(match[1]) !== canonicalNumber(issue.id)) {
      return null;
    }

    return { number: match[1], length: match[0].length };
  }

  // Номер для колонки: как в файле задачи, с ведущими нулями. В индексе он канонический (`9.8`).
  function displayNumber(issue) {
    const prefix = titlePrefix(issue);
    return prefix ? prefix.number : issue.id;
  }

  // Заголовок файла задачи обычно начинается с её номера («189. Feat — …», «009.8. Infra — …»);
  // в строке номер уже стоит отдельной колонкой, поэтому префикс убираем.
  function displayTitle(issue) {
    const original = String(issue.title || '').trim();
    const prefix = titlePrefix(issue);
    if (!prefix) {
      return original;
    }

    const cleaned = original.slice(prefix.length).trim();
    return cleaned || original;
  }


  function treeById(index, treeId) {
    return index.trees.find(tree => tree.id === treeId) || null;
  }

  function branchOf(index, treeId) {
    const tree = treeById(index, treeId);
    return tree ? tree.branch || '' : '';
  }

  // Нормализация индекса: вхождения с одинаковым содержимым в разных деревьях сливаются в одну
  // «манифестацию» (очередь + хеш), а деревья перечисляются внутри неё.
  function normalize(index) {
    const issues = new Map();
    const children = new Map();

    for (const issue of index.issues) {
      const groups = new Map();
      for (const occurrence of issue.occurrences) {
        const key = occurrence.queue + '\u0000' + occurrence.hash;
        let group = groups.get(key);
        if (!group) {
          group = {
            queue: occurrence.queue,
            hash: occurrence.hash,
            size: occurrence.size,
            modifiedAt: occurrence.modifiedAt,
            isDirty: false,
            trees: [],
          };
          groups.set(key, group);
        }

        group.isDirty = group.isDirty || occurrence.isDirty;
        if (Date.parse(occurrence.modifiedAt) > Date.parse(group.modifiedAt)) {
          group.modifiedAt = occurrence.modifiedAt;
        }

        group.trees.push({
          treeId: occurrence.treeId,
          branch: branchOf(index, occurrence.treeId),
          relativePath: occurrence.relativePath,
          modifiedAt: occurrence.modifiedAt,
          isDirty: occurrence.isDirty,
        });
      }

      const occurrences = [...groups.values()];
      const materials = issue.materials.map(material => ({
        treeId: material.treeId,
        branch: branchOf(index, material.treeId),
        relativePath: material.relativePath,
        modifiedAt: material.modifiedAt,
      }));

      issues.set(issue.id, {
        id: issue.id,
        parentId: issue.parentId || null,
        title: issue.title,
        category: issue.category || 'Other',
        occurrences,
        materials,
        date: maxDate(occurrences),
        // Собственный статус задачи — статус самого свежего вхождения: копии в отставших деревьях
        // не должны тянуть задачу назад (решение 22.10.2026).
        ownRank: rankOfFreshest(occurrences),
        minRank: rankOfFreshest(occurrences),
      });
    }

    for (const issue of issues.values()) {
      if (issue.parentId && issues.has(issue.parentId)) {
        const list = children.get(issue.parentId) || [];
        list.push(issue);
        children.set(issue.parentId, list);
      }
    }

    for (const list of children.values()) {
      list.sort((left, right) => compareNumber(left.id, right.id));
    }

    // Минимальный статус задачи учитывает все её подзадачи (в том числе скрытые фильтрами).
    for (const issue of [...issues.values()].sort((left, right) => level(right.id) - level(left.id))) {
      for (const child of children.get(issue.id) || []) {
        issue.minRank = Math.min(issue.minRank, child.minRank);
        issue.date = Math.max(issue.date, child.date);
      }
    }

    const roots = [...issues.values()]
      .filter(issue => !issue.parentId || !issues.has(issue.parentId))
      .sort((left, right) => compareNumber(left.id, right.id));

    return { issues, children, roots, active: activeWorktrees(index) };
  }

  // Разбор номера 189.5 -> [189, 5]: так 189.10 идёт после 189.5, а не наоборот.
  function numberKey(id) {
    return String(id).split('.').map(part => Number.parseInt(part, 10) || 0);
  }

  function compareNumber(leftId, rightId) {
    const left = numberKey(leftId);
    const right = numberKey(rightId);
    const size = Math.max(left.length, right.length);
    for (let index = 0; index < size; index += 1) {
      const diff = (left[index] || 0) - (right[index] || 0);
      if (diff !== 0) {
        return diff;
      }
    }

    return leftId.localeCompare(rightId);
  }

  function level(id) {
    return String(id).split('.').length;
  }

  function maxDate(occurrences) {
    let result = 0;
    for (const occurrence of occurrences) {
      const time = Date.parse(occurrence.modifiedAt) || 0;
      if (time > result) {
        result = time;
      }
    }

    return result;
  }

  function minRankOf(occurrences) {
    let rank = QUEUES.length + 1;
    for (const occurrence of occurrences) {
      rank = Math.min(rank, queueRank(occurrence.queue));
    }

    return rank;
  }

  // Статус самого свежего вхождения; при равных датах — минимальный ранг.
  function rankOfFreshest(occurrences) {
    let freshest = null;
    for (const occurrence of occurrences) {
      const time = Date.parse(occurrence.modifiedAt) || 0;
      if (!freshest || time > freshest.time) {
        freshest = { time, rank: queueRank(occurrence.queue) };
      } else if (time === freshest.time) {
        freshest.rank = Math.min(freshest.rank, queueRank(occurrence.queue));
      }
    }

    return freshest ? freshest.rank : QUEUES.length + 1;
  }

  // Вхождения задачи, прошедшие фильтры; у сгруппированного вхождения остаются только видимые деревья.
  // Наборы деревьев и веток — точный выбор: пустой набор не значит «все», его отсекает prepareFilters.
  function visibleOccurrences(issue, filter) {
    const result = [];
    for (const occurrence of issue.occurrences) {
      if (!filter.queues.has(occurrence.queue)) {
        continue;
      }

      const trees = occurrence.trees.filter(tree =>
        filter.trees.has(tree.treeId) && (!tree.branch || filter.branches.has(tree.branch)));
      if (trees.length === 0) {
        continue;
      }

      result.push({
        queue: occurrence.queue,
        hash: occurrence.hash,
        size: occurrence.size,
        modifiedAt: occurrence.modifiedAt,
        isDirty: trees.some(tree => tree.isDirty),
        trees,
      });
    }

    return result;
  }

  function visibleMaterials(issue, filter) {
    return issue.materials.filter(material =>
      filter.queues.has(material.queue)
      && filter.trees.has(material.treeId)
      && (!material.branch || filter.branches.has(material.branch)));
  }

  function matchesText(issue, text) {
    if (!text) {
      return true;
    }

    const needle = text.toLowerCase();
    return issue.id.includes(needle) || String(issue.title).toLowerCase().includes(needle);
  }

  function isActive(model, issue) {
    return model.active.has(rootNumberOf(issue.id));
  }

  // Видимая часть модели: только задачи с видимыми вхождениями/материалами (или с видимыми детьми).
  function buildView(model, filter, sortBy, sortDir) {
    const visible = new Map();
    for (const issue of model.issues.values()) {
      if (!matchesText(issue, filter.text)) {
        continue;
      }

      if (filter.categories && !filter.categories.has(issue.category)) {
        continue;
      }

      if (filter.activeOnly && !isActive(model, issue)) {
        continue;
      }

      const occurrences = visibleOccurrences(issue, filter);
      const materials = visibleMaterials(issue, filter);
      if (occurrences.length === 0 && materials.length === 0) {
        continue;
      }

      // Статус для раздела списка — по самому свежему вхождению: копия в отставшем дереве
      // не должна уводить задачу в старую очередь (иначе «Done» пряталось в «Backlog»).
      const rank = rankOfFreshest(occurrences);
      const treeId = occurrences.length > 0
        ? occurrences[0].trees[0].treeId
        : (materials.length > 0 ? materials[0].treeId : '');

      visible.set(issue.id, { issue, occurrences, materials, rank, treeId });
    }

    // Родитель, у которого ничего не видно, не показывается, а его видимые дети становятся корнями.
    const children = new Map();
    const parents = new Map();
    const roots = [];
    for (const item of visible.values()) {
      const parentId = item.issue.parentId;
      parents.set(item.issue.id, parentId || null);
      if (parentId && visible.has(parentId)) {
        const list = children.get(parentId) || [];
        list.push(item);
        children.set(parentId, list);
      } else {
        roots.push(item);
      }
    }

    for (const list of children.values()) {
      list.sort((left, right) => compareNumber(left.issue.id, right.issue.id));
    }

    const direction = sortDir === 'desc' ? -1 : 1;
    roots.sort((left, right) => direction * compareBy(sortBy, left.issue, right.issue));

    return { roots, children, parents, total: model.issues.size, shown: visible.size };
  }

  function compareBy(sortBy, left, right) {
    if (sortBy === 'date') {
      return (left.date || 0) - (right.date || 0) || compareNumber(left.id, right.id);
    }

    if (sortBy === 'status') {
      return left.minRank - right.minRank || compareNumber(left.id, right.id);
    }

    return compareNumber(left.id, right.id);
  }

  // Счётчики для панелей фильтров: сколько вхождений в каждом дереве и в каждой ветке.
  function countByTreeAndBranch(model, queues) {
    const trees = new Map();
    const branches = new Map();
    for (const issue of model.issues.values()) {
      for (const occurrence of issue.occurrences) {
        if (!queues.has(occurrence.queue)) {
          continue;
        }

        for (const tree of occurrence.trees) {
          trees.set(tree.treeId, (trees.get(tree.treeId) || 0) + 1);
          if (tree.branch) {
            branches.set(tree.branch, (branches.get(tree.branch) || 0) + 1);
          }
        }
      }

      for (const material of issue.materials) {
        if (!queues.has(material.queue)) {
          continue;
        }

        trees.set(material.treeId, (trees.get(material.treeId) || 0) + 1);
        if (material.branch) {
          branches.set(material.branch, (branches.get(material.branch) || 0) + 1);
        }
      }
    }

    return { trees, branches };
  }

  function countByQueue(model) {
    const counts = new Map();
    for (const issue of model.issues.values()) {
      for (const occurrence of issue.occurrences) {
        counts.set(occurrence.queue, (counts.get(occurrence.queue) || 0) + 1);
      }
    }

    return counts;
  }

  function countByCategory(model) {
    const counts = new Map();
    for (const issue of model.issues.values()) {
      counts.set(issue.category, (counts.get(issue.category) || 0) + 1);
    }

    return counts;
  }

  // Бейджи статусов в строке:
  //  - подзадача — ровно один статус (по свежему вхождению), иначе копия в старом дереве
  //    рисует ей чужой статус;
  //  - головная задача — свои статусы (файл бывает в разных очередях) плюс статусы подзадач.
  function statusBadges(item, view) {
    if (item.issue.parentId) {
      const status = statusOfItem(item);
      return status ? [status] : [];
    }

    const statuses = new Set(item.occurrences.map(occurrence => occurrence.queue));
    if (view) {
      for (const child of collectDescendants(view, item)) {
        const status = statusOfItem(child);
        if (status) {
          statuses.add(status);
        }
      }
    }

    return [...statuses].sort((left, right) => queueRank(left) - queueRank(right));
  }

  // Все видимые потомки задачи (подзадачи любого уровня), в порядке обхода сверху вниз.
  function collectDescendants(view, item) {
    const result = [];
    const queue = [...(view.children.get(item.issue.id) || [])];
    while (queue.length > 0) {
      const current = queue.shift();
      result.push(current);
      queue.push(...(view.children.get(current.issue.id) || []));
    }

    return result;
  }

  // Статус подзадачи — ровно один: по самому свежему вхождению (правило автора 22.10.2026).
  function statusOfItem(item) {
    const rank = rankOfFreshest(item.occurrences);
    const meta = QUEUES[rank];
    return meta ? meta.name : '';
  }

  // Разделы по статусам:
  //  - подзадача попадает ровно в одну группу (её собственный статус);
  //  - задача (корень) попадает в каждую группу, статус которой у неё есть — свой или её подзадач;
  //  - внутри группы у задачи видны только подзадачи этого статуса.
  function statusSections(view) {
    const byStatus = new Map();

    for (const root of view.roots) {
      const descendants = collectDescendants(view, root);
      const statusOf = new Map();
      const statuses = new Set(root.occurrences.map(occurrence => occurrence.queue));
      for (const child of descendants) {
        const status = statusOfItem(child);
        statusOf.set(child.issue.id, status);
        if (status) {
          statuses.add(status);
        }
      }

      const childrenByStatus = new Map();
      for (const status of statuses) {
        childrenByStatus.set(status, new Map());
      }

      for (const child of descendants) {
        const status = statusOf.get(child.issue.id);
        if (!status) {
          continue;
        }

        // Подзадача цепляется к ближайшему предку того же статуса; нет такого — к самой задаче.
        let anchor = child.issue.parentId;
        while (anchor && anchor !== root.issue.id && statusOf.get(anchor) !== status) {
          anchor = view.parents.get(anchor) || null;
        }

        const parentKey = anchor && statusOf.get(anchor) === status ? anchor : root.issue.id;
        const map = childrenByStatus.get(status);
        const list = map.get(parentKey) || [];
        list.push(child);
        map.set(parentKey, list);
      }

      for (const status of statuses) {
        const list = byStatus.get(status) || [];
        list.push({ root, childrenMap: childrenByStatus.get(status) });
        byStatus.set(status, list);
      }
    }

    return [...byStatus.keys()]
      .sort((left, right) => queueRank(left) - queueRank(right))
      .map(status => ({
        key: 's:' + queueRank(status),
        kind: 'status',
        name: status,
        rank: queueRank(status),
        count: byStatus.get(status).length,
        entries: byStatus.get(status),
      }));
  }

  // Срез по дереву: каждая запись (задача с детьми своего статуса) попадает в каждое дерево,
  // где у её задачи есть видимое вхождение.
  function treeSections(entries, treeOrder, prefix) {
    const byTree = new Map();
    for (const entry of entries) {
      const trees = new Set(entry.root.occurrences.flatMap(occurrence =>
        occurrence.trees.map(tree => tree.treeId)));
      for (const material of entry.root.materials) {
        trees.add(material.treeId);
      }

      for (const treeId of trees) {
        const list = byTree.get(treeId) || [];
        list.push(entry);
        byTree.set(treeId, list);
      }
    }

    const order = treeOrder.length > 0 ? treeOrder : [...byTree.keys()];
    return order.filter(treeId => byTree.has(treeId)).map(treeId => ({
      key: prefix + 't:' + treeId,
      kind: 'tree',
      treeId,
      count: byTree.get(treeId).length,
      entries: byTree.get(treeId),
    }));
  }

  // Единая точка для UI: разделы по статусам и/или деревьям. Чистая функция, покрыта тестами.
  function sections(view, options) {
    const opts = options || {};
    const treeOrder = opts.treeOrder || [];

    if (opts.status) {
      const result = statusSections(view);
      if (opts.tree) {
        for (const section of result) {
          section.trees = treeSections(section.entries, treeOrder, section.key + '|');
        }
      }

      return result;
    }

    if (opts.tree) {
      const entries = view.roots.map(root => ({ root, childrenMap: view.children }));
      return treeSections(entries, treeOrder, '');
    }

    return [];
  }

  // Адрес просмотрщика: `#NNN` — задача, `#NNN/слаг` — задача и раздел. Слаг кириллический,
  // поэтому в адресе он закодирован, а наружу отдаётся раскодированным.
  function parseLocationHash(hash) {
    const raw = String(hash || '').replace(/^#/, '');
    const slash = raw.indexOf('/');
    if (slash < 0) {
      return { issueId: decodeURIComponent(raw), section: '' };
    }

    return {
      issueId: decodeURIComponent(raw.slice(0, slash)),
      section: decodeURIComponent(raw.slice(slash + 1)),
    };
  }

  function formatLocationHash(issueId, section) {
    const id = String(issueId || '');
    if (!id) {
      return '#';
    }

    return section ? `#${id}/${encodeURIComponent(section)}` : `#${id}`;
  }

  const api = {
    QUEUES,
    DEFAULT_OFF,
    CATEGORIES,
    SORTS,
    queueMeta,
    queueRank,
    categoryRank,
    sortMeta,
    rootNumberOf,
    displayNumber,
    displayTitle,
    isTaskTree,
    activeWorktrees,
    treeById,
    branchOf,
    normalize,
    numberKey,
    compareNumber,
    visibleOccurrences,
    visibleMaterials,
    matchesText,
    isActive,
    buildView,
    sections,
    statusOfItem,
    statusBadges,
    countByTreeAndBranch,
    countByQueue,
    countByCategory,
    maxDate,
    minRankOf,
    rankOfFreshest,
    parseLocationHash,
    formatLocationHash,
  };

  global.IssuesViewModel = api;
  if (typeof module !== 'undefined' && module.exports) {
    module.exports = api;
  }
})(globalThis);
