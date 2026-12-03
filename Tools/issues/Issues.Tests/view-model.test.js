// Тесты модели представления просмотрщика. Запуск: node --test Tools/issues/Issues.Tests/view-model.test.js
// Проверяем то, что нельзя увидеть глазами в браузере: дедупликацию, статус раздела, активные
// деревья, семантику фильтров, сортировку и видимость подзадач.

const test = require('node:test');
const assert = require('node:assert/strict');
const VM = require('../Issues/wwwroot/view-model.js');

function occ(treeId, queue, hash, modifiedAt, relativePath) {
  return {
    treeId,
    queue,
    relativePath,
    fullPath: 'D:\\repo\\' + relativePath,
    hash,
    size: 100,
    modifiedAt,
    isDirty: false,
  };
}

function buildIndex() {
  return {
    trees: [
      { id: 'default', path: 'D:\\repo', branch: 'dev', isDefault: true, dirtyIssueFiles: [] },
      { id: '189-ui', path: 'D:\\wt\\189', branch: 'issue/189-ui', isDefault: false, dirtyIssueFiles: [] },
      { id: '186-x', path: 'D:\\wt\\186', branch: 'issue/186-x', isDefault: false, dirtyIssueFiles: [] },
    ],
    issues: [
      {
        id: '189',
        parentId: null,
        title: '189. Feat — UI',
        category: 'Feat',
        occurrences: [
          occ('186-x', 'Backlog', 'h-old', '2026-10-01T00:00:00Z', 'Backlog/189. Feat.md'),
          occ('default', 'Done', 'h-old', '2026-10-20T00:00:00Z', 'Done/189. Feat.md'),
          occ('189-ui', 'In Progress', 'h-new', '2026-10-21T00:00:00Z', 'In Progress/189. Feat.md'),
        ],
        materials: [],
      },
      {
        id: '189.5',
        parentId: '189',
        title: '189.5. Bug — порт',
        occurrences: [
          occ('189-ui', 'In Progress', 'h-sub', '2026-10-21T00:00:00Z', 'In Progress/189/189.5.md'),
          occ('default', 'In Progress', 'h-sub', '2026-10-21T00:00:00Z', 'In Progress/189/189.5.md'),
        ],
        materials: [],
      },
      {
        id: '189.10',
        parentId: '189',
        title: '189.10. Bug — старый',
        occurrences: [
          occ('default', 'Backlog', 'h-ten', '2026-09-01T00:00:00Z', 'Backlog/189/189.10.md'),
        ],
        materials: [],
      },
      {
        id: '189.11',
        parentId: '189',
        title: '189.11. Bug — две копии в разных очередях',
        occurrences: [
          occ('default', 'Backlog', 'h-11a', '2026-09-01T00:00:00Z', 'Backlog/189/189.11.md'),
          occ('189-ui', 'Review', 'h-11b', '2026-10-22T00:00:00Z', 'Review/189/189.11.md'),
        ],
        materials: [],
      },
      {
        id: '190',
        parentId: null,
        title: '190. Feat — база',
        category: 'Infra',
        occurrences: [
          occ('186-x', 'Backlog', 'h-190', '2026-10-01T00:00:00Z', 'Backlog/190. Feat.md'),
          occ('default', 'Done', 'h-190', '2026-10-20T00:00:00Z', 'Done/190. Feat.md'),
        ],
        materials: [],
      },
      {
        id: '190.1',
        parentId: '190',
        title: '190.1. Bug — ревью',
        occurrences: [
          occ('default', 'Review', 'h-190-1', '2026-10-20T00:00:00Z', 'Review/190/190.1.md'),
        ],
        materials: [],
      },
    ],
    counter: 195,
    maxNumber: 195,
    warnings: [],
  };
}

function filter(overrides) {
  return Object.assign({
    queues: new Set(VM.QUEUES.map(item => item.name)),
    trees: new Set(['default', '189-ui', '186-x']),
    branches: new Set(['dev', 'issue/189-ui', 'issue/186-x']),
    activeOnly: false,
    text: '',
  }, overrides);
}

const model = VM.normalize(buildIndex());

// Дети записи раздела (задача + отфильтрованные по статусу подзадачи).
function childIds(entry) {
  const ids = [];
  for (const list of entry.childrenMap.values()) {
    for (const item of list) {
      ids.push(item.issue.id);
    }
  }

  return ids.sort();
}

