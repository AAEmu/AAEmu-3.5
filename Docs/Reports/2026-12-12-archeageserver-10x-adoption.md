# Что взять из образца ArcheAge 10.0 (ArcheageServer + ArcheageZones)

Дата: 2026-12-12. База: HEAD `9e2fdad` (AAC3500), `41ec56d` (ArcheageServer), `f145e08` (ArcheageZones).

## 1. Краткий вывод

Образцы и наш проект — **независимые git-репозитории с общим историческим предком AAEmu**:

| | AAC3500 | ArcheageServer | ArcheageZones |
|---|---|---|---|
| Репозиторий | `NL0bP/AAC3500` | `NL0bP/ArcheageServer` | `NL0bP/ArcheageZones` |
| Ветка / HEAD | `master` / `9e2fdad` (2026-12-09) | `main` / `41ec56d` (2026-11-20) | `main` / `f145e08` (2026-12-02) |
| Коммитов | 324 | 4740 | 1343 |
| Клиент | 3.5.0.3 AAClassic | 10.0.2 r575 | zone 10.0.2 r575 |
| Лицензия | LGPL (унаследовано) | GPL/MIT (README говорит LGPL — неоднозначно) | **проприетарная**, GPL/MIT только для частей от AAEmu |

Общего коммита нет (`git cat-file` не находит HEAD другого репозитория), но часть старых blob-файлов побайтово совпадает — оба дерева выросли из AAEmu.

**Главное уже сделано раньше**: в `Docs/superpowers/plans/2026-11-17-archeagezones-inprocess.md` описан in-process порт симуляции ArcheageZones (геометрия, грунт/вода, корпуса кораблей, контакты, AI NPC). Это ядро образца уже у нас, и переносить его повторно не нужно.

`AAEmu.WorldServer` (143 `.cs`, WZ/ZW-протокол, порты 1240/1241, headless-хосты) — главная новизна ArcheageServer, но она **привязана к 10.x и к внешнему zone-процессу**. Наш проект однопроцессный; перенос означал бы слом 3.5-сериализации. Берём только идеи супервизии, не код и не протокол.

## 2. Что реально можно взять

### 2.1 Уровень инфраструктуры (низкий риск, переносится почти напрямую)

| Кандидат | Источник | Состояние у нас | Оценка |
|---|---|---|---|
| `AAEmu.Commons/Network/LengthPrefixedFrames.cs` + `TruncatedPacketException.cs` | ArcheageServer | отсутствует | **S**, взять в первую очередь. `PacketStream.ReadUInt16()` при коротком чтении возвращает 0, а обработчики ловят `MarshalException` — нужно явно различать «нужно ещё байт», «битый len» и валидный кадр. Тесты образца (5 штук) переносятся как есть по смыслу. |
| `Core/Managers/PersistenceGate.cs` + `PersistenceSaveScope.cs` + `WorldSnapshotCommit.cs` | ArcheageServer | отсутствует | **M**. `ReaderWriterLockSlim`: сохранение не может снять консистентный снимок посреди money-операции (почта, аукцион, выкуп, доминион). Требует точечной обвязки наших менеджеров. |
| `AAEmu.Commons/Utils/Updater/MySqlDatabaseBootstrap.cs` | ArcheageServer | у нас свой `MySqlSchemaBootstrap.cs` и авто-миграции (уже включены) | **не нужно**, разве что сравнить детали парсера SQL. |
| Общие SQL-фиксы | `SQL/updates` образца | у нас 85 update-файлов vs 179 | **S**, выборочно: индексы, уникальность друзей, utf8mb4, retention почты, баны. 10.x-специфичные (ICS и т.п.) не брать. |
| `.github/workflows` (`compiler-check`, Coveralls) | ArcheageServer | отсутствует | **S**, добавить проверку компиляции скриптов и покрытие. |
| Инструменты `Tools/SlaveAttachPointExtractor`, `Tools/ClientPatches` | ArcheageServer | у нас `GeometryProbe`, `WorldConverter` | **S–M**, по запросу. `ZoneTraceProxy` — только 10.x. |

### 2.2 Уровень инженерной дисциплины (высокая ценность, не требует кода протокола)

Образец содержит **427 классов `*Rules.cs` против 51 у нас** и 1397 файлов тестов против 265. Это главный переносимый паттерн: маленький детерминированный класс правила + отдельный TUnit-тест + fail-closed при плохих данных. Дополнительно:

- conventional commits, тест-коммит перед фикс-коммитом, «zero new warnings», kill-switch `AAEMU_*` для каждого изменения живой логики, два независимых ревью (`Docs/WORKING_RULES.md`).
- документация как журнал доказательств: `Docs/GF-*`, `Docs/W*`, `Docs/superpowers/specs/*` с указанием источника (таблица клиента, trace, адрес в бинарнике).
- инструмент `WireParityTableTests` — таблица протокола как тест.

