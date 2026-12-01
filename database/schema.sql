-- Типы данных (Enums)
CREATE TYPE artifact_type AS ENUM ('ARTICLE', 'CODE', 'DATASET', 'NOTE', 'FIGURE');
CREATE TYPE artifact_status AS ENUM ('ACTIVE', 'MISSING', 'ARCHIVED');
CREATE TYPE dependency_type AS ENUM ('GENERATES', 'READS', 'CITES');
CREATE TYPE task_status AS ENUM ('BACKLOG', 'TODO', 'IN_PROGRESS', 'DONE', 'FAILED');
CREATE TYPE task_priority AS ENUM ('LOW', 'MEDIUM', 'HIGH');
CREATE TYPE execution_status AS ENUM ('SUCCESS', 'FAILED', 'TIMEOUT', 'CANCELLED');

-- 1. Проекты
CREATE TABLE projects (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    name VARCHAR(200) NOT NULL,
    local_path VARCHAR(500) NOT NULL UNIQUE,
    citation_style VARCHAR(10) NOT NULL DEFAULT 'GOST',
    last_version_hash VARCHAR(40),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 2. Артефакты (документы, код, данные)
CREATE TABLE artifacts (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    project_id UUID NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
    name VARCHAR(255) NOT NULL,
    type artifact_type NOT NULL,
    relative_path VARCHAR(500) NOT NULL,
    status artifact_status NOT NULL DEFAULT 'ACTIVE',
    content_hash VARCHAR(64) NOT NULL DEFAULT '',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (project_id, name)
);

-- 3. Зависимости между артефактами (Ассоциативная таблица для рефлексивной связи)
CREATE TABLE artifact_dependencies (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    source_artifact_id UUID NOT NULL REFERENCES artifacts(id) ON DELETE CASCADE,
    target_artifact_id UUID NOT NULL REFERENCES artifacts(id) ON DELETE RESTRICT,
    dependency_type dependency_type NOT NULL,
    is_outdated BOOLEAN NOT NULL DEFAULT FALSE,
    UNIQUE (source_artifact_id, target_artifact_id, dependency_type)
);

-- 4. Библиография
CREATE TABLE bibliography (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    project_id UUID NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
    citation_key VARCHAR(100) NOT NULL,
    authors TEXT,
    title VARCHAR(500) NOT NULL,
    year INT,
    doi VARCHAR(100),
    raw_bibtex TEXT,
    UNIQUE (project_id, citation_key)
);

-- 5. Версии проекта
CREATE TABLE project_versions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    project_id UUID NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
    commit_hash VARCHAR(40) NOT NULL,
    message TEXT NOT NULL,
    author_name VARCHAR(150) NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (project_id, commit_hash)
);