test('дедупликация: одинаковый хеш в двух деревьях — одно вхождение с двумя деревьями', () => {
  const issue = model.issues.get('189.5');
  assert.equal(issue.occurrences.length, 1, 'копии с одним хешем должны схлопнуться');
  assert.equal(issue.occurrences[0].trees.length, 2);
  assert.deepEqual(issue.occurrences[0].trees.map(tree => tree.treeId).sort(), ['189-ui', 'default']);
});

test('дедуп учитывает очередь: тот же файл в Backlog и Done — два вхождения', () => {
  const issue = model.issues.get('189');
  assert.deepEqual(issue.occurrences.map(item => item.queue), ['Backlog', 'Done', 'In Progress']);
  const backlog = issue.occurrences.find(item => item.queue === 'Backlog');
  const done = issue.occurrences.find(item => item.queue === 'Done');
  assert.equal(backlog.hash, done.hash, 'хеш одинаковый, различие только в очереди');
});

test('статус раздела берётся по самому свежему вхождению, а не по старой копии', () => {
  const view = VM.buildView(model, filter(), 'number', 'asc');
  const item = view.roots.find(root => root.issue.id === '190');
  assert.ok(item, '190 должна попасть в список');
  assert.equal(item.rank, VM.queueRank('Done'), '190 сделана, хотя в дереве 186 лежит в Backlog');
});

test('минимальный статус задачи учитывает подзадачи', () => {
  const issue = model.issues.get('189');
  assert.equal(issue.rank, undefined, 'у задачи нет поля rank — ранги живут в видимой модели');
  assert.equal(issue.minRank, VM.queueRank('Backlog'), '189.10 в Backlog опускает минимум');
  assert.equal(issue.ownRank, VM.queueRank('In Progress'), 'свой статус — по свежему вхождению');
});

test('активное дерево задачи определяется по ветке issue/NNN-…', () => {
  assert.ok(model.active.has('189'));
  assert.equal(model.active.get('189')[0].id, '189-ui');
  assert.ok(model.active.has('186'));
  assert.equal(model.active.has('190'), false, 'у 190 дерева нет');
});

test('фильтр деревьев — точный выбор: пустой набор не показывает ничего', () => {
  const none = VM.buildView(model, filter({ trees: new Set() }), 'number', 'asc');
  assert.equal(none.roots.length, 0);
  const one = VM.buildView(model, filter({ trees: new Set(['189-ui']) }), 'number', 'asc');
  assert.deepEqual(one.roots.map(item => item.issue.id), ['189']);
});

test('фильтр веток работает так же, как фильтр деревьев', () => {
  const view = VM.buildView(model, filter({ branches: new Set(['dev']) }), 'number', 'asc');
  assert.deepEqual(view.roots.map(item => item.issue.id).sort(), ['189', '190']);
});

test('сортировка по номеру: 189.5 идёт перед 189.10, подзадачи — внутри задачи', () => {
  const view = VM.buildView(model, filter(), 'number', 'asc');
  const children = view.children.get('189').map(item => item.issue.id);
  assert.deepEqual(children, ['189.5', '189.10', '189.11']);
  assert.ok(VM.compareNumber('189.5', '189.10') < 0);
  assert.ok(VM.compareNumber('189', '189.5') < 0);
});

test('скрытый родитель: видимая подзадача становится корнем', () => {
  const view = VM.buildView(model, filter({ queues: new Set(['Review']) }), 'number', 'asc');
  assert.deepEqual(view.roots.map(item => item.issue.id), ['189.11', '190.1']);
});

test('«своё дерево»: задача без своего worktree в список не попадает', () => {
  const view = VM.buildView(model, filter({ activeOnly: true }), 'number', 'asc');
  assert.deepEqual(view.roots.map(item => item.issue.id), ['189']);
});

test('поиск по номеру и названию', () => {
  const byNumber = VM.buildView(model, filter({ text: '190' }), 'number', 'asc');
  assert.deepEqual(byNumber.roots.map(item => item.issue.id), ['190']);
  const byTitle = VM.buildView(model, filter({ text: 'порт' }), 'number', 'asc');
  assert.deepEqual(byTitle.roots.map(item => item.issue.id), ['189.5']);
});