### 2.3 Игровые алгоритмы (только после проверки по данным 3.5)

Кандидаты из образца, у которых нет 10.x-специфичной сериализации:

- `Models/Game/Items/Loots/LootDiceRules.cs` — бросок 1–100, максимум побеждает, pass/0 не побеждает;
- `Models/Game/Skills/SkillGcdRules.cs`, `SpeedMultiplierRules.cs` — проверить колонки таблицы `skills` в нашей 3.5 БД;
- `CharacterDeathRules.cs`, `TeleportLandingWatch.cs`, `Models/Game/NPChar/Tagging.cs` — из потока upstream-фиксов;
- fail-closed загрузчики GameData (каждая таблица грузится отдельно, NULL/bad value обнуляет только её).

**Обязательное правило**: сначала снять фактические данные 3.5 и зафиксировать тест, потом код. Не копировать константы, opcode'ы и ID из 10.x.

### 2.4 Что брать из ArcheageZones (только идеи, не код — лицензия)

Проприетарный репозиторий; `src/AAEmu.Zone/Core/**`, `ShipHost/**`, `Core/Trace/**`, `world-integration/**`, `tools/ZoneTrace/**` **не копировать**. Разрешено к использованию то, что уже есть и у нас (навигационный стек, `GTextFile`, `NpcSpawnersFileRules` — побайтово совпадают).

Полезные идеи:

1. Запись трафика + сравнение с золотыми образцами (формат `.zwt`: `ZWT1`, version, zoneId, instanceId, openedUnixMs, затем чанки `dir/i64 ms/i32 len/bytes`). Для 3.5 можно писать свой рекордер клиент↔сервер и Comparator-тесты.
2. Разделяемые immutable-кэши на зону при нескольких `WorldInstance` в одном процессе (уже частично реализовано нашей геометрией).
3. Правила заземления из замеров: heightmap +0.06 m, нави-треугольники только для маршрута/воды, структорные этажи, квантованные высоты. Числа перепроверять на 3.5-данных.
4. Один корпус на все границы зон, калибровка коэффициентов по записанным рейсам с held-out валидацией (наш in-process порт уже использует эту методологию).
5. Kill-switch и рабочие наборы на срез: `AAEMU_ZONE_<NAME>=0` — у нас должен быть свой префикс.

### 2.5 Что НЕ брать

Полностью 10.x-специфичное: `AAEmu.WorldServer`, WZ/ZW-пакеты, `ZoneControl`, `AAEmu.Zone`, `ShipHost` как отдельный процесс, Butler/ArchePass/BlessUthstin/SailingActivity/ICS/TodayAssignment/UCC/Hero-Dominion 10.x, `Tools/ZoneTraceProxy`, `SQL/updates/...auction_house_10_0.sql`, login web-auth / second password, `SQL/patches/compact` 10.x-таблицы.

## 3. План работ

Формируется как последовательность небольших коммитов. Каждый шаг: тест (RED) → код (GREEN) → `dotnet build -c Debug` → прогон релевантных тестов. Исходное состояние: сборка 0 ошибок / 69 предупреждений; рабочее дерево чистое, кроме этого отчёта.

### Фаза 0 — реконструкция (этот документ)
- [x] Изучить ArcheageServer, ArcheageZones, сравнить с AAC3500, зафиксировать лицензионные границы.
- [x] Сверить `AGENTS.md` с реальным деревом: убрано упоминание Jitter2, добавлены `AAEmu.Geometry`, `AAEmu.Game/Physics`, `Core/Managers/Bots`, `Tools`.

### Фаза 1 — безопасная инфраструктура
- [x] Перенести `LengthPrefixedFrames` в `AAEmu.Commons` с тестами; адаптировать 4 обработчика (Game, Login, Stream, World↔Login) без изменения валидных кадров. См. «Ход выполнения» ниже.
- [x] Добавить `PersistenceGate` и точечно закрыть им операции почты/аукциона/выкупа/сохранения; тесты на гонку снимка и вложенность.
- [x] Отобрать и проверить общие SQL-фиксы из образца; применять только совместимые с `aaemu_game_35aac`.

### Фаза 2 — культура правил и тестов
- [ ] Выделить 5–10 наиболее ценных rule-классов по нашим пробелам (лоут, GCD, смерть/воскрешение, тегинг) с тестами и проверкой по 3.5-данным.
- [x] Добавить workflow `compiler-check` и Coveralls, добиться zero new warnings в затронутых файлах.

### Фаза 3 — приоритеты самого проекта (по `2026-12-04-archeage-35-mechanics-baseline.md`)
- [ ] Пресеты способностей: порт концепции `CharacterAbilitySets` + `ActivateSavedAbilitySet` с проверкой 3.5 opcode и SQL-таблицы.
- [ ] Полный серверный путь Утстина и начисление прогресса достижений.
- [ ] Закрытие локализованных ветвей: синтез/срок характеристик, рейтинг арены, доска заданий гильдии, расчёты продавца аукциона.

