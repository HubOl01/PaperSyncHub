### Запрос 1: Найти все устаревшие зависимости в проекте (для предупреждения перед коммитом, UC-06).
```sql
SELECT 
    src.name AS source_artifact,
    dep.dependency_type,
    tgt.name AS target_artifact
FROM artifact_dependencies dep
JOIN artifacts src ON dep.source_artifact_id = src.id
JOIN artifacts tgt ON dep.target_artifact_id = tgt.id
WHERE src.project_id = 'p-001' AND dep.is_outdated = TRUE;
```
Результат
![alt text](assets/image.png)

### Запрос 2: Получить полную историю запусков для конкретного скрипта с привязкой к задаче.
```sql
SELECT 
    l.started_at,
    l.status,
    l.duration_ms,
    t.title AS task_title
FROM execution_logs l
LEFT JOIN tasks t ON l.task_id = t.id
WHERE l.artifact_id = 'a-002'
ORDER BY l.started_at DESC;
```
Результат
![alt text](assets/image-1.png)


### Запрос 3: Сводка по каждому проекту — количество артефактов, задач, источников и версий (для дашборда).
```sql
SELECT
    p.name AS project,
    (SELECT COUNT(*) FROM artifacts a WHERE a.project_id = p.id) AS artifacts,
    (SELECT COUNT(*) FROM tasks t WHERE t.project_id = p.id) AS tasks,
    (SELECT COUNT(*) FROM bibliography b WHERE b.project_id = p.id) AS bibliography,
    (SELECT COUNT(*) FROM project_versions v WHERE v.project_id = p.id) AS versions
FROM projects p
ORDER BY artifacts DESC;
```
Результат
![alt text](assets/image-2.png)

### Запрос 4: Распределение артефактов по типам в каждом проекте.
```sql
SELECT
    p.name AS project,
    a.type,
    COUNT(*) AS cnt
FROM projects p
JOIN artifacts a ON a.project_id = p.id
GROUP BY p.name, a.type
ORDER BY p.name, cnt DESC;
```
Результат
![alt text](assets/image-3.png)

### Запрос 5: Статистика запусков кода — сколько раз запускался скрипт, средний/мин/макс duration, число успехов и ошибок (UC-15 «Просмотреть логи»).
```sql
SELECT
    a.name AS script,
    COUNT(*)                          AS runs,
    AVG(l.duration_ms)::int           AS avg_ms,
    MIN(l.duration_ms)                AS min_ms,
    MAX(l.duration_ms)                AS max_ms,
    COUNT(*) FILTER (WHERE l.status = 'SUCCESS') AS success,
    COUNT(*) FILTER (WHERE l.status = 'FAILED')  AS failed
FROM execution_logs l
JOIN artifacts a ON a.id = l.artifact_id
GROUP BY a.id, a.name
ORDER BY runs DESC;
```
Результат
![alt text](assets/image-4.png)

### Запрос 6: Скрипты, которые ни разу не запускались («мёртвый код»).
```sql
SELECT
    a.name,
    a.relative_path
FROM artifacts a
WHERE a.type = 'CODE'
  AND NOT EXISTS (
      SELECT 1 FROM execution_logs l WHERE l.artifact_id = a.id
  );
```
Результат
![alt text](assets/image-9.png)

### Запрос 7: Просроченные задачи — `due_date` в прошлом и статус не `DONE`/`FAILED`.
```sql
SELECT
    title,
    status,
    priority,
    due_date
FROM tasks
WHERE due_date < CURRENT_DATE
  AND status NOT IN ('DONE', 'FAILED')
ORDER BY due_date;
```
Результат
![alt text](assets/image-5.png)

### Запрос 8: История версий проекта с нумерацией (оконная функция `ROW_NUMBER`) — для панели истории (UC-17).
```sql
SELECT
    v.commit_hash,
    v.message,
    v.author_name,
    v.created_at,
    ROW_NUMBER() OVER (PARTITION BY v.project_id ORDER BY v.created_at DESC) AS version_number
FROM project_versions v
WHERE v.project_id = 'p-001'
ORDER BY v.created_at DESC;
```
Результат
![alt text](assets/image-6.png)

### Запрос 9: Список источников, на которые ссылается статья (для формирования списка литературы в UC-11).
```sql
SELECT
    citation_key,
    authors,
    title,
    year
FROM bibliography
WHERE project_id = 'p-001'
ORDER BY year DESC;
```
Результат
![alt text](assets/image-7.png)

### Запрос 10: «Здоровье» проекта — процент выполненных задач, доля устаревших зависимостей и итоговый статус.
```sql
WITH project_stats AS (
    SELECT
        p.id AS project_id,
        p.name,
        CAST((SELECT COUNT(*) FROM tasks t WHERE t.project_id = p.id AND t.status = 'DONE') AS REAL) /
        NULLIF((SELECT COUNT(*) FROM tasks t WHERE t.project_id = p.id), 0) AS task_done_ratio,
        CAST((SELECT COUNT(*) FROM artifact_dependencies dep
         JOIN artifacts a ON dep.source_artifact_id = a.id
         WHERE a.project_id = p.id AND dep.is_outdated = 1) AS REAL) /
        NULLIF((SELECT COUNT(*) FROM artifact_dependencies dep
                JOIN artifacts a ON dep.source_artifact_id = a.id
                WHERE a.project_id = p.id), 0) AS outdated_ratio
    FROM projects p
)
SELECT
    name,
    ROUND(task_done_ratio * 100, 1) AS "percent_done",
    ROUND(outdated_ratio * 100, 1) AS "percent_outdated",
    CASE
        WHEN task_done_ratio > 0.7 AND outdated_ratio < 0.2 THEN 'Здоров'
        WHEN task_done_ratio > 0.4 THEN 'Требует внимания'
        ELSE 'Критическое состояние'
    END AS health_status
FROM project_stats;
```
Результат
![alt text](assets/image-8.png)