test('счётчики по дереву считают вхождения в выбранных очередях', () => {
  const counts = VM.countByTreeAndBranch(model, new Set(['In Progress']));
  assert.equal(counts.trees.get('189-ui'), 2, '189 и 189.5 в дереве задачи');
});

test('бейджи подзадачи: ровно один статус по свежему вхождению', () => {
  const view = VM.buildView(model, filter(), 'number', 'asc');
  const child = view.children.get('189').find(item => item.issue.id === '189.11');
  assert.deepEqual(VM.statusBadges(child, view), ['Review'],
    'копия в Backlog не должна рисовать подзадаче второй статус');
});

test('бейджи головной задачи: свои статусы и статусы подзадач', () => {
  const view = VM.buildView(model, filter(), 'number', 'asc');
  const root = view.roots.find(item => item.issue.id === '189');
  assert.deepEqual(VM.statusBadges(root, view), ['Backlog', 'In Progress', 'Review', 'Done']);
});

test('разделы по статусам: задача попадает в каждую группу своих статусов и статусов подзадач', () => {
  const view = VM.buildView(model, filter(), 'number', 'asc');
  const sections = VM.sections(view, { status: true });
  const names = sections
    .filter(section => section.entries.some(entry => entry.root.issue.id === '189'))
    .map(section => section.name);
  // Свои вхождения: Backlog, Done, In Progress; подзадачи добавляют Review.
  assert.deepEqual(names, ['Backlog', 'In Progress', 'Review', 'Done']);
  assert.deepEqual(sections.map(section => section.rank),
    [...sections.map(section => section.rank)].sort((left, right) => left - right), 'разделы по порядку статусов');
});

test('разделы по статусам: подзадача попадает ровно в одну группу', () => {
  const view = VM.buildView(model, filter(), 'number', 'asc');
  const sections = VM.sections(view, { status: true });
  const status = VM.statusOfItem(view.children.get('189').find(item => item.issue.id === '189.11'));
  assert.equal(status, 'Review', 'свежая копия в Review, старая в Backlog — статус один');
  const withChild = sections.filter(section => section.entries.some(entry =>
    childIds(entry).includes('189.11')));
  assert.deepEqual(withChild.map(section => section.name), ['Review']);
});

test('разделы по статусам: в группе у задачи только подзадачи этого статуса', () => {
  const view = VM.buildView(model, filter(), 'number', 'asc');
  const sections = VM.sections(view, { status: true });
  const inProgress = sections.find(section => section.name === 'In Progress');
  assert.deepEqual(childIds(inProgress.entries.find(entry => entry.root.issue.id === '189')), ['189.5']);
  const backlog = sections.find(section => section.name === 'Backlog');
  assert.deepEqual(childIds(backlog.entries.find(entry => entry.root.issue.id === '189')), ['189.10']);
  const review = sections.find(section => section.name === 'Review');
  assert.deepEqual(childIds(review.entries.find(entry => entry.root.issue.id === '189')), ['189.11']);
});

test('разделы по деревьям: задача видна в каждом дереве, где у неё есть вхождение', () => {
  const view = VM.buildView(model, filter(), 'number', 'asc');
  const sections = VM.sections(view, { tree: true, treeOrder: ['default', '189-ui', '186-x'] });
  const byTree = new Map(sections.map(section =>
    [section.treeId, section.entries.map(entry => entry.root.issue.id).sort()]));
  assert.deepEqual(byTree.get('default'), ['189', '190']);
  assert.deepEqual(byTree.get('186-x'), ['189', '190']);
  assert.deepEqual(byTree.get('189-ui'), ['189']);
});

test('оба разреза: внутри статуса — подразделы по деревьям с тем же составом детей', () => {
  const view = VM.buildView(model, filter(), 'number', 'asc');
  const sections = VM.sections(view, { status: true, tree: true, treeOrder: ['default', '186-x'] });
  const inProgress = sections.find(section => section.name === 'In Progress');
  assert.ok(inProgress.trees, 'у статусного раздела есть подразделы по деревьям');
  assert.deepEqual(inProgress.trees.map(section => section.treeId), ['default', '186-x']);
  assert.ok(inProgress.trees[0].key.startsWith(inProgress.key + '|'), 'ключ подраздела наследует ключ родителя');
  const entry = inProgress.trees[0].entries.find(item => item.root.issue.id === '189');
  assert.deepEqual(childIds(entry), ['189.5'], 'в срезе по дереву дети отфильтрованы по статусу');
});

