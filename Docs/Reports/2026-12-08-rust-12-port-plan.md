# План внедрения из AAEmu 1.2 (Rust) в AAC3500 (C# 3.5)

**Дата:** 2026-12-08
**Авторы:** NickMesser (соавтор), OpenCode
**Источник идей:** `E:\download\ARCHEAGE\AAEmu 1.2 (Rust) — Features & Fixes vs. Original C# AAEmu.txt`
**Референс-репозиторий:** `D:\DEVELOPMENT\archeage\SRC\1200\aaemu\AAEmu-1.2-Rust`
**Целевой репозиторий:** `D:\DEVELOPMENT\archeage\SRC\_AAClassic\AAC3500` (клиент 3.5.0.3)

---

## 1. Коротко

1. **Rust-репозиторий — это 1.2-сервер, наш — 3.5.** Совпадают правила игры, а не протокол.
   Переносить нужно **поведение, состояния, схемы БД, алгоритмы и тесты**, а не тела пакетов.
2. **Наш форк уже содержит больше, чем предполагает документ.** В нём есть модели и пакеты
   почти для всех перечисленных систем (dominion, nation, bounty, ranking, schedule items,
   achievements, premium), но у большинства **нет runtime**: пакеты объявлены, данные
   загружаются, обработчики пишут в лог. Именно runtime — главный дефицит.
3. **Данные 3.5 всё поддерживают.** В `compact.sqlite3` есть `achievements` (3569),
   `achievement_objectives` (7433), `char_records` (5521), `schedule_items` (202),
   `tower_defs` (99), `ranks`/`rank_scopes`/`rank_rewards`, `siege_zones`/`siege_items`/
   `guard_tower_*`, `nation_member_limits`, `premium_*`. Ничего добывать не нужно — нужно
   написать серверную логику.

### ТОП-10 по соотношению «ценность / риск / трудозатраты»

| # | Что | Оценка | Почему сейчас |
|---|-----|--------|----------------|
| 1 | **Achievements (runtime)** | 10–15 pd | Максимальный видимый контент (3569 достижений), все пакеты и данные уже есть, протокол не нужен |
| 2 | **Economy-correctness pack** (trade, craft, equip-reqs, regrade, pickup limits) | 8–12 pd | Закрывает дюпы и обходы правил; чистые серверные проверки |
| 3 | **Bounty** | 4–6 pd | Данные + 1 пакет + doodad уже есть; Rust содержит готовые правила |
| 4 | **Schedule items (полоса событий)** | 6–8 pd | 202 записи, пакет есть, нужен только менеджер и БД |
| 5 | **TowerDef runtime** | 8–10 pd | 99 сценариев, все пакеты (`SCTowerDef*`) уже в C# |
| 6 | **Мировые часы (persist)** | 0,5 pd | Тривиальная правка, убирает «полдень после рестарта» |
| 7 | **Mail lifecycle + Premium** | 8–12 pd | Сроки хранения, возврат, premium-статус, поинты |
| 8 | **Rankings (сначала данные+очки)** | 10–14 pd | Данные 3.5 богаче 1.2; UI-пакеты — после верификации по 3.5 |
| 9 | **Mentoring + instance rules** | 4–6 pd | Маленький модуль Rust (341 стр.), высокая ценность для данжей |
| 10 | **GM/WebAPI pack** | 3–5 pd | Быстрые административные инструменты, нужны всем последующим системам |

Крупные, но отдельно планируемые: **Dominion/Siege** (30–45 pd, фазами),
**Player nations** (15–20 pd), **Dungeon encounter framework** (15–25 pd + контент).

---

## 2. Метод и рамки

### 2.1 Что сравнивалось

* Документ-аудит Rust-сервера (26 тематических разделов).
* Rust-исходники: `rust/crates/aaemu-game/src/systems/*` (~535 тыс. строк), `packets/*`,
  `models/*`, `data/*`, SQL-миграции `SQL/updates/2026-*`, документация `PORTING.md`,
  `rust/docs/achievement-hook-audit.txt`, `FEATURE-GAP-TASKS.md`.
* Наш C#-форк: `AAEmu.Game`, `AAEmu.Login`, `SQL`, `Docs/Packets`, данные
  `AAEmu.Game/Data/compact.sqlite3`.

### 2.2 Что переносимо, а что нет

| Переносимо | Не переносимо напрямую |
|---|---|
| Правила и формулы (бой, баффы, крафт, аукцион, почта, налоги) | Тела пакетов и opcode 1.2 (`0x1eb`, `0x1fc` и т.п.) |
| Машины состояний (осада, аренда, нация, достижения) | Контент 1.2: ID квестов, NPC, дудадов, зон, награды |
| Схемы и миграции MySQL (адаптируются почти дословно) | Конкретные ID предметов/скиллов 1.2 |
| Алгоритмы (A*, кумулятивная стоимость, фаннел) | Порт CryPhysics на Rust и `aaemu-launcher` |
| Тесты как спецификации (pure-rule unit tests) | Пакетные тесты Rust (это 1.2-байты) |
| Пометки «evidenced/inferred» и RE-методика | Ориентированные на 1.2 UI-скрипты и Lua-сценарии |

### 2.3 Как читать оценки

`S` ≤ 3 pd, `M` 4–10 pd, `L` 11–30 pd, `XL` > 30 pd (1 pd — день одного разработчика,
знакомого с кодовой базой; включает тесты и миграции, не включает сбор контента).

---

## 3. Аудит текущего состояния AAC3500

Данные из `compact.sqlite3` 3.5: **есть**. Пакеты — классы в
`AAEmu.Game/Core/Packets/{C2G,G2C}` (не только константы в `SCOffsets`).

| Система | Данные 3.5 | Пакеты S→C | Runtime | Вывод |
|---|---|---|---|---|
| Achievements | 3569 + 7433 + 5521 + 1178 | 5 классов | **нет** (`AchievementGameData` только грузит таблицы без аксессоров) | definitions-only |
| Ranking / hero board | `ranks` 4, `rank_scopes` 65, `rank_rewards` 45, `rankings` 11, `ranking_tabs`, `ranking_rewards` 110 | только `SCRankAlarm` | нет | definitions-only |
| Bounty | нет серверной таблицы (нужна миграция) | `SCUnitBountyMoney` | нет; `CSNaviOpenBounty`/doodad — лог | stub |
| Schedule items | `schedule_items` 202 | `SCScheduleItemUpdate` | нет производителя | definitions-only |
| Premium / ICS | `premium_*` 5 таблиц, `ics_*` | 10+ классов ICS, `SCPremiumServiceList` | ICS работает; premium — лог-заглушка | partial |
| Dominion / Siege | `siege_zones`, `siege_settings`, `siege_items`, `guard_tower_*`, `doodad_func_*siege*` | `Dominion*` 5 классов, `SCSiege*` только константы | только `DeclareDominion` (in-memory broadcast) | stub |
| Player nations | `nation_member_limits`, `nation_relations` | `SCNation*` только константы, `SCNational*` 2 класса | нет | stub |
| TowerDef | `tower_defs` 99, `tower_def_progs` 325 | `SCTowerDefStart/End/WaveStart/List` | только GM-команда | definitions-only |
| Mentoring | — | — | нет | absent |
| Rifts / events | `game_schedules` (фреймворк есть) | нет `SCScheduledEvent*` | нет | absent |
| Mail lifecycle | — | `SCMail*` | базово работает; нет expiry/registered | partial |
| Trade/craft rules | таблицы есть | — | частично, есть дыры | partial |
| Equip requirements | `level_limit`, `char_gender` загружаются | — | **не проверяются** | bug |
| Regrade eligibility | — | `SCGradeEnchant*` | нет guard | partial |
| Crime/trial | `crime` | `SC*Trial*` | трибунал — заглушки | partial |
| Login queue | — | `SCWorldQueuePacket` есть, тело неполное | очереди/лимита нет | stub |
| Character rename | — | `SCCharacterRenamed` не используется | нет | absent |
| World clock | — | `SCTimeOfDay` | сброс на 12:00 при старте | bug |
| NPC groups | `npc_groups` | — | спавн без формаций/шаринга агро | partial |
| AI path | геодата/navmesh | — | A* с некорректной g-стоимостью | partial |
| Housing | всё | `SCHouse*` | зрелый (стройка/налоги/продажа/декор) | working, но нет HP/decay |
| Quests | всё | `SCQuest*` | зрелый движок | working, точечные фиксы |