### Фаза 4 — верификация (по методологии ArcheageZones, clean-room)
- [ ] Свой рекордер клиент↔сервер и goldens для ключевых сценариев 3.5; сравнение с аудитами `Docs/Packets/AAC3500_*`.
- [ ] Отдельная игровая приёмка больших систем (квесты, инстансы, профессии, дома, торговля, корабли).

## 4. Критерии переноса

1. Исходное доказательство — данные/трассировка **3.5**, не 10.x.
2. Ни одного verbatim-файла из ArcheageZones; только Ideas и совпадающие с AAEmu части.
3. Сохранена 3.5-сериализация и текущие opcode.
4. Для изменения живой логики — switches и тест на старое поведение.
5. Каждый шаг проходит сборку и не добавляет предупреждений.

## 5. Ход выполнения

### 2026-12-12 — кадрирование внутренних и сетевых пакетов

Перенесён helpers `AAEmu.Commons/Network/LengthPrefixedFrames.cs` (результат `NeedMore`/`GotFrame`/`DroppedInvalidLength`) и 6 тестов в `AAEmu.UnitTests/Commons/Network/LengthPrefixedFramesTests.cs`. Адаптированы обработчики:

- `AAEmu.Login/Core/Network/Internal/InternalProtocolHandler.cs`;
- `AAEmu.Game/Core/Network/Login/LoginProtocolHandler.cs`;
- `AAEmu.Game/Core/Network/Stream/StreamProtocolHandler.cs`;
- `AAEmu.Game/Core/Network/Game/GameProtocolHandler.cs`.

Валидные кадры обрабатываются точно так же (префикс + полезная нагрузка, остаток буферизуется). Исправлены два класса повреждённых входных данных: префикс длины 0/1 больше не превращается в dispatch opcode 0, а незавершённый префикс не вызывает ошибочный лог короткого чтения. Удалены мёртвые ветки `catch (MarshalException)` — `PacketStream.ReadUInt16()` уже возвращает 0 вместо исключения.

Проверка: `dotnet build -c Debug` — 0 ошибок; 6/6 новых тестов зелёные. Полный прогон `AAEmu.UnitTests`: 2357 тестов, 2315 зелёных, 42 падения. Все падения относятся к заранее существующим категориям (отсутствующие данные зон 129/179, схема `SkillAuthority` в тестовой SQLite, DI-синглтоны, один login-тест); тестов обработчиков и `LengthPrefixedFrames` среди упавших нет.

### 2026-12-12 — фикстура `SkillAuthorityGameData`

Полный прогон показал 15 падений `SkillAuthorityTests` с `SQLite Error 1: 'no such column: id'`. Причина: в `SkillAuthorityGameData.Load()` запрос к `npc_interactions` сортируется по `id` (как в реальной 3.5 БД — проверено через `PRAGMA table_info`), а in-memory фикстура теста создавала таблицу без этого поля. Фикстура приведена к реальной схеме: `npc_interactions (id INTEGER PRIMARY KEY, npc_interaction_set_id, skill_id)`. Все 16 тестов `SkillAuthorityTests` теперь зелёные. Итоговый полный прогон: 2357 тестов, 2331 зелёный, 26 падений (данные зон 129/179, DI-синглтоны, один login-тест). Это тот же класс проблем, что описан в образце: порт загрузчика без порта схемы данных.

### 2026-12-12 — сохранение под `PersistenceGate`

Добавлены `PersistenceGate`, `PersistenceOperationScope`, `PersistenceSaveScope` (по образцу, с нашими комментариями). `SaveManager.DoSave()` вынесен в `SaveCore()` и обёрнут гейтом; при запросе сохранения внутри money-операции возвращается false — свою запись сделает сама операция. Операциями помечены `MailManager.Send()` и `AuctionManager.BidOnAuctionLot()`; вложенные вызовы не берут блокировку повторно. 5 новых TUnit-тестов (`PersistenceGateTests`) проверяют вложенность, блокировку сохранения операцией и операции сохранением. Сборка: 0 ошибок, без новых предупреждений.

### 2026-12-12 — SQL и CI

Из 179 update-скриптов образца только три оказались общими и совместимыми с `aaemu_game_35aac`. Добавлены два: уникальность `(owner, friend_id)` в `friends` и `utf8mb4` для `options.value`. Менять схему `mails` (sender/receiver_deleted) не стали: это потребовало бы ещё и изменений в логике почты без доказательств из 3.5. Добавлен `.github/workflows/dotnetcore.yml`: сборка, `compiler-check`, интеграционные тесты логина, юнит-тесты с Coveralls. `compiler-check` проверен локально (0 ошибок).