test('категории: null — все задачи, пустой набор — ни одной', () => {
  const all = VM.buildView(model, filter({ categories: null }), 'number', 'asc');
  assert.deepEqual(all.roots.map(item => item.issue.id), ['189', '190']);

  const none = VM.buildView(model, filter({ categories: new Set() }), 'number', 'asc');
  assert.equal(none.roots.length, 0, 'пустой набор категорий не показывает ничего, как и пустые деревья');
});

test('категории: фильтр оставляет только задачи выбранной категории', () => {
  const view = VM.buildView(model, filter({ categories: new Set(['Infra']) }), 'number', 'asc');
  assert.deepEqual(view.roots.map(item => item.issue.id), ['190']);

  const feats = VM.buildView(model, filter({ categories: new Set(['Feat']) }), 'number', 'asc');
  assert.deepEqual(feats.roots.map(item => item.issue.id), ['189']);

  const both = VM.buildView(model, filter({ categories: new Set(['Feat', 'Infra', 'Other']) }), 'number', 'asc');
  assert.deepEqual(both.roots.map(item => item.issue.id), ['189', '190']);
});

test('категории: счётчики считают задачи по категориям', () => {
  const counts = VM.countByCategory(model);
  assert.equal(counts.get('Feat'), 1);
  assert.equal(counts.get('Infra'), 1);
  assert.equal(counts.get('Other'), 4, 'подзадачи и файлы без категории — Other');
});

test('«своё дерево»: номер с ведущими нулями (009) считается деревом задачи 9', () => {
  assert.equal(VM.isTaskTree({ id: '009-tools-sync', branch: 'issue/009-tools-sync' }, '9'), true);
  assert.equal(VM.isTaskTree({ id: '9-tools-sync', branch: 'issue/9-tools-sync' }, '009'), true);
  assert.equal(VM.isTaskTree({ id: '010-other', branch: 'issue/010-other' }, '9'), false);
});

test('заголовок: префикс номера срезается и при ведущих нулях', () => {
  assert.equal(VM.displayTitle({ id: '9', title: '009. Refactor — перенос' }), 'Refactor — перенос');
  assert.equal(VM.displayTitle({ id: '9.8', title: '009.8. Infra — порты' }), 'Infra — порты');
});

test('номер: показывается как в файле, с ведущими нулями', () => {
  assert.equal(VM.displayNumber({ id: '9', title: '009. Refactor — перенос' }), '009');
  assert.equal(VM.displayNumber({ id: '9.8', title: '009.8. Infra — порты' }), '009.8');
  assert.equal(VM.displayNumber({ id: '186', title: '186 Refactor — пример' }), '186');
});

test('номер: без префикса в заголовке — идентификатор из индекса', () => {
  assert.equal(VM.displayNumber({ id: '9', title: 'Refactor — перенос' }), '9');
  assert.equal(VM.displayNumber({ id: '9', title: '010. Bug — другое' }), '9');
});

test('заголовок: форма «Задача - 114.1. …» — номер и текст', () => {
  const issue = { id: '114.1', title: 'Задача - 114.1. Infra — порты' };
  assert.equal(VM.displayNumber(issue), '114.1');
  assert.equal(VM.displayTitle(issue), 'Infra — порты');
});

test('адрес: номер задачи без раздела', () => {
  assert.deepEqual(VM.parseLocationHash('#227'), { issueId: '227', section: '' });
  assert.deepEqual(VM.parseLocationHash(''), { issueId: '', section: '' });
});

test('адрес: номер задачи и раздел', () => {
  const hash = VM.formatLocationHash('227', 'Критерии-приёмки');
  assert.equal(hash, '#227/' + encodeURIComponent('Критерии-приёмки'));
  assert.deepEqual(VM.parseLocationHash(hash), { issueId: '227', section: 'Критерии-приёмки' });
});

test('адрес: формат и разбор без раздела', () => {
  assert.equal(VM.formatLocationHash('186.3.6.5', ''), '#186.3.6.5');
  assert.equal(VM.formatLocationHash('', 'раздел'), '#');
});

test('адрес: весь документ одним полотном', () => {
  const hash = VM.formatLocationHash('227', 'целиком');
  assert.equal(hash, '#227/' + encodeURIComponent('целиком'));
  assert.deepEqual(VM.parseLocationHash(hash), { issueId: '227', section: 'целиком' });
});