### 3.1 Проверка по 3.5-оракулу (REA + PDEC)

Проведена точечная верификация самых важных пакетов, чтобы отделить «уже подтверждено
клиентом» от «надо проверять».

**Инструменты и артефакты**

* IDA-база 3.5: `D:\AA-dump\3503AAC\x2game_dump.dll.i64` (в ней 79 512 процедур).
  Открыта через REA/IDA; в строках найдены `ClientAchievementManager`,
  `LoadAchievementDescs`, `OnAchievementItemSent`, SQL-запросы
  `SELECT ... FROM achievements` — то есть 3.5-клиент действительно содержит
  клиентскую часть достижений.
* Профиль PDEC: `Rules_Archeage3503AAC.xml` (не `Rules_Archeage3503.xml` — последний
  для Trion 3.5 и даёт другие opcode).
* Реальный лог 3.5: `O:\DEVELOPMENT\archeage\SRC\.d-logs\2026-10-21 - 3503AAC ...`,
  декодирован `PdecLog.exe` (`IndexDll=7`): 3104 пакета, 0 ошибок кадров, 4 `fieldError`
  (именно они указывают, где правило PDec неполное, а не обязательно сервер).

**Результаты**

| Пакет | Opcode 3.5 | Вердикт | Доказательство |
|---|---|---|---|
| `SCAchievements` | `0x08C` | **подтверждён** | `count` = 4 байта; пачка ровно 50 записей `{u32 type, u32 amount, i64 complete}`, затем вторая пачка из 2 — совпадает с `SCAchievementsPacket` и его комментарием «max 50» |
| `SCAchievementChanged` | `0x23A` | подтверждён по правилам | `{u32 type, u32 amount}` — совпадает |
| `SCAchievementCompleted` | `0x0B6` | подтверждён по правилам | `{u32 type, timestamp}` — совпадает |
| `SCAchievementReseted` | `0x010` | **не подтверждён** | в правилах тело пустое, а C# пишет `id + amount + complete` — проверить по REA до включения |
| `SCAchievementItemSent` | `0x282` | **не подтверждён** | правило без тела, C# пишет `id + byMail` |
| `SCScheduleItemUpdate` | `0x136` | **подтверждён** | `count` = 1 байт; запись `{u32 type, u8 gave, i32 cumulated, i64 updated}`; пример: `type=9000001, gave=0, cumulated=2760` — совпадает с `ScheduleItem`, но поле называется `type` (id записи `schedule_items`), а не `ItemTemplateId` |
| `SCScheduleItemSent` | `0x105` | **не подтверждён** | в C# нет класса, в правилах тело пустое |
| `SCUnitBountyMoney` | `0x218` | подтверждён по правилам (в логе не встретился — некому было ставить залог) | `{bc objId, i64 moneyAmount}` |
| `SCBountyList` / `SCSetBountyPermitted` / `SCSetBountyDone` / `SCBountyPaid` | `0x067` / `0x1F4` / `0x1D1` / `0x0C8` | **не подтверждены** | правила без тела, классов в C# нет — нужен REA |
| `SCDominionData` | `0x1F8` | **подтверждён (REA + лог)** | reader `sub_39ADEB40`: порядок полей совпадает, `ObjId` читается `Bytes(3, "bc")`, а не dword; `nationalMonumentDbId` — опциональный `Begin/End`, в level 5 присутствует. Лог: `8F 01 00`, затем `TerritoryData.Id=1`, `Id2=4771`, `max_dominion_buildings=35`; после исправления таймеры читаются без сдвига (`bdm=2400`, period=5, `UnkData.Id=1683`) |
| `SCDominionTaxChanged` | `0x079` | **подтверждён (REA)** | reader `sub_399298C0`: `u16 type`, `i32 peaceTaxMoney`, `i32 peaceTaxAAPoint`, `bool balanced`; `SCDominionTaxChangedPacket` пишет ровно это |
| `SCHeroRankingList` | `0x014` | **подтверждён (REA 3.5)** | serializer `0x3992B760`: `{u32 type, u32 leadership, u32 score, u32 rankCount, rankCount × {u32 type, u32 leadership, u32 score, u32 type}}`, объект 1628 байт. `CSHeroRequestRankData` (`0x0EF`) reader `0x39931440`: `{u32 type, u32 division}`. `0x104`/`0x276` в таблице пакетов 3.5 отсутствуют — это не S2C опкоды |
| `SCSiegeState` / `SCSiegeDeclared` / `SCSiegeMember` / `SCSiegeReinforce` / `SCSiegeAlert` / `SCSiegeSubHq` | `0x164` / `0x1A4` / `0x22F` / `0x026` / `0x26B` / `0x0C5` | **подтверждены IDA** | обёртки `SCSiegeState_0x164`/`SCSiegeDeclared_0x1A4`/`SCSiegeMember_0x22F`/`SCSiegeReinforce_0x026`/`SCSiegeSubHq_0x0C5` вызывают `sub_39925DB0/E30/E80/E60/FD0`. `0xC5` в логе был `level=1` с 10-байтным телом — это другой level, а не `SCSiegeSubHq` level 5; класс соответствует IDA |
| `SCWorldQueue` | `0x1D3` | **подтверждён, C# неполон** | `{u8 worldId, u8 usergrade, u16 myTurn, u16 normalLength, u16 premiumLength, u32 dummyWaitTime}` = 10 байт; `SCWorldQueuePacket` пишет только 8 (нет `dummyWaitTime`), `usergrade` трактует как `bool isPremium` (по значению 0/1 совместимо) |
| `SCCooldowns` | `0x1DF` | **подтверждён (REA)** | reader `sub_39922220`: `i32 skillCount`, затем `(u32 id, u32 total, u32 remaining)`; `i32 tagCount`, затем такие же тройки. `SCCooldownsPacket` пишет ровно это |
| `CSEventCenterAddAttendance` / `SCDbAttendanceTime` | `0x019` / `0x252` | **подтверждены (REA + лог)** | C2S: `u32 eventId`; S2C: `bool result`, `i64 dbAttendanceTime` (Unix seconds). Обработчик добавлен |
| `SCAccountAttendance` | `0x298` | **подтверждён (лог)** | 31 × `i64` Unix-секунд, по одному слоту на день месяца; нулевой слот — день без отметки. Отправляется при выборе персонажа и после `CSEventCenterAddAttendance` |
| `SCScheduledEventStarted` | `0x23D` | **подтверждён** | `{u32 id, i32 v[21], i32 changes, u8 priority, u8 startDate, u8 periodDate, u8 hour, u8 min, i32 periodMin, u8 weekDay, str openMsg}` — как в Rust `npcs/schedule_events.rs` |
| `SCScheduledEventEnded` | `0x111` | подтверждён по правилам | `{u32 id, str closeMsg}` |
| `SCFestivalZoneState` | `0x040` | существует в 3.5 | `{u16 type}` (в C# только константа) |
| `CSHeroRankingList` | `0x0F1` | **в таблице 3.5 есть, в логах не встретился** | клиент также шлёт `CSHeroRequestRankData` (`0x0EF`); ответ — `SCHeroRankingList` `0x014` (см. выше). `SCHeroList` (`0x078`) — отдельный список: `u32 count`, затем `{u32×4, u32 ranking, u32 score, u32 accumPoint, u8}` на запись |
| `CSRequestUIData` | `0x1BB` | **подтверждён** | `{u16 uiDataType, u32 type}` (пример: `uiDataType=1/2, type=90395`) — это механизм quest tracker'а и прочих UI-данных |
| `CSTakeScheduleItem` | `0x09E` | opcode подтверждён, тело нет | клиентский запрос на клейм; тело в правилах пустое — снять REA/логом |

Вывод: достижения, полоса событий, баннеры scheduled events и очередь входа можно
реализовывать **сразу** — их провод подтверждён реальным 3.5-логом. Dominion/Siege и
Hero-ranking требуют восстановления раскладки по 3.5-дампу до кодирования пакетов;
серверную часть (БД, состояние, правила) можно начинать независимо.

Ограничение использованного IDA-адаптера: в текущей конфигурации REA доступны инвентарь
процедур/строк и псевдокод по известному адресу, но **нет** xref/чтения байт/дизассемблера,
поэтому восстановление новых обработчиков статикой требует либо IDA GUI, либо доработки
регистрации (`hexrays`), либо опоры на PDEC-логи и декомпиляцию 10.x.

---

## 4. Каталог по разделам исходного документа

Формат: **Пункт Rust** → что берём → состояние C# → Rust-референс → цель в C# → оценка.

### 4.1 Крупные системы

| Пункт | Что берём | C# | Rust | Оценка |
|---|---|---|---|---|
| Castles/Dominion/Sieges | Персистентность доминионов, календарь (auction→declare→warmup→battle→peace), налоговый реестр, захват вышек/осадные лагеря, HQ, roster-лимиты, seals | Dominion-персистентность, календарь, тела пакетов, рантайм фаз, ростер по персонажу, `SCSiegeDeclared`, таймеры/команды в `SCSiegeState`, лимиты из `siege_settings`, волна подкреплений (`SCSiegeReinforce`), печати участников, гейт `siege_items`, привязка offense-HQ, спавн defense-HQ (`3410`), телепорт `17046/20950`, валидация property-tax 0..50 и часовой кулдаун; накопление/выплаты налогов и лимиты на захват — нет | `systems/housing/dominion/*` (~10 тыс. стр. + тесты), `systems/social/dominion/*` | **XL**, фазами |
| Player Nations & Diplomacy | Независимость гильдии → нация, приглашения/выход, переименование, монументы, вражда/дружба с таймерами | stub | `systems/social/nation/*` (3,2 тыс.) | **L** |
| Achievements | Полный runtime: трекинг `char_records`, оценка `complete_num`/`complete_or`, каскад, награды с переполнением в почту, снапшот при входе | data-only; **провод `SCAchievements`/`Changed`/`Completed` подтверждён 3.5-логом** | `systems/social/achievement*.rs` (5,3 тыс.) + `rust/docs/achievement-hook-audit.txt` | **M–L** |
| Rankings | Очки арены/рыбалки, периоды, выплаты, доски; затем UI-пакеты | нет; клиент **сам шлёт `CSHeroRankingList` 0x0F1 при входе** (пустое тело), ответ `SCHeroRankingList` не подтверждён | `systems/social/ranking_*.rs` (4,1 тыс.) | **L** (без UI — M) |
| Bounties | Реестр залогов, стек по цели, выплата при аресте, broadcast | stub | `systems/social/bounty*.rs` (1,4 тыс.) | **M** |
| Schedule items | Прогресс по аккаунту, окна, клеймы, mail overflow, mileage | data-only; **провод `SCScheduleItemUpdate` подтверждён 3.5-логом** | `systems/npcs/schedule_item*.rs`, `schedule_items.rs` (4,1 тыс.) | **M** |
| Launcher | — | — | — | **не переносим** |

### 4.2 Подземелья, арены, боссы, события

| Пункт | Что берём | C# | Rust | Оценка |
|---|---|---|---|---|
| Dungeon encounters (Sharpwind и др.) | Архитектуру encounter-хуков (room events, boss signals, cleanup), а не контент 1.2 | encounter-системы нет; у Sharpwind/Palace Cellar/Burnt Castle/Hadir/Kroloal/Howling Abyss **ноль `indun_events`**, только статические спавны | `systems/instances/encounters/*` | **L** (каркас 15–25 pd) |
| Dungeon rules & mentoring | Лимиты эпохи, возвратные забеги, mentor/mentee, парные сундуки, Gilda | нет | `instances/mentoring.rs`, `dungeon.rs` | **S–M** |
| Arenas & battlefields | Next Room, forfeit при опустевшей команде, корректное распределение очков и ranking-выплаты | раунды/матчмейкинг и Next Room работают; forfeit по `time_unearned_win` сделан; ranking-выплаты — нет | `instances/instant_game.rs` (2,4 тыс.) | **S–M** (сверка) |
| World bosses | Приёмы: egg-driven spawn, наследование агро, sea-range visibility | нет | `instances/encounters/{red_dragon,kraken}`, npcs | **S** каждый (контент 3.5 отдельно) |
| Rifts / seasonal events | Планировщик волн/целей + баннеры | баннеры `SCScheduledEventStarted/Ended` по allow-list `game_schedules` сделаны; волны/цели — нет | `npcs/schedule_events.rs`, doodad-скрипты | **M–L** |
| TowerDef (не в документе, но в Rust) | Runtime 99 сценариев, волны, цели, награды | только пакеты | `instances/tower_def.rs` (1,8 тыс.) | **M** |

### 4.3 Бой, скиллы, баффы, смерть

| Пункт | Что берём | Наш C# | Rust | Оценка |
|---|---|---|---|---|
| Fixed-damage DoT split | Делить `FixedMin/Max` на тик (сейчас fixed перезаписывает уже делённый урон) | **баг** `DamageEffect.cs:273-315` | `skills/effects/combat.rs` | **S** |
| Close-range archery penalty | Использовать `FormulaKind.DamageMultiplierByRange` | формула объявлена, не читается | `skills/effects/combat.rs` | **S** |
| PvE level damage bonus | `DamageBonusMultiplierByLevel`/`Penalty…` | **сделано**: строка 20 применяется к персонажу по NPC (без манекенов/осадных орудий) | `skills/effects/combat.rs` | **S** |
| Final attribute caps + Flexibility/Bull's Eye по формулам | Убрать хардкод 5300/8000/90/105 | **сделано** для 90/105: формулы 24/25/26 (`FacetsForBullsEye`/`FlexibilityRatio`/`FlexibilityBonus`) с native-fallback; `5300` оставлен как в референсе | `skills/stats.rs`, `effects/combat.rs` | **S–M** |
| Honor modifiers | Модификаторы урона/наград за честь | атрибуты не используются | `skills/combat/*` | **S** |
| Shared cooldown tags persist | Сохранять теги, а не только end-time | **сделано**: `character_cooldowns` (type 0/1) + `SCCooldowns` при входе; раскладка снята с 3.5-лога (`0x1DF`, count + тройки id/total/remaining) | `skills/*` | **S** |
| Cast pushback | `CastingCancelPercent`/`CastingDelayTime`, `StopCastingOnBigHit` | partial: движение отменяет `CastingCancelable`/`StopCastingByTurn`; delay/big-hit — нет | `skills/cast_validation*` | **S** |
| Rank-based mana/cast time | Пересчёт по рангу скилла | частично (по ability level) | `skills/skill/*` | **S–M** |
| `MateMakeGetUp` | Доделать эффект | TODO | `skills/effects/special/*` | **S** |
| Buff: stealth angle/range | `DetectStealthRange*` | только тег-проверка | `skills/buffs/*` | **S** |
| Buff: Arc Lightning bounces | Ограничение целей/дальности отскока | нет | `skills/*` | **S–M** |
| Death: SCSkillUpgraded, Nui's Favor, Beginner's Blessing, no-penalty NPC, short falls | Набор фиксов | частично | `skills/combat/death.rs`, `skills/*` | **M** |

### 4.4 AI, пасфайндинг, коллизии, физика

| Пункт | Что берём | Наш C# | Rust | Оценка |
|---|---|---|---|---|
| NPC groups | Формации, лидер, шаринг агро, возврат после боя, респавн недостающих, city guards assist | runtime-формации (`formation_tension`, move leader, offsets) сделаны; шаринг агро, `aggro_link_*` и частичный респавн `enable_respawn` — тоже; city guards assist — нет | `ai/*` (54 тыс.), `npcs/*` | **M–L** |
| A* | Кумулятивная g-стоимость, приоритетная очередь open-set, cross-sector links | **баг** `PathNode.cs:265` + линейный open-set | `ai/*`, `world/*` | **M** |
| Funnel smoothing | String-pull вместо только Douglas–Peucker | нет | `ai/*` | **M** |
| Collision/water | Точечно: течения в hull physics, наклонная вода, density | partial | `physics/*`, `world/*` | **L** (низкий приоритет) |

### 4.5 Транспорт, корабли, верфи, питомцы, трансферы

| Пункт | Что берём | Наш C# | Rust | Оценка |
|---|---|---|---|---|
| Ship spawn placement | Item cast + поиск свободной воды/суши | partial | `vehicles/*` | **M** |
| Скорости/оснастка/пушки/сиденья | Калибровки и сокеты | оснастка: `CSChangeSlaveEquipment` — TODO-лог | `vehicles/*` | **M** |
| Shipyard persistence | Персистентность стапелей и прогресса | **сделано**: таблица `shipyards`, восстановление в мир, шаг/действия/hp | `vehicles/*`, SQL `shipyards` | **S–M** |
| Mates/pets | Сертификаты, injured/downed, HealPet, riding XP, expiry | partial | `vehicles/*` | **M** |
| Public transfers boarding | `CSBoardingTransfer`, резерв мест | **сделано**: посадка/высадка по `tl`/`ap`, места из `attach_anims`, дистанция; резерв мест на модели — частично | `vehicles/*` | **S–M** |

### 4.6 Экономика

| Пункт | Что берём | Наш C# | Rust | Оценка |
|---|---|---|---|---|
| Auction | Live-нотификации продавцу/перебитому, сортировка по `EndTime`, депозит, разница при self-outbid, siege-лоты | partial: сортировка, self-outbid и live-нотификация продавцу (`SCAuctionMessage`) сделаны; депозит/siege-лоты — нет | `economy/auction.rs` (1,9 тыс.) | **M** |
| Trade | Частичные стеки, qty 0 = весь стек, отмена при смерти/телепорте/дистанции | **нет** | `economy/trade.rs` (1,8 тыс.) | **M** |
| Craft | Learned recipes, grade материалов, multi-pack | **нет** | `economy/craft.rs`, `craft_learning.rs` | **M** |
| Shop limits | Лимиты покупок на аккаунт | работает в ICS | `economy/shop_limits.rs` | **S** |
| Premium/loyalty | Персистентный статус, expiry, поинты, hourly loyalty | лог-заглушка; тела `SCPremiumPointChanged`/`BuyCount`/`BonusList` не подтверждены | `economy/premium_service.rs`, `services/premium.rs` | **M** |
| Specialty packs | 22 ч выплата, mail-заголовки, квест-стартовые предметы, партийные роллы | partial | `economy/specialty.rs`, `loot.rs` | **M** |
| Fishing | Cast-bound lifecycle, школы, fish finder, единая выплата, вес трофея | partial | `economy/fishing.rs` | **M** |

### 4.7 Предметы, инвентарь, почта, UCC

| Пункт | Что берём | Наш C# | Rust | Оценка |
|---|---|---|---|---|
| Stack merge | Учитывать флаги/UCC/bind при слиянии | **сделано**: `ItemStackRules.CanMerge` (шаблон/грейд/флаги/UCC/таймеры) | `economy/inventory/*` | **S** |
| Pickup limits / equip reqs | `pickup_limit`, `level_limit`, `char_gender` | загружаются, не проверяются | `economy/inventory/character.rs` | **S** |
| Fish to empty slot / glider restore | Поведение | partial | `economy/*` | **S** |
| Regrade/lunagem/lunafrost | Eligibility guard, socket limits, Lunafrost | partial, Lunafrost нет | `economy/item_effects/*` | **M** |
| XP-to-item, coinpurse/sealed box | Эффекты с откатом при неудаче | нет | `economy/item_effects/rewards.rs` | **S–M** |
| Mail | Retention/expiry, registered postage, sent-tab live, receiver-opened | retention/expiry сделаны (окна 5/30 и 5/90, возврат/удаление); registered postage/sent-tab live — нет | `economy/mail/*`, SQL `mail_retention` | **M** |
| UCC | Несколько загрузок за сессию, split стоимости | **сделано**: несколько загрузок за сессию, handle освобождается, состояние чистится при дисконнекте | `stream/ucc.rs` | **S** |

### 4.8 Дома

| Пункт | Что берём | Наш C# | Rust | Оценка |
|---|---|---|---|---|
| Placement/deco checks | Полные проверки footprint/категорий/оверлапа, декор-кап, `CSStartInteraction` | налоги/продажа работают; **placement-проверок и декор-капа нет**, `CSStartInteraction` знает только NPC/Mate | `housing/*` | **S–M** |
| Taxes/sales | Prepaid период, grace, advance, late fees, appraisal difference | зрелый | `housing/*`, SQL `housings_sale_certificates_paid` | **S–M** |
| Building HP / Burning decay | Персистентное HP и видимое выгорание | **HP сделано**: таблица `housing_health`, загрузка/сохранение, кламп; выгорание — нет | `housing/*`, SQL `housing_health` | **S–M** |

### 4.9 Социалка

| Пункт | Что берём | Наш C# | Rust | Оценка |
|---|---|---|---|---|
| Guild rename/sponsor/rank checks | Полный набор | rename/спонсор — нет | `social/expedition/*` | **M** |
| Families | Титул, 8-местный лимит, offline removal | **исправлено**: лимит 8, проверки приглашения, безопасные lookup'ы | `social/family.rs` | **S** |
| Teams/friends/chat | Kick/leave/dismiss, area-invite, GM mute, каналы | partial, mute нет | `social/team/*`, `chat.rs` | **M** |
| Duels | Countdown, shared allegiance pets/vehicles, 1 HP finish, draw | **сверено/дополнено**: обратный отсчёт, 1 HP, ничья уже были; добавлены валидация запроса/дистанции и фракция питомцев/транспорта | `social/duel.rs` | **S** (сверка) |
| Crime/jury/trials | Jury selection, jail persistence, arrest notices, pirate return | каркас — заглушки | `social/trial/*`, `crime.rs` | **L** |
| Zone conflicts | Tension 0 после рестарта | **исправлено**: зоны со счётчиком стартуют с Tension (ранее все в Conflict) | `social/zone_conflict.rs` | **S** (сверка) |

### 4.10 Квесты и катсцены

| Пункт | Что берём | Наш C# | Rust | Оценка |
|---|---|---|---|---|
| Quest engine fixes | Turn-in scoping, doodad reward choice, restart main quest, timers, escort/follow, spheres, summed quotas | ядро зрелое; **нет escort/follow, doodad-phase act — no-op, таймеры не персистятся, restart-main-quest — лог** | `quests/*` (31 тыс.), `docs/wiki/Quest-Audit.md` | **M** |
| Cinematics | Objective tracking + восстановление после катсцены | partial | `quests/cinema.rs` | **S–M** |
| Zone/spawn/loot data | Методику аудита и world-backfill, не сами ID | — | `quest_audit`, `SQL/patches` | **S** (метод) |

### 4.11 NPC, дудады, порталы, мир

| Пункт | Что берём | Наш C# | Rust | Оценка |
|---|---|---|---|---|
| Doodad phases | Mining/shearing/Bubble/OpenPaper, `once_one_man`, рост, public farm | partial: `once_one_man` держит аттачменты и timed-взаимодействия; остальные фазы/рост/public farm — нет | `npcs/doodad/*` | **M** |
| NPC interaction skills | Authored interaction-set skills | **сделано**: набор `npc_interactions`, раскладка 0x10F (u32 id + `mkeys`), дистанция 3 м + радиус модели | `npcs/*` | **S** |
| Portals | Safe Portal Mode, cooldown 10 с, book delete/re-discover, navi signs | partial: сделаны кулдаун 10 с и `SCUnitPortalUsed`; safe mode/book/navi — нет | `npcs/portal/*` | **S–M** |
| World clock | Wall-clock-производное время, непрерывное через рестарт | **сброс на 12:00** | `managers/time.rs`, `config/world.rs` (`GameTimeOffset`) | **S** |

### 4.12 Логин, сервисы, GM, WebAPI

| Пункт | Что берём | Наш C# | Rust | Оценка |
|---|---|---|---|---|
| World-capacity queue | Очередь, позиция, отмена, общий лимит | класс `SCWorldQueuePacket` есть, но нет `dummyWaitTime`; очередь не ведётся | `aaemu-login/src/controllers/queue.rs`; **провод подтверждён 3.5-логом** | **M** |
| Lobby edit / starter gear / names / relog | Pre-creation edit, слоты хотбара, Unicode, мгновенный релог | starter gear есть, rename нет | `login/*`, `services/character*.rs` | **M** |
| Character rename | Полный сервис (почта, гильдия, клиенты) | нет | `services/character_rename.rs` | **M** |
| Beauty salon | Пустые слоты волос | **исправлено**: валидация модели, сертификат до изменения, лысина/пустой слот | `services/beauty_salon.rs` | **S** |
| Music/artistry | Лимиты композиции, uncached notes | **сделано**: `music_note_limits` по Artistry, проверка текста/владения, tooltip-флаг ответа | `services/music.rs` | **S** |
| Quest tracker | Бинарный заголовок + чекбоксы | нет; **клиент шлёт `CSRequestUIData` 0x1BB** `{u16 uiDataType, u32 type}`, ответ `SCResponseUIData` уже есть в C# | `services/ui_data.rs` | **M** |
| GM commands | `/rename`, `/mail`, `/premium`, `/mute`, `/bounty`, `/dominion`, `/siege`, `/jury`, `/imprison` | 91 команда, этих нет | `services/commands/scripts/*` | **S** каждая |
| WebAPI | `GET /online`, `GET /dominions`, расширенный `/status` | есть часть | `services/webapi/controllers/*` | **S** |

---

## 5. Дорожная карта

### Фаза 0 — «быстрые победы» (1–2 недели, 8–12 pd)

Цель: убрать очевидные баги и закрыть эксплойты, не трогая протокол.

1. World clock: выводить время из wall clock + `GameTimeOffset` в `Config.json`
   (`TimeManager.Start`, `CSInstanceLoadedPacket`). DoD: рестарт не сбрасывает время.
2. Fixed-damage DoT split (`DamageEffect.cs`). DoD: unit-тест «fixed 1000 за 5 тиков = 200×5».
3. Equip requirements: `LevelLimit`, `CharGender` при экипировке. DoD: тест на отказ.
4. Trade: qty 0, частичные стеки, отмена по death/teleport/distance. DoD: flow-тест.
5. Regrade eligibility + pick-up limits. DoD: тесты отказов.
6. GM/WebAPI pack (`/rename`, `/mail`, `/premium`, `/mute`, `/bounty`, `/jury`, `/imprison`,
   `/dominion`, `/siege`, `GET /online`, `GET /dominions`).
7. Сверка с Rust-списком «C# bugs noticed» (Приложение Б): отметить «уже исправлено» /
   «исправить».
8. `SCWorldQueuePacket`: добавить `dummyWaitTime` (провод подтверждён логом).
9. Завести `SCScheduledEventStartedPacket`/`SCScheduledEventEndedPacket` по
   подтверждённой раскладке (пригодятся для rifts/фестивалей).

### Фаза 1 — контентные системы (3–5 недель, 22–30 pd)

1. **Achievements** — БД `character_achievements`, `character_records`; `CharacterRecords`
   (high-water), `AchievementManager` (evaluate/refresh/complete/reward), хуки
   (kill, level, quest, item, gold, craft, auction, duel, party/guild/family/nation, playtime),
   снапшот при входе, mail overflow. DoD: 10 контрольных достижений с реальными данными 3.5.
2. **Schedule items** — `account_schedule_items`, тик онлайн-времени, окна, клейм,
   `SCScheduleItemUpdate`, mail overflow, mileage. DoD: HUD-полоса заполняется.
3. **Bounty** — `bounty_pledges`, стек залогов, permit TTL, выплата при аресте,
   `SCUnitBountyMoney`, `SCBountyList/Paid` (после верификации 3.5), broadcast.
4. **TowerDef** — `tower_def_occurrences`, календарь, волны, цели, награды,
   `SCTowerDef*`. DoD: один сценарий проходится end-to-end.

### Фаза 2 — экономика и сервисы (4–6 недель, 25–35 pd)

1. **Mail lifecycle**: expiry/retention, return, registered postage, receiver-opened,
   live sent-tab.
2. **Premium**: `premium_services`, статус/expiry/points, каталог, hourly loyalty,
   `SCPremiumPointChanged`, `SCPremiumServiceBuyCount/BonusList`.
3. **Craft pack**: learned recipes (`character_crafts`), grade-материалы, multi-pack,
   `SCCraftFailed`.
4. **Auction pack**: сортировка по `EndTime`, live-нотификации, self-outbid разница,
   siege-лоты.
5. **Fishing**: cast-bound lifecycle, школы, finder, единая выплата, вес.
6. **Specialty packs**: 22 ч, mail-заголовки, квест-стартовые предметы, партийные роллы.
7. **Player services**: rename, beauty salon, music/artistry, quest tracker.
8. **Login queue** + maintenance → world select.

### Фаза 3 — социальные и боевые системы (6–10 недель, 40–60 pd)

1. **Rankings**: загрузка `ranks/rank_scopes/rank_rewards`, очки арены/рыбалки,
   периоды и выплаты, `SCRankAlarm`; обработчик `CSHeroRankingList` (клиент шлёт его
   сам при входе) и ответ `SCHeroRankingList` — после восстановления раскладки ответа.
2. **Crime/trial pipeline**: подбор присяжных, jail timer + persistence, arrest notices,
   pirate return, `SCAskImprisonOrTrial`, `SCCriminalArrested`.
3. **NPC groups + AI**: формации, лидер, шаринг агро, guard assist, respawn группы;
   A* g-cost + priority queue + funnel.
4. **Combat/buff pack**: оставшиеся формулы, stealth angle/range, Arc Lightning,
   death-фиксы (SCSkillUpgraded, Nui's Favor, Beginner's Blessing).
5. **Mentoring + instance rules**.
6. **Vehicles/mates/transfers pack**.

### Фаза 4 — крупные системы (2–4 месяца)

1. **Dominion/Siege** фазами:
   * 4a: персистентность (`dominions`), claim, налоговый реестр, `SCDominion*`.
   * 4b: календарь и объявление, `SCSiegeDeclared/State`.
   * 4c: участники, roster-лимиты, волна подкреплений, печати, offense-HQ и
     спавн/телепорт HQ — сделано.
   * 4d: guard towers, siege shop, farm looting, outcome credit.
2. **Player nations**: независимость, приглашения/выход, переименование, монументы,
   вражда/дружба, national tax rate.
3. **Dungeon encounter framework** + 1–2 данжа 3.5 как пилот.
4. **Rifts/seasonal events** на существующем `game_schedules`.
5. **Housing**: persisted HP/Burning decay, полные placement-проверки.

---

## 6. Инфраструктурные предпосылки

1. **Миграции БД.** Новые таблицы — в `SQL/updates/YYYY-MM-DD_*.sql` (идемпотентно) и в
   базовую схему `SQL/aaemu_game.sql`. Готовые определения можно брать из
   `AAEmu-1.2-Rust/SQL/updates/`:
   `2026-10-13_aaemu_game_achievement_progress.sql`, `..._schedule_items.sql`,
   `2026-10-15_aaemu_game_ranking.sql`, `2026-11-02_aaemu_game_bounty.sql`,
   `2026-10-13_aaemu_game_dominion_authority.sql`, `2026-11-03_aaemu_game_nations.sql`,
   `2026-11-04_aaemu_game_premium_services.sql`, `2026-10-20_aaemu_game_shipyards.sql`,
   `2026-11-04_aaemu_game_character_crafts.sql`, `2026-11-08_aaemu_game_mail_retention.sql`.
2. **Feature-флаги.** Новые системы включать через `FeaturesManager`/`Feature` и
   `Config.json` (по образцу `Housing.SiegeCalendar` в Rust). Это позволяет мержить
   частично готовые системы.
3. **Хуки событий.** У нас уже есть `UnitEvents`/`CharacterEvents` (kill, damage, item,
   quest, talk, gather). Для достижений/рейтингов добавить единый фасад
   `ReportAchievement(...)` и очередь при удержании блокировок (как
   `achievement_hooks.rs`).
4. **Чистые правила + тесты.** Логику оценки (achievements, schedule items, siege calendar)
   выносить в отдельные классы без БД/пакетов и покрывать `AAEmu.UnitTests` по образцу
   Rust pure-rule модулей.
5. **3.5-оракул для пакетов.** Для новых S→C пакетов использовать уже имеющуюся базу:
   `D:\AA-dump\3503AAC\x2game_dump.dll.i64` (IDA, 79 512 процедур),
   `CSOffsets.cs_IDA.txt`/`SCOffsets.cs_IDA.txt` (готовые имена+opcode),
   логи PDec в `O:\DEVELOPMENT\archeage\SRC\.d-logs`. Разбор лога:
   `PdecLog.exe <*.d> --rules Rules_Archeage3503AAC.xml --out <*.jsonl> --hex`
   (`IndexDll=7`); профиль **`Rules_Archeage3503AAC.xml`**, не `Rules_Archeage3503.xml`.
   Контрольная база 10.x: `D:\AA-dump\10.0.2.13-cn\x2game-dev_dedicate.dll.i64`
   (только для сверки идей, не для opcode 3.5). Методику фиксировать в `Docs/Packets/*`
   (как `AAC3500_CaptureAudit.md`).
6. **Порядок работы с пакетами.** Сначала снять/найти пакет в 3.5-логе, затем при
   необходимости подтвердить обработчик в IDA, и только потом писать код пакета с
   unit-тестом на байты. Обратный порядок (сначала C#-класс) уже дал классы с
   неподтверждённым телом (`SCAchievementReseted`, `SCBounty*`, `SCSiege*`).
7. **Пометки уверенности.** В коде и документации различать «подтверждено 3.5-клиентом» и
   «предположено» (Rust делает это через `EVIDENCED`/`INFERRED`) — это резко снижает цену
   ошибок при переносе.

---

## 7. Риски и их снятие

| Риск | Проявление | Снятие |
|---|---|---|
| Дрейф протокола 1.2→3.5 | Пакет собран, клиент его игнорирует/рвёт соединение | Не копировать тела пакетов; верифицировать по 3.5-дампу и capture-логам; пакетные тесты |
| Дрейф данных | 1.2: `schedule_items.premium_grade_id`, 1.2-текстовые bool; 3.5: `kind_id/kind_value`, int-bool | Сверять схему `compact.sqlite3` перед портом каждого загрузчика (в 3.5 bool уже int) |
| Разные ID контента | Квесты/NPC/скиллы 1.2 не совпадают с 3.5 | Переносить правила/каркасы, контент брать из 3.5-данных |
| Регресс в зрелых системах | Trade/craft/housing/mail уже работают | Менять точечно, под feature-флагом, с regression-тестами |
| Недооценка объёма | Siege/Nations содержат десятки взаимодействий | Фазирование, вертикальные срезы, DoD на каждую фазу |
| Производительность | Тики достижений/рейтингов на каждом событии | Пакетная обработка, high-water, очередь, профилирование |
| Однопоточные блокировки | Дедлоки при отчётах из-под item-транзакций | Очередь отчётов после снятия блокировок (как в Rust) |

---

## 8. Приложение А. Таблицы, которых нет в AAC3500

Проверено по `SQL/aaemu_game.sql` и `SQL/updates` нашего репозитория:

`character_achievements`, `character_records`, `character_rank_scores`,
`rank_period_payouts`, `bounty_pledges`, `account_schedule_items`, `account_attributes`,
`account_shop_purchases`, `dominions`, `dominion_siege_participants`, `nations`,
`nation_relations`, `nation_relation_offers`, `premium_services`, `shipyards`,
`tower_def_occurrences`, `doodad_spawn_states`, `character_crafts`, `character_cooldowns`
(заведено: `character_cooldowns` для скилловых и теговых строк; `character_skill_cooldowns`
остаётся для старых Memory Ember-записей и читается при входе).

Готовые DDL — в `AAEmu-1.2-Rust/SQL/updates/2026-*` и `SQL/aaemu_game.sql`
(адаптировать типы/индексы под наш стиль).

---

## 9. Приложение Б. Баги C#, замеченные в Rust (что проверить у нас)

Из `rust/crates/aaemu-game/PORTING.md` §«C# bugs noticed». Отмечено, что уже
подтверждено/исправлено в нашем форке.

| Баг | Применимость к AAC3500 | Действие |
|---|---|---|
| Двойная отправка `SCUnitsRemoved`/`SCDoodadsRemoved` в соседних регионах | **уже исправлено**: `GetNeighbors()` включал свою клетку, теперь пропускается | `fix(world): stop duplicate visibility packets for the own cell and gimmicks` |
| Двойной показ child-объектов при первом `AddVisibleObject` | **уже исправлено** тем же изменением (своя клетка не обрабатывается дважды) | — |
| `SCUnitState` добавляет баффы 8000011/8000012 | **не применимо**: в коде таких баффов нет | — |
| `SCUnitMovements` без move-type байта | **исправлено**: добавлен байт дискриминатора | `fix(packets): write the move-type byte in SCUnitMovements` |
| Двойной запуск `RegisterIndunEvents` | **исправлено**: регистрация идемпотентна | `fix(indun): register dungeon events once` |
| Двойное списание входного предмета в инстанс | **исправлено**: проверка только читает, предмет списывается один раз при создании | `fix(indun): charge the entry item once when a dungeon is created` |
| `QuestActObjZoneMonsterHunt` никогда не завершается (`count > Count`) | **исправлено**: `>= Count` | `fix(quests): complete zone monster hunts at the target count` |
| Инвертированная проверка «spawn all» в расписаниях | **исправлено**: `SpawnAll` спавнит, когда расписание разрешает | `fix(spawn): fix the inverted SpawnAll guard and duplicate random spawns` |
| Дублирование id при `DoRandomSpawn` | **исправлено**: без предварительного `Create`, все члены группы трекаются, без повторного `Spawn()` | `fix(spawn): fix the inverted SpawnAll guard and duplicate random spawns` |
| `FinishRolling` выбирает случайного среди всех (не максимум) | **исправлено**: побеждает наибольший бросок | `fix(loot): award the loot dice to the highest roll` |
| Утечка item id при loot-гранте | **исправлено**: id больше не резервируется впустую | `fix(loot): stop leaking an item id on every non-tradepack loot grant` |
| Осиротевшие строки `slot_type Mail` при merge в стек | **покрыто** удалением слитой строки при загрузке | `fix(items): drop merged stack rows when loading user items` |
| `ItemManager.LoadUserItems` не удаляет слитую строку (предметы «воскресают») | **исправлено** | `fix(items): drop merged stack rows when loading user items` |
| `SplitOrMoveItemEx` присваивает owner источника | **уже закрыто**: владелец форсируется по контейнеру | — |
| `FriendManager.Load` ключует по `id` вместо `(id, owner)` | **исправлено** | `fix(friends): key the loaded friend rows by (id, owner)` |
| `CharacterSkills.Load` переучивает скиллы через `AddSkill` | **исправлено**: строки грузятся как сохранены (уровень/шаблон) | `fix(skills): load saved skills as stored instead of re-learning them` |
| `BindType.HasFlag` на enum без флагов | **исправлено**: сравнение по значению | `fix(items): compare ItemBindType by value instead of HasFlag` |
| `ExpandSlot` не отправляет MoneyChange | **исправлено** | `fix(inventory): send the money change when expanding slots` |
| `Specialty.VendorExist` читает колонку `id` | **не применимо**: в 3.5 читается `vendor_exist` | — |
| `AchievementGameData` читает bool как int (1.2-текст `'t'`) | **не применимо**: в 3.5 bool — int | — |
| Dispel vs natural expiry | **уже разделено** (`Buff.cs`) | — |
| Height damage multiplier | **уже есть** (`DamageEffect.cs`) | — |
| AoE diminishing | **уже есть** (`AoeDiminishing.cs`) | — |
| Shared cooldown tags | **уже есть** (`UnitCooldowns.cs`) | — |

---

## 10. Что не переносим

* `aaemu-launcher` (1.2 Trion `archeage.exe`), `aaemu-testclient`, `aaemu-clientdriver`,
  Bevy-протокол — это инструменты 1.2-стека.
* Тела пакетов 1.2 и их тесты; любые opcode-таблицы 1.2.
* Контент 1.2: квесты, NPC-расстановки, данжи, награды, балансные значения.
* Полный порт CryPhysics/навмеша на Rust — у нас своя физика (`AAEmu.Geometry`,
  `Physics/Hulls`); брать только отдельные идеи (течения, наклонная вода).
* Серверные политики, помеченные в Rust как INFERRED и не подтверждённые клиентом,
  если они конфликтуют с 3.5-данными (например, календарь осад 2014 года).

---

## 11. Первый спринт (что делать буквально)

1. `TimeManager` → wall clock + `GameTimeOffset`; убрать хардкод 12:00 из
   `CSInstanceLoadedPacket`.
2. `DamageEffect`: fixed-damage DoT split.
3. Equip requirements (`LevelLimit`, `CharGender`).
4. Trade: qty 0 / частичные стеки / отмена.
5. Завести `AchievementManager`-скелет: `CharacterRecords` + `character_records`,
   загрузка аксессоров в `AchievementGameData`, отправка `SCAchievementsPacket` при входе
   с пустым прогрессом (провод уже подтверждён: пачки по 50, `{u32,u32,i64}`).
6. Добавить миграции `character_records` и `character_achievements`.
7. Переименовать `ScheduleItem.ItemTemplateId` → `ScheduleId` (провод подтверждён:
   `{u32 type, u8 gave, i32 cumulated, i64 updated}`).
8. Перед реализацией осад/рейтингов — восстановить тела `SCDominionData` (порядок
   `TerritoryData`/`SiegeTimers`) и `SCHeroRankingList` по 3.5-дампу; до этого писать
   только серверное состояние и БД.

---

## 12. Статус выполнения

Сделано и закоммичено:

| Шаг | Коммит |
|---|---|
| План портирования | `docs(plan): add Rust 1.2 to 3.5 port plan` |
| Мировые часы от wall clock + `World.GameTimeOffset` | `fix(time): derive the game clock from the wall clock` |
| Разбиение fixed-урона DoT по тикам | `fix(skills): split fixed damage across DoT ticks` |
| Проверка уровня/пола при экипировке | `fix(inventory): enforce equipment level and gender requirements` |
| Лимит `pickup_limit` | `feat(items): enforce authored pickup limits` |
| Полный `SCWorldQueue` + пакеты scheduled events | `feat(packets): complete world queue and add scheduled event packets` |
| Eligibility регрейда и `max_enchantable_grade` | `fix(skills): validate regrade eligibility and grade caps` |
| Частичные стеки в трейде + отмена по смерти/дистанции | `fix(trade): honor partial stacks and cancel invalid trades` |
| Ядро достижений: таблицы, правила, состояние, evaluator, снапшот при входе | `feat(achievements): add record state, evaluator and world-entry snapshot` |
| GM-команда `/achievement` (`/ach`) | `feat(commands): add achievement GM command` |
| Переименование `ScheduleItem.ItemTemplateId` → `ScheduleId` | `refactor(schedule-items): rename the wire type field to schedule id` |
| Продюсеры уровней способностей | `feat(achievements): report ability levels on ability experience changes` |
| Продюсеры playtime/gold/quest/kill/item/skill/labor/regrade + индекс записей | `feat(achievements): wire the main gameplay producers` |
| Тесты правил оценки достижений | `test(achievements): cover the achievement evaluation rules` |
| Продюсеры крафта, предметов, аукциона, дуэлей, вступления в группы, living points | `feat(achievements): track crafting, items, auction, duels and enrollment` |
| Продюсеры смертей (PvP/PvE), wanted-убийств, ремонта и постройки дома | `feat(achievements): track deaths, wanted kills, repairs and housing` |
| Продюсеры продажи specialty-паков и эмоций NPC | `feat(achievements): track specialty sales and NPC emotions` |
| Продюсер очков чести в конфликтных зонах | `feat(achievements): credit zone-conflict honor gains` |
| Dominion: персистентность территорий, налог, `/dominion` | `feat(dominion): persist territory ownership and wire tax changes` |
| WebAPI `GET /dominions` | `feat(webapi): expose persisted dominions at /dominions` |
| Шаринг агро внутри спавн-группы (`aggro_rule_id`) | `feat(ai): share aggro inside a spawned NPC group` |
| Без дублей видимости для своей клетки и гимиков | `fix(world): stop duplicate visibility packets for the own cell and gimmicks` |
| Друзья: ключ `(id, owner)` | `fix(friends): key the loaded friend rows by (id, owner)` |
| Слияние стаков при загрузке: удаление осиротевшей строки | `fix(items): drop merged stack rows when loading user items` |
| `ItemBindType`: сравнение по значению вместо `HasFlag` | `fix(items): compare ItemBindType by value instead of HasFlag` |
| Зона-хант квестов завершается на целевом счётчике | `fix(quests): complete zone monster hunts at the target count` |
| `ExpandSlot`: отправка `MoneyChange` | `fix(inventory): send the money change when expanding slots` |
| Инстансы: однократная регистрация событий | `fix(indun): register dungeon events once` |
| `SCUnitMovements`: байт move-type | `fix(packets): write the move-type byte in SCUnitMovements` |
| Спавн: инверсия `SpawnAll` и дубли в `DoRandomSpawn` | `fix(spawn): fix the inverted SpawnAll guard and duplicate random spawns` |
| Утечка item id при обычном loot-гранте | `fix(loot): stop leaking an item id on every non-tradepack loot grant` |
| Инстанс: списание входного предмета один раз | `fix(indun): charge the entry item once when a dungeon is created` |
| Скиллы: загрузка сохранённых значений без переучивания | `fix(skills): load saved skills as stored instead of re-learning them` |
| Слияние стеков только при совпадении грейда/флагов/UCC/таймеров | `fix(items): only merge stacks that share grade, flags and timers` |
| PvE-бонус урона по уровню (строка 20) | `feat(combat): apply the PvE damage bonus by level` |
| UCC: несколько загрузок за сессию, очистка состояния | `fix(ucc): allow more than one crest upload per stream session` |
| Конфликтные зоны: старт со счётчиком убийств с Tension | `fix(zones): start kill-counter conflicts at Tension` |
| Салон красоты: валидация причёски, сертификат, лысина | `fix(beauty-salon): validate hair and consume the certificate first` |
| Музыка: лимиты композиции, проверка текста и владения | `feat(music): enforce composition limits and song text rules` |
| Аукцион: разница self-outbid, оплата до записи ставки | `fix(auction): charge the delta on a self-outbid and require payment first` |
| Дуэли: валидация запроса/дистанции, фракция питомцев | `fix(duels): validate requests and share the duel faction with pets` |
| Порталы: кулдаун 10 с, эффект использования, локальный телепорт | `fix(portals): enforce the reuse cooldown and unfreeze local teleports` |
| Осады: серверный недельный календарь фаз + `/siege` | `feat(sieges): add the weekly siege calendar and a /siege command` |
| Семьи: лимит 8 и защита от устаревших lookup'ов | `fix(families): enforce the eight-member limit and guard stale lookups` |
| Арены: `UnearnedWin` при опустевшей команде | `feat(arenas): finish a match with an unearned win when a corps empties` |
| AI: ограничения призыва на помощь по `aggro_link_*` | `fix(ai): honor the aggro-link attacker restrictions` |
| Публичный транспорт: посадка/высадка пассажиров | `feat(transfers): implement public transport boarding` |
| События: баннеры allow-list `game_schedules` | `feat(events): announce allow-listed scheduled events` |
| Верфи: персистентность стапелей и прогресса | `feat(shipyards): persist placed shipyards and their build progress` |
| Дома: персистентное HP (`housing_health`) | `feat(housing): persist building health` |
| Почта: окна хранения и истечение писем | `feat(mail): expire mail by retention windows` |
| NPC: отправка авторского набора interaction-скиллов | `feat(npcs): send the authored interaction skill set` |
| Пакет `SCNpcInteractionSkillList` 0x10F: u32 id + `mkeys` | `fix(packets): match the 3.5 SCNpcInteractionSkillList layout` |
| `SCDominionData` 0x1F8: территория/жители по PDEC 3503AAC | `fix(dominion): match the 3.5 SCDominionData layout` |
| Пакеты осад/доминиона по IDA-ридерам + `Id2` территории | `feat(sieges): add the 3.5 siege and dominion packets` |
| Дудады: `once_one_man` ограничивает аттачмент одним местом | `feat(doodads): enforce once_one_man on attachments` |
| NPC: дистанция взаимодействия 3 м + радиус модели | `feat(npcs): enforce the interaction reach` |
| Дудады: `once_one_man` удерживает timed-взаимодействие | `feat(doodads): hold once_one_man during timed interactions` |
| Спавн: частичный респавн членов группы (`enable_respawn`) | `feat(spawn): respawn missing group members with enable_respawn` |
| Каст: отмена при движении (`CastingCancelable`) | `feat(skills): cancel movement-sensitive casts when the caster moves` |
| Осады: `SCSiegeState` на смене фазы и при входе | `feat(sieges): broadcast the siege phase on calendar edges` |
| Осады: реестр участников и `DoodadFuncDeclareSiege` | `feat(sieges): add the siege participant roster` |
| Аукцион: live-уведомление продавцу о ставке/продаже | `feat(auction): notify the seller of a bid or sale` |
| Осады: ростер по персонажу + `SCSiegeDeclared` | `feat(sieges): roster per character and send the declaration` |
| Осады: снимок `SCSiegeState` (владелец, таймеры, команды), лимиты `siege_settings` и волна подкреплений | `feat(sieges): send the state snapshot and enforce roster caps` |
| Осады: печати участников (Guardian/Marching Seal) | `feat(sieges): hand out and reclaim the participant seals` |
| Осады: гейт использования предметов `siege_items` | `feat(sieges): gate item use by the authored siege situations` |
| Осады: привязка offense-HQ к лагерю объявления | `feat(sieges): bind the declaration camp as the offense headquarters` |
| Осады: спавн defense-HQ и телепорт к штабу | `feat(sieges): spawn the defense headquarters and teleport to it` |
| Скиллы: персистентность кулдаунов скиллов и тегов + `SCCooldowns` при входе | `feat(skills): persist skill and tag cooldowns across relogs` |
| Dominion: `SCDominionData.ObjId` — 3-байтный bc, а не dword | `fix(dominion): write the territory object id as a bc` |
| Бой: Bull's Eye/Flexibility по формулам 24/25/26 вместо 90/105 | `feat(combat): use the authored rating formulas for avoidance and criticals` |
| AI: runtime-формации групп по `formation_tension` | `feat(ai): follow the move leader with the authored formation tension` |
| Dominion: property-tax 0..50 и часовой кулдаун | `fix(dominion): validate the property tax rate and its cooldown` |
| События: обработка `CSEventCenterAddAttendance` | `feat(events): handle the event-center attendance request` |
| События: календарь attendance (31 день, БД, выдача) | `feat(events): persist and return the account attendance calendar` |
| Дудады: посадка деревьев/растений на землю | `fix(doodads): settle player-placed doodads on the ground` |
| Логи: beauty bypass 0x187, дедуп удаления предметов, guard shutdown-дудов | `fix(game): handle the beauty bypass and clean the shutdown logs` |
| GM-почта с вложениями `/mail` | `feat(commands): add admin mail with attachments` |
| WebAPI `GET /online` | `feat(webapi): expose the online list at /online` |
| Кости лута: побеждает наибольший бросок | `fix(loot): award the loot dice to the highest roll` |
| Аукцион: сортировка «истекает» по `EndTime` | `fix(auction): sort the expiry view by the actual expiry time` |
| Полоса событий: `account_schedule_items`, тик, клейм, HUD | `feat(schedule-items): add the account event timer runtime` |
| Тесты правил полосы событий | `test(schedule-items): cover the term, claim and reset rules` |
| Dominion: накопление property-tax с счетов домов и выплата казны главой экспедиции | `feat(dominion): accrue and pay out the property treasury` |
| Ранги: загрузка `ranks`/`rank_scopes`/`rank_rewards` и календарные правила | `feat(ranking): load the authored rank boards and calendar rules` |
| Ранги: таблицы очков/выплат, менеджер периодов, `/ranking`, разбор запросов 0x0EF/0x081 | `feat(ranking): persist rank scores and parse the hero requests` |
| Ранги: выплаты закрытых периодов письмами и `SCRankAlarm` по тикам | `feat(ranking): pay closed periods and broadcast the board alarms` |
| Ранги: очки арены из `game_rule_sets` и очки рыбалки на вылове трофея | `feat(ranking): record arena and fishing scores from gameplay` |
| Ранги: пакет `SCHeroRankingList` 0x014 (раскладка + тест) | `feat(ranking): add the hero ranking list packet layout` |
| Nations: таблицы `nations`/`nation_relations`, лимиты, `NationManager`, `/nation`, независимость через эффект 71 | `feat(nations): persist player nations and their relation overlay` |
| Nations: info-окно, список государств и счётчики участников (0x0AA/0x257/0x1A1/0x230) | `feat(nations): serve the nation info and member counters` |
| Nations/Dominion: национальная ставка 0..1000, суточный кулдаун, 0x157/0x220 | `feat(nations): let the king change the national tax rate` |
| Nations: национальный монумент (`siege_zones.monument_doodad_id`) и `/dominion monument` | `feat(nations): place the national monument doodad` |
| Дуды: `/doodad ground <objId>` для старых парящих посадок | `fix(doodads): snap existing doodads to the ground on demand` |
| Ранги: ответ `SCHeroRankingList` по топу доски и делению | `feat(ranking): answer the hero ranking request` |
| Криминал/суд: ответ на `CSRequestJuryWaitingNumber` и `/jury` | `feat(crime): report the jury waiting number and expose jury points` |
| Nations: переименование из клиентского диалога (`CSRenameExpedition`, `is_expedition=false`) | `feat(nations): rename a nation from the client dialog` |

Следующие шаги: полный суд присяжных, иммиграция/дипломатия; остальные пункты каталога.

---

## 13. Спавн NPC (по мотивам ArcheageZones)

Архитектура уже портирована: `SpawnManager`, `ClientNpcSpawnerLoader`,
`NpcSpawner` с окнами, шаблоны `npc_spawners`/`npc_spawner_npcs`, зональный
`ZoneNpcSpawnOrchestrator`. Переписывать с нуля не нужно.

Выполнено:

| Шаг | Коммит |
|---|---|
| Фиксированная модель населения `maxPopulation` + `destroyTime` | `fix(spawn): use the authored population model and destroy window` |
| Полный набор групп из 10.x (382/1568 вместо 158/571) | `data(spawn): restore the full NPC group set from the 10.x game database` |
| Патчер серверных таблиц + стартовый патч групп | `feat(spawn): apply server-table startup patches from SQL`, `data(spawn): ship the complete 10.x NPC group set as a startup patch` |

Также сделано:

| Шаг | Коммит |
|---|---|
| Групповой спавн с формациями (`formation_offset_*`, поворот по yaw) | `feat(spawn): spawn NPC groups with their authored formations` |
| Группа считается одним слотом населения | `fix(spawn): count an NPC group as one population slot` |
| Разброс area/multi-point спавнов по `test_radius_npc` | `feat(spawn): spread area and multi-point spawns by test_radius_npc` |

Осталось (P1–P3):

1. Группы: `enable_respawn` (пока группа целиком переспавнивается через
   min-population/orchestrator) и `formation_tension`; шаринг агро по
   `aggro_rule_id` уже сделан.
2. `save_indun`: персистентность состояния данжевых спавнеров.
3. Spawn/despawn-эффекты (`npc_spawner_spawn_effects`) — проверить, что
   skill-путь `NpcSpawnerSpawnEffect` покрывает все authored-случаи.
4. Диагностика/сравнение наборов спавна по образцу `SpawnSetComparator`.

Источник данных: `compact.server.table.sqlite3` (патчится из
`SQL/patches/server/startup`); 10.x `game_decrypted.sqlite3` — источник
полных групп и оракул для `.g`-геометрии. 10.x `npc_spawners.g` напрямую не
использовать: ID/координаты 10.x не совпадают с 3.5.