-- 6. Задачи
CREATE TABLE tasks (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    project_id UUID NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
    artifact_id UUID REFERENCES artifacts(id) ON DELETE SET NULL,
    title VARCHAR(255) NOT NULL,
    description TEXT,
    status task_status NOT NULL DEFAULT 'TODO',
    priority task_priority NOT NULL DEFAULT 'MEDIUM',
    due_date TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 7. Журналы выполнения кода
CREATE TABLE execution_logs (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    artifact_id UUID NOT NULL REFERENCES artifacts(id) ON DELETE CASCADE,
    task_id UUID REFERENCES tasks(id) ON DELETE SET NULL,
    started_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    duration_ms INT,
    exit_code INT,
    status execution_status NOT NULL,
    output_log TEXT
);


-- ============================================================
-- ТЕСТИРОВАНИЕ БАЗЫ ДАННЫХ
-- ============================================================

-- 1. Проекты
INSERT INTO projects (id, name, local_path, citation_style, last_version_hash) VALUES
('p-001', 'ОргСтатья - Диплом',         '/home/user/projects/diplom',  'GOST', 'a1b2c3d4e5f6789012345678901234567890abcd'),
('p-002', 'Исследование кластеризации', '/home/user/projects/cluster', 'IEEE', 'f0e1d2c3b4a5968778695a4b3c2d1e0f9a8b7c6d'),
('p-003', 'Курсовая по ML',             '/home/user/projects/ml_course','GOST', '112233445566778899aabbccddeeff0011223344');

-- 2. Артефакты
INSERT INTO artifacts (id, project_id, name, type, relative_path, status, content_hash) VALUES
-- Проект 1: Диплом
('a-001', 'p-001', 'Черновик статьи',       'ARTICLE', 'articles/main.md',     'ACTIVE',  'hash_article_v1'),
('a-002', 'p-001', 'Скрипт анализа',        'CODE',    'code/analyze.py',      'ACTIVE',  'hash_analyze_v2'),
('a-003', 'p-001', 'Скрипт визуализации',   'CODE',    'code/visualize.py',    'ACTIVE',  'hash_visualize_v1'),
('a-004', 'p-001', 'Данные за 2025',        'DATASET', 'data/data_2025.csv',   'ACTIVE',  'hash_data2025_v1'),
('a-005', 'p-001', 'Данные за 2024',        'DATASET', 'data/data_2024.csv',   'ACTIVE',  'hash_data2024_v1'),
('a-006', 'p-001', 'Заметки по ходу работы','NOTE',    'notes.md',             'ACTIVE',  'hash_notes_v1'),
('a-007', 'p-001', 'График динамики',       'DATASET', 'figures/dynamics.png', 'ACTIVE',  'hash_dynamics_v1'),
('a-008', 'p-001', 'Справочник регионов',   'DATASET', 'data/regions.json',    'ACTIVE',  'hash_regions_v1'),
('a-016', 'p-001', 'Скрипт предобработки', 'CODE', 'code/preprocess.py', 'ACTIVE', 'hash_preprocess_v1'),
-- Проект 2: Кластеризация
('a-009', 'p-002', 'Статья о кластеризации','ARTICLE', 'paper.md',             'ACTIVE',  'hash_paper_v1'),
('a-010', 'p-002', 'K-means скрипт',        'CODE',    'code/kmeans.py',       'ACTIVE',  'hash_kmeans_v1'),
('a-011', 'p-002', 'DBSCAN скрипт',         'CODE',    'code/dbscan.py',       'ACTIVE',  'hash_dbscan_v1'),
('a-012', 'p-002', 'Тестовый датасет',      'DATASET', 'data/test.csv',        'ACTIVE',  'hash_test_v1'),
('a-013', 'p-002', 'Сравнение алгоритмов',  'DATASET', 'figures/comparison.png','ACTIVE', 'hash_cmp_v1'),
-- Проект 3: Курсовая
('a-014', 'p-003', 'Курсовая работа',       'ARTICLE', 'coursework.md',        'ACTIVE',  'hash_course_v1'),
('a-015', 'p-003', 'Линейная регрессия',    'CODE',    'code/linreg.py',       'ACTIVE',  'hash_linreg_v1');

-- 3. Зависимости между артефактами
INSERT INTO artifact_dependencies (id, source_artifact_id, target_artifact_id, dependency_type, is_outdated) VALUES
-- Проект 1: код читает данные, статья ссылается на код и данные
('d-001', 'a-002', 'a-004', 'READS',     FALSE),
('d-002', 'a-002', 'a-005', 'READS',     TRUE),
('d-003', 'a-003', 'a-002', 'READS',     FALSE),
('d-004', 'a-003', 'a-007', 'GENERATES', FALSE),
('d-005', 'a-001', 'a-002', 'CITES',     FALSE),
('d-006', 'a-001', 'a-004', 'CITES',     FALSE),
('d-007', 'a-001', 'a-007', 'CITES',     TRUE),
-- Проект 2: скрипты кластеризации
('d-008', 'a-010', 'a-012', 'READS',     FALSE),
('d-009', 'a-011', 'a-012', 'READS',     FALSE),
('d-010', 'a-009', 'a-010', 'CITES',     FALSE),
('d-011', 'a-009', 'a-011', 'CITES',     FALSE);

-- 4. Библиография
INSERT INTO bibliography (id, project_id, citation_key, authors, title, year, doi, raw_bibtex) VALUES
('b-001', 'p-001', 'ivanov2025',  'Иванов А.А., Петров Б.Б.',   'Автоматизация научных статей',         2025, '10.1000/xyz123', '@article{ivanov2025, title={Автоматизация научных статей}, author={Иванов and Петров}, year={2025}}'),
('b-002', 'p-001', 'sidorov2024', 'Сидоров В.В.',               'Методы анализа данных',                2024, NULL,             '@book{sidorov2024, title={Методы анализа данных}, author={Сидоров}, year={2024}}'),
('b-003', 'p-001', 'smith2023',   'Smith J., Doe A.',           'Reproducible research in Python',      2023, '10.1000/abc456', '@inproceedings{smith2023, title={Reproducible research}, author={Smith and Doe}, year={2023}}'),
('b-004', 'p-002', 'hastie2009',  'Hastie T., Tibshirani R.',   'The Elements of Statistical Learning', 2009, '10.1007/978-0-387-84858-7', '@book{hastie2009, title={ESL}, author={Hastie and Tibshirani}, year={2009}}'),
('b-005', 'p-002', 'ester1996',   'Ester M. et al.',            'A density-based algorithm for discovering clusters', 1996, NULL, '@inproceedings{ester1996, title={DBSCAN}, author={Ester}, year={1996}}');

-- 5. Версии проекта (project_versions, не git_commits — домен не зависит от технологии)
INSERT INTO project_versions (id, project_id, commit_hash, message, author_name, created_at) VALUES
('v-001', 'p-001', 'a1b2c3d4e5f6789012345678901234567890abcd', 'Initial commit: структура проекта',      'Вася Учёный', '2025-11-01 10:00:00+03'),
('v-002', 'p-001', 'b2c3d4e5f6a7890123456789012345678901abcde','Добавлен скрипт анализа',                'Вася Учёный', '2025-11-05 14:30:00+03'),
('v-003', 'p-001', 'c3d4e5f6a7b8901234567890123456789012abcdef','Обновлены данные за 2025 год',           'Олег К.',     '2025-11-07 18:00:00+03'),
('v-004', 'p-002', 'f0e1d2c3b4a5968778695a4b3c2d1e0f9a8b7c6d', 'Первый черновик статьи о кластеризации', 'Даниил Ш.',   '2025-11-02 09:00:00+03'),
('v-005', 'p-003', '112233445566778899aabbccddeeff0011223344', 'Начало курсовой',                        'Вася Учёный', '2025-11-08 12:00:00+03');

-- 6. Задачи
INSERT INTO tasks (id, project_id, title, description, status, priority, due_date) VALUES
('t-001', 'p-001', 'Загрузить данные за 2025 год',      'Импортировать CSV и проверить качество',  'DONE',        'HIGH',   '2025-11-03'),
('t-002', 'p-001', 'Сделать визуализацию',              'Построить графики динамики',              'IN_PROGRESS', 'MEDIUM', '2025-11-12'),
('t-003', 'p-001', 'Добавить источники в библиографию', 'Оформить по ГОСТ',                        'TODO',        'LOW',    '2025-11-15'),
('t-004', 'p-001', 'Проверить оригинальность текста',   NULL,                                     'BACKLOG',     'MEDIUM', NULL),
('t-005', 'p-001', 'Обновить устаревшие зависимости',   'После изменения данных 2024',             'FAILED',      'HIGH',   '2025-11-10'),
('t-006', 'p-002', 'Сравнить K-means и DBSCAN',         'Построить сравнительный график',          'DONE',        'HIGH',   '2025-11-05'),
('t-007', 'p-002', 'Написать раздел "Методы"',          'Описать параметры алгоритмов',            'IN_PROGRESS', 'MEDIUM', '2025-11-14'),
('t-008', 'p-003', 'Реализовать линейную регрессию',    'На Python с нуля',                        'TODO',        'HIGH',   '2025-11-20');

-- 7. Журналы выполнения кода
INSERT INTO execution_logs (id, artifact_id, task_id, started_at, duration_ms, exit_code, status, output_log) VALUES
('l-001', 'a-002', 't-001', '2025-11-06 11:20:00+03', 1250, 0, 'SUCCESS', 'Анализ завершён. Итог: 150 записей обработано.'),
('l-002', 'a-002', NULL,    '2025-11-07 16:45:00+03',  980, 0, 'SUCCESS', 'Анализ завершён. Итог: 152 записи обработано.'),
('l-003', 'a-003', NULL,    '2025-11-07 17:00:00+03', 2100, 0, 'SUCCESS', 'График построен и сохранён в figures/dynamics.png'),
('l-004', 'a-010', 't-006', '2025-11-03 10:15:00+03', 3400, 0, 'SUCCESS', 'K-means: inertia=123.45, k=5'),
('l-005', 'a-011', 't-006', '2025-11-03 10:20:00+03', 5600, 0, 'SUCCESS', 'DBSCAN: 3 кластера найдено, 2 шума'),
('l-006', 'a-010', NULL,    '2025-11-04 09:00:00+03', 3500, 1, 'FAILED',  'Ошибка: не хватает памяти. Exit code 1.'),
('l-007', 'a-015', NULL,    '2025-11-09 14:00:00+03',  450, 0, 'SUCCESS', 'Линейная регрессия обучена. R²=0.87');