# DakaDaka: перестройка на ECS

Ты перестраиваешь Unity-проект DakaDaka с MonoBehaviour, Netcode for GameObjects и PhysX на Entities, Netcode for Entities, Unity Physics и Character Controller for Entities. Игра должна остаться той же: правила, баланс, вид, сохранения. Меняется устройство кода.

Решения о сети, физике, теле игрока, отрисовке этажа, защите при задержке и порогах замеров приняты 26.12.2026, их не пересматривай. Этаж рисуется на GameObject и переходит на Entities Graphics, только если это покажут замеры на шаге 12. Персонажи и интерфейс остаются на GameObject. План составлен по индексу кода: именам файлов, объявлениям и ссылкам. Содержимого классов автор плана не видел, поэтому код главнее плана.

## Что должно получиться
DakaDaka остаётся той же игрой: те же бои, предметы, этажи и вид. Меняется устройство. Всё состояние рейда лежит в компонентах, его меняют системы в известном порядке, а картинка и звук только читают. Один и тот же код работает офлайн, на хосте и на выделенном сервере.

Переезд закончен, когда:
1. Полный рейд проходит офлайн, на хосте и на выделенном сервере.
2. Добыча, план этажа и урон на эталонных прогонах совпадают со старой игрой.
3. Путь тела укладывается в допуск, управление принято дизайнером.
4. Ссылок между механиками и ссылок против слоёв — 0.
5. В проекте нет Netcode for GameObjects, а к PhysX обращаются только картинка и стенды.
6. Замеры «после» не хуже порогов, спорные строки разобраны и приняты человеком.

## Правила работы
1. **Старая игра работает до конца.** До шага 10 игроки и проверки пользуются старым путём. Старый код меняется только там, где это прямо написано: счётчики замеров и имена двух сборок на шаге 1, перенос правил на шаге 3, реакции на шаге 4, флаг запуска на шаге 10, удаление на шаге 11.
2. **Один шаг — одна ветка.** Следующий шаг начинается, когда выполнено условие готовности предыдущего. Не смешивай два шага в одном запросе на слияние.
3. **Сначала код, потом перенос.** Карта построена по именам файлов, объявлениям и ссылкам. Содержимого классов в ней нет. Перед переносом прочитай файл и подтверди его судьбу. Разошлось — запиши в отчёт.
4. **Поведение не меняется.** Баланс, тайминги и формулы переносятся как есть. Нашёл ошибку в старой логике — запиши её отдельно, молча не исправляй.
5. **У компонента один писатель.** Хозяин указан в справочнике данных. Остальные системы кладут запрос во входящий буфер.
6. **Механики не видят друг друга.** Сборки `Emberdelve.Simulation.*` ссылаются только на `Components` и `Rules`. Новая ссылка между ними — ошибка, а не временное решение.
7. **В симуляции нет GameObject и PhysX.** Никаких `Physics.Raycast`, `Rigidbody`, `UnityEngine.CharacterController`, `Time.deltaTime` и `UnityEngine.Random`. Столкновения — через мир Unity Physics, время — в тиках, случайность — через `DeterministicRng`.
8. **Прогноз не создаёт лишнего.** В группах 4–6 запрос берёт сущности с `Simulate`. Снаряд, реакция и другое разовое действие создаются только при `NetworkTime.IsFirstTimeFullyPredictingTick`.
9. **Файлы Unity правит Unity.** Файл переносится вместе с `.meta`, иначе потеряются ссылки в префабах и сценах. Префабы и таблицы не правь как текст.
10. **Проверка — это запуск.** «Должно работать» не считается. В отчёт идёт вывод проверки. Что не измерено, так и называй: не измерено.

## Перед началом
1. Открой проект и сверь версию Unity: карта составлена для 6000.2.5f1. Запиши коммит, с которого начинаешь.
2. Карта снята с коммита `a807216e7` на 26.12.2026. Если проект ушёл вперёд, перечисли новые, удалённые и переименованные файлы и предложи для них раздел.
3. Прочитай `Docs/HARNESS.md`, `Tools/harness.py` и `Tools/Run-All.ps1`. Выпиши команды сборки, тестов и автоматического рейда.
4. Запусти полный набор проверок до любых правок. Сохрани список того, что уже не проходит: за это новый код не отвечает.
5. Проверь, что можешь запустить выделенный сервер и двух клиентов. Без этого шаги 5–10 проверить нельзя.

## Пакеты
| Пакет | Версия | Для чего |
|---|---|---|
| `com.unity.entities` | 1.4.4 | миры, компоненты, системы, запекание |
| `com.unity.netcode` | 1.10.0 | снимки, прогноз, RPC |
| `com.unity.physics` | 1.4.4 | столкновения и история мира |
| `com.unity.charactercontroller` | 1.4.2 | движение тела |
| `com.unity.entities.graphics` | 1.4.17 | отрисовка этажа, только на шаге 12 |

## Что проверено по документации Unity
- **Физика в прогнозе сама не запускается.** Нужны `NetworkStreamInGame` и хотя бы одна предсказываемая ghost-сущность, а ещё тела с `PhysicsVelocity` или включённый откат. Режим меняют `NetCodePhysicsConfig.PhysicGroupRunMode` и `ClientTickRate.PredictionLoopUpdateMode`. [Netcode · Physics](https://docs.unity3d.com/Packages/com.unity.netcode@1.10/manual/physics.html)
- **На неполном тике физики нет.** `PredictedFixedStepSimulationSystemGroup` считает только целые тики. Характеристики, форма дверей и тело стоят в ней, взгляд — после неё. [Netcode · Physics](https://docs.unity3d.com/Packages/com.unity.netcode@1.10/manual/physics.html)
- **История хранит только столкновения.** Щит, неуязвимость и другое состояние для отката нужно запоминать по тикам самим. Глубину истории документация советует держать в 250–500 мс. [Netcode · Server-side rewind](https://docs.unity3d.com/Packages/com.unity.netcode@1.10/manual/server-rewind.html)
- **Персонажу не нужен шаг динамики.** Если в симуляции нет других динамических тел, `Simulation Type` у `Physics Step` можно выключить. [Character Controller · Performance](https://docs.unity3d.com/Packages/com.unity.charactercontroller@1.4/manual/performance.html)
- **Логика тела живёт в `KinematicCharacterUtilities`.** `KinematicCharacterAspect` пакет с версии 1.4.2 не использует в редакторе 6000.5 и новее. На нём ничего не строим. [Character Controller · Changelog](https://docs.unity3d.com/Packages/com.unity.charactercontroller@1.4/changelog/CHANGELOG.html)
- **Корень персонажа нельзя вкладывать в другую сущность.** Подвижные платформы пакет ведёт через свой `ParentEntity`. [Character Controller · Limitations](https://docs.unity3d.com/Packages/com.unity.charactercontroller@1.4/manual/limitations.html)
- **Обычные коллайдеры запекаются сами.** Box, Sphere, Capsule и Mesh Collider на префабе в SubScene превращаются в `PhysicsCollider`. [Unity Physics · Authoring](https://docs.unity3d.com/Packages/com.unity.physics@1.4/manual/built-in-components.html)
- **Чем проще форма, тем быстрее персонаж.** Для уровня советуют выпуклые формы, а у невыпуклых — как можно меньше треугольников. [Character Controller · Performance](https://docs.unity3d.com/Packages/com.unity.charactercontroller@1.4/manual/performance.html)
- **Пересчёт прогноза растёт с задержкой.** В примере Unity при 300 мс клиент пересчитывает около 22 тиков за кадр. Поэтому предсказываем только своего игрока и его снаряды. [Netcode · Prediction](https://docs.unity3d.com/Packages/com.unity.netcode@1.10/manual/prediction-n4e.html)
- **Окно в фоне останавливает сеть.** `Application.runInBackground` должен быть включён, иначе соединение оборвётся при потере фокуса. [Netcode · Connection](https://docs.unity3d.com/Packages/com.unity.netcode@1.10/manual/network-connection.html)

## Целевые сборки
| Сборка | Что внутри | Может ссылаться на |
|---|---|---|
| `Emberdelve.App` | Единственная сборка, которая знает обо всех. Создаёт миры, регистрирует группы систем и собирает ввод игрока. | всё, кроме Tests и Editor |
| `Emberdelve.Simulation.Player` | Ввод, тело, характеристики, взаимодействие, расходники | Components, Rules |
| `Emberdelve.Simulation.Combat` | Удар, снаряды, защита, урон, статусы, умения | Components, Rules |
| `Emberdelve.Simulation.Items` | Контейнеры, снаряжение, добыча, сундуки, тела | Components, Rules |
| `Emberdelve.Simulation.World` | План и сборка этажа, навигация, мобы, боты, двери | Components, Rules |
| `Emberdelve.Simulation.Raid` | Состав, часы, этажи, зона, эвакуация, итог | Components, Rules |
| `Emberdelve.Net` | Подключение, запросы RPC, видимость сущностей. Боевых и предметных правил здесь нет. | Components, Rules |
| `Emberdelve.Profile` | Состояние между рейдами. С рейдом обменивается только снимками: вход со снаряжением и выход с итогом. | Components, Rules |
| `Emberdelve.Authoring` | Превращает префабы и ScriptableObject в компоненты. В собранной игре код не выполняется. | Components, Rules |
| `Emberdelve.Components` | Компоненты, буферы, Blob-структуры, слои столкновений, группы систем и атрибуты репликации. Логики нет. | Rules |
| `Emberdelve.Rules` | Математика и проверки без Unity. Сюда же сливаются оставшиеся файлы NetRules. | — |
| `Emberdelve.View` | Читает компоненты и двигает GameObject. Писать в симуляцию запрещено. PhysX остаётся только здесь, для обломков и других эффектов. | Components, Rules |
| `Emberdelve.UI` | Читает компоненты, отправляет запросы. Сам ничего в игре не меняет. | Components, Rules |
| `Emberdelve.Audio` | Читает реакции и состояние. От картинки не зависит. | Components, Rules |
| `Emberdelve.Editor` | Генераторы, импорт и стенды для осмотра. Работают только в редакторе или в сборке разработки. | всё, что проверяют |
| `Emberdelve.Tests` | Проверки правил, систем и сети. В игровую сборку не попадают. | всё, что проверяют |

## Порядок групп за один тик
- **1. Сбор ввода** (клиент · GhostInput): `GatherPlayerInputSystem` → `UiFocusSystem`
- **2. Приём и проверка** (команды · снимок): `ConnectApprovalSystem` → `PlayerJoinSystem` → `DisconnectSystem` → `RpcReceiveSystem` → `CommandSanitizeSystem` → `IntentGateSystem` → `FloorPlanReceiveSystem` → `GhostUpdateSystem`
- **3. Решения ИИ** (сервер): `PerceptionSystem` → `AttackChoiceSystem` → `BrainSystem` → `PathfindSystem` → `SteeringSystem` → `BotPlanSystem` → `BotCommandSystem`
- **4. Движение** (клиент и сервер): `StatRecalcSystem` → `MoveParamsSystem` → `ColliderStateSystem` → `PhysicsSystemGroup` → `CharacterMoveSystem` → `LookSystem`
- **5. Действия** (клиент и сервер): `InteractionTargetSystem` → `ActionIntentSystem` → `ActionGateSystem` → `WeaponActionSystem` → `RangedActionSystem` → `ReloadSystem` → `GuardSystem` → `SkillCastSystem` → `SkillEffectSystem` → `DashSystem` → `ConsumableSystem`
- **6. Попадания** (клиент и сервер): `ProjectileSpawnSystem` → `MeleeSweepSystem` → `ProjectileMoveSystem` → `HitResolveSystem` → `RiposteSystem` → `ProjectileEndSystem`
- **7. Урон и смерть** (сервер): `StatusTickSystem` → `VitalsRegenSystem` → `DamageApplySystem` → `BreakableSystem` → `HitReactionSystem` → `DeathSystem`
- **8. Взаимодействие** (сервер): `InteractionHoldSystem` → `DoorSystem` → `ChestOpenSystem` → `WorldLightSystem`
- **9. Предметы** (сервер): `LootRollSystem` → `ItemIdentitySystem` → `PickupSystem` → `LootSearchSystem` → `InventoryCommandSystem` → `EquipSystem` → `BeltSystem` → `DropSystem` → `CorpseSpawnSystem`
- **10. Рейд** (сервер): `RaidClockSystem` → `RaidPhaseSystem` → `ZoneSystem` → `FloorFlowSystem` → `DescentSystem` → `FloorTransitSystem` → `ExtractionSystem` → `RosterSystem` → `PopulationSystem` → `RaidResultSystem` → `DevSpawnSystem`
- **11. Создание и удаление** (EntityCommandBuffer): `FloorPlanSystem` → `FloorBuildSystem` → `NavGridBuildSystem` → `FloorPopulateSystem` → `FloorReadySystem` → `EnemySpawnSystem` → `PlayerSpawnSystem` → `ItemSpawnSystem` → `LoadoutApplySystem` → `RoomVisibilitySystem` → `EndSimulationEntityCommandBufferSystem`
- **12. Снимок** (сервер · GhostSend): `FloorRelevancySystem` → `FloorPlanSendSystem` → `CueTrimSystem` → `GhostSendSystem`
- **13. Реакции** (клиент): `CueCollectSystem`
- **14. Картинка и звук** (PresentationSystemGroup): `ViewSpawnSystem` → `ViewTransformSystem` → `ViewDespawnSystem` → `HudBindSystem` → `CameraFollowSystem` → `PoseInputSystem` → `WeaponViewSystem` → `EnemyViewSystem` → `CombatFxSystem` → `LightBudgetSystem` → `RoomViewSystem` → `FootstepSystem` → `CombatAudioSystem` → `OwnerActionAudioSystem` → `EnemyAudioSystem` → `WorldPropAudioSystem` → `MusicMixSystem` → `AudioPlaySystem` → `AttachedAudioSystem`

## Шаг 1. Исходная точка

**Цель.** Зафиксировать, с чем сравнивать новую игру, и подготовить место для нового кода.

**Можно начинать, когда:** подготовка выполнена, проект собирается.

### Сделать
1. Добавь в старую игру счётчики, которых не хватает для замеров: время тика, попадания у клиента и у сервера, отдельно отбитые удары, поправки прогноза. Это отдельный коммит, логика не меняется.
2. Поставь тег на этот коммит. Собери клиент и выделенный сервер в той же конфигурации, что идёт игрокам, и сохрани обе сборки. С ними будет сравниваться новая версия.
3. Сними все замеры «до» из раздела «Замеры» и повтори их «до против до»: так станет известен шум.
4. Запиши эталонные прогоны: команды игрока по тикам, положение тела, список попаданий и урона, добычу и план этажа по набору seed. Судя по именам, пригодятся `MovementProofGeometry`, `EmberdelveLootGoldenCaptureGate`, `ModularOfflineRunProof` и `PackagedRaidReview`. Проверь это по коду.
5. Освободи имена. `Emberdelve.Net` и `Emberdelve.UI` в проекте уже есть, в них старый код, а две сборки с одним именем Unity не допускает. Переименуй старые в `Emberdelve.Net.Legacy` и `Emberdelve.UI.Legacy` отдельным коммитом: поле `name` в asmdef и ссылки на них в других asmdef. Папки, файлы и пространства имён не трогай. Перед этим найди старые имена в `InternalsVisibleTo`, `link.xml`, `Type.GetType`, а в сценах и префабах — в `m_TargetAssemblyTypeName` и данных `[SerializeReference]`: там имя сборки записано текстом.
6. Создай остальные пустые сборки из таблицы «Целевые сборки» с указанными ссылками. `Emberdelve.Rules` и `Emberdelve.Editor` уже есть, их оставь. Старый код пока не переноси.
7. Добавь в набор проверок счётчик ссылок против новых слоёв. По индексу карты их 698. Свой счётчик сверь с этим числом и дальше не давай ему расти.

### Проверить
- Старый набор проверок даёт тот же результат, что до шага.
- Повторный замер «до» укладывается в шум.
- Искусственно добавленная запрещённая ссылка ломает проверку.

**Шаг закончен, когда** замеры «до» сохранены вместе со сборкой игры, проверка границ запускается при каждом изменении.

### Остановиться и спросить человека
- Нет машины или выделенного сервера, на которых можно повторять замеры в одинаковых условиях.
- Утверждённый порог нельзя применить: замер не снимается или его шум больше порога.

**Как вернуть назад.** Удалить пустые сборки и вернуть имена двум старым. Счётчики можно оставить: на логику они не влияют.

## Шаг 2. Пакеты

**Цель.** Убедиться, что новые пакеты уживаются со старой игрой.

**Можно начинать, когда:** сборки и замеры «до» сохранены.

### Сделать
1. Добавь в manifest пакеты из таблицы «Пакеты», кроме Entities Graphics: он понадобится на шаге 12.
2. Проверь, что NGO и Netcode for Entities собираются вместе. Названия похожи: `Unity.Netcode` — старый, `Unity.NetCode` — новый. Оба используют Unity Transport, поэтому следи за его версией, сейчас 2.6.0.
3. Напиши свой `ClientServerBootstrap`: без флага запуска он создаёт только один локальный мир без сети. Старая игра работает как прежде, а на шаге 4 этот мир примет реакции.
4. Собери пробную сцену с SubScene: Server World и Client World соединяются и включают `NetworkStreamInGame`.
5. Импортируй образец Standard Characters в отдельную папку как справочник. В игру его не подключай.
6. Повтори замеры сборки, размера и запуска на старой игре. Так видно цену самих пакетов, отдельно от нового кода.

### Системы
| Система | Группа | Что делает | Сборка |
|---|---|---|---|
| `GameBootstrap` | Вне тика | создаёт миры сервера и клиента | App |

### Данные
| Имя | Вид | Что хранит | Кто меняет | По сети |
|---|---|---|---|---|
| `LaunchRequest` | Singleton | режим, адрес, размер отряда, seed | GameBootstrap | нет |

### Проверить
- Старая игра проходит те же проверки.
- Два мира соединяются и в Editor, и в собранной игре.
- Без флага запуска миры клиента и сервера не появляются.

**Шаг закончен, когда** игра собирается с новыми пакетами, пустой мир работает на клиенте и сервере.

### Остановиться и спросить человека
- Пакеты требуют другой версии Unity или Unity Transport.
- Сборка стала дольше, чем разрешает порог.

**Как вернуть назад.** Вернуть manifest и packages-lock, удалить пробную сцену.

## Шаг 3. Правила и конфиги

**Цель.** Перенести готовые формулы и превратить таблицы в данные для ECS.

**Можно начинать, когда:** пустой мир запускается.

### Сделать
1. Перенеси готовые правила в `Emberdelve.Rules`, туда же влей `NetRules`. Пространства имён не меняй, а ссылки в asmdef старых сборок поправь: тогда сам старый код останется прежним.
2. Раздели `GameContracts`: общие перечисления и структуры уходят в `Emberdelve.Components`.
3. Опиши Blob-структуры и запекание для таблиц из списка. `GameConfig` раздели на движение, бой, добычу и рейд.
4. Опиши `CollisionLayers`: слои World, Body, Hitbox, Interact, Projectile и таблицу «кто с кем сталкивается». Исходник — текущие слои проекта и маски в коде.
5. Напиши проверку таблиц: каждое поле Blob сравнивается с исходным ScriptableObject.
6. Напиши проверку коллайдеров: у каждого есть слой, невыпуклые перечислены с числом треугольников.
7. Найди в старой игре каждый `Rigidbody`, который движет физика и от которого зависит игра, а не только вид. План рассчитан на то, что таких тел нет.

### Системы
| Система | Группа | Что делает | Сборка |
|---|---|---|---|
| `WorldSetupSystem` | Вне тика | ставит singleton с настройками и каталогами | App |
| `WeaponBaker` | Запекание в Editor | запекает оружие | Authoring |
| `ItemCatalogBaker` | Запекание в Editor | запекает предметы и аффиксы | Authoring |
| `SkillBaker` | Запекание в Editor | запекает умения | Authoring |
| `EnemyBaker` | Запекание в Editor | запекает мобов | Authoring |
| `ModuleBaker` | Запекание в Editor | запекает комнаты и их сетку | Authoring |
| `LootTableBaker` | Запекание в Editor | запекает таблицы добычи | Authoring |

### Данные
| Имя | Вид | Что хранит | Кто меняет | По сети |
|---|---|---|---|---|
| `CollisionLayers` | Перечисление | слои World, Body, Hitbox, Interact, Projectile и кто с кем сталкивается | задаётся в коде | нет |
| `CombatConfig` | Singleton | ссылка на Blob боя | WorldSetupSystem | нет |
| `ContentId` | Компонент | общий номер данных, вида и звука | запекается из префаба | да |
| `CueSoundMapRef` | Singleton | таблица «реакция и поверхность → клип» | WorldSetupSystem | нет |
| `EnemyAuthoring` | Authoring | из чего собрать моба | редактор | нет |
| `EnemyBlob` | Blob | характеристики, атаки, таблица добычи моба | EnemyBaker | нет |
| `InteractableAuthoring` | Authoring | предмет, с которым можно действовать | редактор | нет |
| `ItemBlob` | Blob | вид, размер, слот, базовые свойства | ItemCatalogBaker | нет |
| `ItemCatalogRef` | Singleton | каталог предметов | WorldSetupSystem | нет |
| `LootConfig` | Singleton | ссылка на Blob добычи | WorldSetupSystem | нет |
| `LootTableBlob` | Blob | веса и состав добычи | LootTableBaker | нет |
| `ModuleAuthoring` | Authoring | комната, стыки, точки появления | редактор | нет |
| `ModuleBlob` | Blob | стыки и точки появления комнаты | ModuleBaker | нет |
| `ModuleCatalogRef` | Singleton | каталог комнат | WorldSetupSystem | нет |
| `MovementConfig` | Singleton | ссылка на Blob движения | WorldSetupSystem | нет |
| `NavBlob` | Blob | проходимые ячейки комнаты | ModuleBaker | нет |
| `PlayerAuthoring` | Authoring | из чего собрать игрока | редактор | нет |
| `RaidConfig` | Singleton | ссылка на Blob рейда | WorldSetupSystem | нет |
| `SkillBlob` | Blob | условие, фазы, список эффектов | SkillBaker | нет |
| `WeaponAuthoring` | Authoring | данные и вид оружия | редактор | нет |
| `WeaponBlob` | Blob | удары, тайминги, зоны, пути клинка | WeaponBaker | нет |

### Прочитать и воссоздать в новой схеме · 1
- `Emberdelve/Runtime/Core/`: `GameContracts.cs`

### Перенести без изменений · 41
- `Emberdelve/Net/Rules/`: `CorpseInteractionGate.cs`, `CorpseRequestRateGate.cs`, `CorpseRequestSequenceGate.cs`
- `Emberdelve/NetRules/`: `ChestHoldWindow.cs`, `CombatIntentGate.cs`, `CombatNetLimits.cs`, `CombatScriptParams.cs`, `ExtractionHoldWindow.cs`, `FloorLootIntentGate.cs`, `InputSanitizer.cs`, `InventoryIntentGate.cs`, `ModulePlanAckCodec.cs`, `NetConnectPayload.cs`, `NetDevShove.cs`, `NetEndpoint.cs`, `NetLaunchArgs.cs`, `NetScriptSpec.cs`, `RunResultReceiptGate.cs`, `ServerDrawTimer.cs`, `SkillAbuseControl.cs`, `SkillIntentGate.cs`, `SkillNetLimits.cs`
- `Emberdelve/Runtime/Rules/`: `ActionSpeedRules.cs`, `AttributeRules.cs`, `BladeDefenseRules.cs`, `ConsumableRules.cs`, `DescentPortalPlacement.cs`, `DescentPortalSchedule.cs`, `ImpactGuardWindow.cs`, `InteractionSpeedRules.cs`, `ItemIdentityRules.cs`, `ItemRarityRules.cs`, `MovementModifierRules.cs`, `PiecewiseLinearCurve.cs`, `ProjectileBallistics.cs`, `RaidCountdownRules.cs`, `RiposteRules.cs`, `RoyaleRoster.cs`, `SkillCooldownRules.cs`, `SkillPowerRules.cs`, `SwarmSchedule.cs`

### Запечь в Blob · 26
- `Emberdelve/Runtime/Combat/`: `WeaponContactPath.cs`
- `Emberdelve/Runtime/Core/`: `GameConfig.cs`
- `Emberdelve/Runtime/Data/`: `AffixCatalog.cs`, `AffixDefinition.cs`, `AffixVocabulary.cs`, `AttributeCurveProfile.cs`, `CharacterClassData.cs`, `CombatFlowTuning.cs`, `DefenseModel.cs`, `EnemyData.cs`, `EquipmentSlots.cs`, `HitLocationTable.cs`, `ItemData.cs`, `LootTable.cs`, `SkillData.cs`, `SkillPool.cs`, `StatusModel.cs`, `SwingPatternData.cs`, `WeaponData.cs`
- `Emberdelve/Runtime/Items/`: `ItemCatalog.cs`, `ItemVisualCatalog.cs`
- `Emberdelve/Runtime/Level/`: `DungeonLayoutData.cs`, `DungeonModuleCatalog.cs`, `DungeonModuleDefinition.cs`, `RoyaleFloorCatalogs.cs`
- `Emberdelve/Runtime/Level/MiniMap/`: `MiniMapModuleData.cs`

### Проверить
- Все значения Blob совпадают с таблицами.
- Тесты правил проходят без изменений.
- Коллайдеров без слоя нет.

**Шаг закончен, когда** новые Blob и старые таблицы дают одинаковые значения, у каждого коллайдера есть слой.

### Остановиться и спросить человека
- Поле таблицы нигде не читается или читается по-разному.
- Слой коллайдера нельзя определить по проекту.
- Нашлось тело, которое движет физика и которое влияет на игру. Тогда шаг динамики придётся включить, а телу стать ghost-сущностью.

**Как вернуть назад.** Старые таблицы и `GameConfig` остаются на месте. Достаточно отменить ветку.

## Шаг 4. Реакции

**Цель.** Отвязать картинку и звук от логики ещё в старой игре.

**Можно начинать, когда:** есть сборка `Components`, локальный мир работает рядом со старой игрой.

### Сделать
1. Опиши `CueEvent`: тип, тик, точка, источник, сила. Составь список типов по `GameEvents`, `NetCombatFx` и вызовам `WorldAudio`.
2. Включи `CueCollectSystem` в локальном мире старой игры. Старый код кладёт реакцию в буфер вместо прямого вызова.
3. Напиши `CueTrimSystem`: на сервере она удаляет из `CueEvent[]` записи старше секунды, иначе буфер растёт весь рейд. `CueCollectSystem` пропускает всё, что старше этого окна, и узнаёт уже сыгранное по тройке «тип, тик, источник», а несколько одинаковых за тик считает. Одного последнего тика мало: свой персонаж считается вперёд, и реакция сервера может прийти с более ранним тиком.
4. Переведи на чтение реакций вспышки, звук боя, предметов и действий игрока.
5. Убери прямые обращения к виду и звуку из списка ниже. Ссылки `PlayerRig`, `ClassLoadout` и сборщиков этажа пока оставь: они исчезнут на шагах 5 и 8.
6. Перенеси в `Emberdelve.View`, `Emberdelve.UI` и `Emberdelve.Audio` файлы, которые не зависят от старой логики.

### Прямые обращения к виду и звуку
- `Emberdelve/Runtime/AI/BotOutfitter.cs` → `FirstPersonArmsDriver.cs`
- `Emberdelve/Runtime/AI/EnemyAgent.cs` → `AttackTelegraphVisual.cs`, `WeaponVisualRig.cs`
- `Emberdelve/Runtime/Combat/LocalCombatAuthority.Projectiles.cs` → `ProjectileVisual.cs`
- `Emberdelve/Runtime/Flow/RoyaleFloorEncounter.cs` → `DescentPortalVisual.cs`
- `Emberdelve/Runtime/Interaction/BreakableBarrel.cs` → `WorldAudio.cs`, `CryptPropBatch.cs`, `PropDebris.cs`
- `Emberdelve/Runtime/Interaction/ChestInteractable.cs` → `WorldAudio.cs`, `ChestLidMotion.cs`, `LootOutlinePass.cs`
- `Emberdelve/Runtime/Interaction/DungeonDoorInteractable.cs` → `WorldAudio.cs`
- `Emberdelve/Runtime/Interaction/Interactor.cs` → `LootOutlinePass.cs`
- `Emberdelve/Runtime/Interaction/WorldLightInteractable.cs` → `WorldLightAppearance.cs`, `CryptGuideLight.cs`
- `Emberdelve/Runtime/Items/LootPickup.cs` → `LootOutlinePass.cs`, `BandageVisual.cs`, `PotionBottleVisual.cs`
- `Emberdelve/Runtime/Level/ChestSpawner.cs` → `ChestVisualSet.cs`
- `Emberdelve/Runtime/Level/MiniMap/CryptPassage.cs` → `CryptEmberSeal.cs`, `CryptInlay.cs`, `CryptRaidLighting.cs`, `CryptRoomDetails.cs`
- `Emberdelve/Runtime/Level/MiniMap/MiniMapAssembler.cs` → `ChestVisualSet.cs`, `CryptDemoLamps.cs`, `CryptMiniMapLamps.cs`, `CryptRaidLighting.cs`, `CryptRoomDetails.cs`, `CryptRoomSight.cs`
- `Emberdelve/Runtime/Level/RatNest.cs` → `WorldAudio.cs`
- `Emberdelve/Runtime/Player/ClassLoadout.cs` → `FirstPersonArmsDriver.cs`, `WeaponViewModelSet.cs`, `WeaponVisualRig.cs`
- `Emberdelve/Runtime/Player/PlayerRig.cs` → `WorldFootsteps.cs`, `BodySwordMotion.Greatsword.cs`, `BodySwordMotion.GreatswordEquip.cs`, `FloorTransitPresentation.cs`, `GuardReactionMotion.cs`, `GuardZoneVisual.cs`, `HandheldTorchVisual.cs`, `PlayerAvatar.cs`, `RemoteWeaponPresentation.Body.cs`, `RemoteWeaponPresentation.Lateral.cs`, `RemoteWeaponPresentation.Quiver.cs`, `RemoteWeaponPresentation.RapierWall.cs`, `RemoteWeaponPresentation.Sight.cs`, `RemoteWeaponPresentation.Terrain.cs`, `RemoteWeaponPresentation.Turn.cs`, `RemoteWeaponPresentation.Utility.cs`, `RemoteWeaponPresentation.Wall.cs`, `RemoteWeaponPresentation.cs`, `WeaponVisualRig.cs`
- `Emberdelve/Runtime/Skills/SkillCaster.cs` → `WorldAudio.cs`

### Системы
| Система | Группа | Что делает | Сборка |
|---|---|---|---|
| `CueTrimSystem` | 12. Снимок | удаляет реакции старше секунды | Net |
| `CueCollectSystem` | 13. Реакции | отбирает новые реакции по типу, тику и источнику | Net |
| `CombatFxSystem` | 14. Картинка и звук | проигрывает вспышки и искры | View |
| `CombatAudioSystem` | 14. Картинка и звук | озвучивает удары, блоки, умения | Audio |
| `OwnerActionAudioSystem` | 14. Картинка и звук | озвучивает действия своего игрока | Audio |
| `WorldPropAudioSystem` | 14. Картинка и звук | озвучивает двери, сундуки, бочки | Audio |
| `AudioPlaySystem` | 14. Картинка и звук | выбирает клип, громкость и источник | Audio |
| `AttachedAudioSystem` | 14. Картинка и звук | ведёт источник за сущностью | Audio |

### Данные
| Имя | Вид | Что хранит | Кто меняет | По сети |
|---|---|---|---|---|
| `CueEvent[]` | Реакции | тип, тик, точка, источник, сила; старые записи удаляет CueTrimSystem | любая система симуляции | да |
| `FreshCue[]` | Буфер | новые реакции этого кадра | CueCollectSystem | нет |

### Прочитать и воссоздать в новой схеме · 9
- `Emberdelve/Net/`: `NetCombatFx.cs`, `NetSkillCastFlash.cs`
- `Emberdelve/NetRules/`: `BloodHitWindow.cs`, `EnemyHitPresentationQueue.cs`
- `Emberdelve/Runtime/Core/`: `GameEvents.cs`
- `Emberdelve/Runtime/Feedback/`: `FeedbackDirector.cs`, `PlayerActionAudio.cs`, `SoundEventWindow.cs`, `WorldAudio.cs`

### Перенести в сборки вида, интерфейса и звука · 62
- `Emberdelve/Art/Models/Original/EmberKeeper/`: `EmberKeeperFire.cs`, `EmberKeeperImpactVisibility.cs`
- `Emberdelve/Runtime/AI/`: `ClothBudget.cs`, `EnemyBowRig.cs`, `FallenCloth.cs`, `LocomotionGait.cs`, `LocomotionStrides.cs`, `SkeletonAxemanTimeline.cs`, `SkeletonBreak.cs`, `SkeletonImpact.cs`
- `Emberdelve/Runtime/Combat/`: `AmmunitionGeometry.cs`, `AttackTelegraphVisual.cs`
- `Emberdelve/Runtime/Feedback/`: `CameraKick.cs`, `CombatMusicBlend.cs`, `GameSoundBank.cs`, `ImpactFlash.cs`, `LocalGameAudio.cs`, `PixelFxPlayer.cs`, `TorchFlicker.cs`, `VoxelTorchLoop.cs`, `WallStopFeedback.cs`, `WorldLightAppearance.cs`
- `Emberdelve/Runtime/Interaction/`: `CryptPropBatch.cs`, `DescentPortalVisual.cs`, `LootOutlinePass.cs`, `PropDebris.cs`
- `Emberdelve/Runtime/Level/MiniMap/`: `CryptDemoLamps.cs`, `CryptGuideLight.cs`, `CryptInlay.cs`, `CryptMiniMapLamps.cs`, `CryptRaidDust.cs`, `CryptRaidLighting.cs`, `CryptRoomDetails.cs`
- `Emberdelve/Runtime/Level/`: `MoonlitRuinsEnvironment.cs`
- `Emberdelve/Runtime/Player/`: `AvatarArms.cs`, `BandageVisual.cs`, `BodyAimOffset.cs`, `BodyRangedMotion.CrossbowReload.cs`, `BodyRangedMotion.Keys.cs`, `BodyRangedMotion.StringFingers.cs`, `BodySight.cs`, `BodySwordMotion.Keys.cs`, `BodySwordMotion.RapierKeys.cs`, `BowHandFit.cs`, `BowPresentation.cs`, `BowRiserGeometry.cs`, `CombatEyeView.cs`, `FingerJointLimits.cs`, `FpGripPose.cs`, `HandheldUtilityVisual.cs`, `PoseHandOver.cs`, `PotionBottleVisual.cs`, `SpeckleSurface.cs`, `SwingMotion.cs`, `WeaponViewModelSet.cs`
- `Emberdelve/Runtime/UI/`: `DungeonUiStyle.cs`, `LobbyClassPortrait.cs`, `LobbyLayoutScale.cs`, `LootRevealPop.cs`, `SkillIconAtlas.cs`, `UiFactory.cs`, `UiSoundFeedback.cs`

### Старые тесты, которые описывают это поведение · 3
- `Emberdelve/Tests/EditMode/NetRules/`: `BloodHitWindowTests.cs`, `EnemyHitPresentationQueueTests.cs`
- `Emberdelve/Tests/EditMode/Visual/`: `SpatialAudioTests.cs`

### Проверить
- В одном записанном бою число реакций каждого типа совпадает с числом прежних вызовов.
- Ни один звук не проигран дважды и не пропал.
- Длина `CueEvent[]` за бой не растёт.
- Из Runtime/Combat, Skills и Interaction нет прямых вызовов вида и звука.

**Шаг закончен, когда** из Runtime/Combat, Skills и Interaction нет прямых вызовов вида и звука.

### Остановиться и спросить человека
- Эффекту нужны данные, которых нет в `CueEvent`.
- Вызов звука меняет игровое состояние.

**Как вернуть назад.** Прямые вызовы удаляются последним коммитом шага. Его отмена возвращает прежнее поведение.

## Шаг 5. Вертикальный срез

**Цель.** Проверить самые рискованные решения на маленькой сцене: тело, прогноз, откат, мост вида.

**Можно начинать, когда:** реакции работают, таблицы запекаются, слои описаны.

### Сделать
1. Сделай отдельную сцену: одна комната, один моб, до двух игроков. Сеть настоящая: сервер и клиенты.
2. Ввод: `PlayerCommand` реализует `IInputComponentData`, разовые нажатия — `InputEvent`. Сбор идёт в `GhostInputSystemGroup`.
3. Тело: запеки персонажа через `KinematicCharacterUtilities.BakeCharacter`, напиши свой `IKinematicCharacterProcessor`. Скорость, прыжок, присед и замедления возьми из `PlayerMovement`, `MoveParamsData` и `MovementModifierRules`.
4. Порядок: характеристики, форма дверей, мир столкновений и тело — внутри `PredictedFixedStepSimulationSystemGroup`. Взгляд — после неё, каждый кадр. Системы из разных сборок друг друга не видят, поэтому порядок между ними задают подгруппы, объявленные в `Emberdelve.Components`.
5. Репликация тела: положение, скорость и опора. Поля `KinematicCharacterBody` передаются через вариант ghost-компонента, потому что структура принадлежит пакету.
6. Физика: добавь в SubScene `NetCodePhysicsConfig` с включённым откатом и `PhysicsStep` с выключенным шагом динамики. Проверь на срезе, что история мира при этом заполняется.
7. Один удар в минимальном виде: `WeaponActionSystem`, `MeleeSweepSystem`, `HitResolveSystem`, `DamageApplySystem`. Мир прошлого тика бери из `PhysicsWorldHistorySingleton`, задержку — из `CommandDataInterpolationDelay`. Системы, которых нет в списке этого шага, полностью описаны на шагах 6 и 8.
8. Один моб: то же тело, направление пишет `SteeringSystem`. На клиенте он сглаживается, а не предсказывается.
9. Мост вида: создание, движение и удаление GameObject по `ViewPrefabId`, поза `PlayerAvatar`.
10. Пройди эталонный маршрут: ровный пол, ступени, склон, прыжок, стена вдоль и дверной проём. Подгони `CharacterTuning` вместе с дизайнером.

### Системы
| Система | Группа | Что делает | Сборка |
|---|---|---|---|
| `GatherPlayerInputSystem` | 1. Сбор ввода | читает Input System и заполняет команду тика | App |
| `UiFocusSystem` | 1. Сбор ввода | закрывает ввод, пока открыт экран | App |
| `LookSystem` | 4. Движение | применяет поворот взгляда | Simulation.Player |
| `CharacterMoveSystem` | 4. Движение | двигает тело через KinematicCharacterUtilities | Simulation.Player |
| `MoveParamsSystem` | 4. Движение | считает пределы скорости с учётом замедлений | Simulation.Player |
| `PlayerSpawnSystem` | 11. Создание и удаление | создаёт игрока из префаба | Simulation.Player |
| `LoadoutApplySystem` | 11. Создание и удаление | раскладывает снаряжение и умения | Simulation.Player |
| `ConnectApprovalSystem` | 2. Приём и проверка | проверяет версию и данные игрока | Net |
| `PlayerJoinSystem` | 2. Приём и проверка | связывает соединение с персонажем | Net |
| `DisconnectSystem` | 2. Приём и проверка | обрабатывает обрыв связи | Net |
| `RpcReceiveSystem` | 2. Приём и проверка | превращает запрос клиента в компонент | Net |
| `CommandSanitizeSystem` | 2. Приём и проверка | обрезает команду до допустимых значений | Net |
| `IntentGateSystem` | 2. Приём и проверка | отбрасывает повторы и слишком частые запросы | Net |
| `ViewSpawnSystem` | 14. Картинка и звук | создаёт GameObject для сущности | View |
| `ViewTransformSystem` | 14. Картинка и звук | передаёт виду сглаженную позицию | View |
| `ViewDespawnSystem` | 14. Картинка и звук | возвращает вид в пул | View |
| `FootstepSystem` | 14. Картинка и звук | запускает шаги по скорости и поверхности | Audio |

### Данные
| Имя | Вид | Что хранит | Кто меняет | По сети |
|---|---|---|---|---|
| `CharacterTuning` | Компонент | высота ступени, предельный уклон, прилипание к земле | запекается из префаба | нет |
| `ClassRef` | Компонент | ссылка на Blob класса | PlayerSpawnSystem | да |
| `CommandTarget` | Компонент | чей ввод принимать от этого клиента | PlayerJoinSystem | нет |
| `ConnectionState` | Компонент | проверяется, в игре, отключён | ConnectApprovalSystem, DisconnectSystem | нет |
| `FloorReady[]` | Входящий буфер | кто из клиентов собрал этаж; разбирает FloorFlowSystem | RpcReceiveSystem | нет |
| `InputLocked` | Включаемый флаг | ввод закрыт открытым экраном | UiFocusSystem | нет |
| `InventoryRequest` | Запрос RPC | запрос к контейнеру | HudBindSystem, PickupSystem, IntentGateSystem | да |
| `KinematicCharacterBody` | Компонент | скорость и опора, компонент пакета Character Controller | CharacterMoveSystem | да |
| `KinematicCharacterProperties` | Компонент | что умеет тело: опора, столкновения, масса; компонент пакета | запекается из префаба | нет |
| `LoadoutRequest` | Запрос RPC | вещи и умения, с которыми игрок входит | ConnectApprovalSystem | да |
| `LookAngles` | Компонент | поворот и наклон взгляда | LookSystem | да |
| `LootGrant[]` | Входящий буфер | вещи, которые нужно положить в контейнер; разбирает InventoryCommandSystem | LootRollSystem, CorpseSpawnSystem, ItemSpawnSystem, DevSpawnSystem, LoadoutApplySystem | нет |
| `MoveParams` | Компонент | итоговые пределы движения | MoveParamsSystem | нет |
| `MoveState` | Компонент | стойка, режим движения, поверхность под ногами | CharacterMoveSystem | да |
| `NetCodePhysicsConfig` | Singleton | когда физика идёт в прогнозе и сколько тиков хранить для отката | запекается из префаба | нет |
| `NetworkId` | Компонент | номер клиента | пакет Netcode | да |
| `PartyMember` | Компонент | номер отряда | PlayerSpawnSystem | да |
| `PhysicsCollider` | Компонент | форма столкновения и её слой; в игре меняется только у дверей и бочек | Baker, ColliderStateSystem | нет |
| `PhysicsStep` | Singleton | настройки физического мира, шаг динамики выключен | запекается из префаба | нет |
| `PhysicsWorldHistorySingleton` | Singleton | мир столкновений за последние тики | пакет Netcode | нет |
| `PlayerCommand` | Команда | направление, взгляд, кнопки; у бота команду пишет ИИ | GatherPlayerInputSystem, BotCommandSystem, CommandSanitizeSystem | да |
| `PlayerIdentity` | Компонент | постоянный идентификатор игрока | ConnectApprovalSystem | да |
| `PredictedGhost` | Компонент | сущность предсказывается этим клиентом | пакет Netcode | нет |
| `RosterChange[]` | Входящий буфер | вышел, погиб, подключился; разбирает RosterSystem | ExtractionSystem, PlayerJoinSystem, DisconnectSystem, DeathSystem | нет |
| `SkillSlot[]` | Буфер | выбранные умения | LoadoutApplySystem | да |
| `SpawnRequest[]` | Входящий буфер | кого создать и где; разбирают EnemySpawnSystem, PlayerSpawnSystem и ItemSpawnSystem, каждая свой вид | PopulationSystem, FloorPopulateSystem, DevSpawnSystem, PlayerJoinSystem, DropSystem | нет |
| `ViewId` | Компонент | номер созданного вида | ViewSpawnSystem | нет |
| `ViewPrefabId` | Компонент | какой вид создать | запекается из префаба | да |

### Прочитать и воссоздать в новой схеме · 17
- `Emberdelve/Net.Managed/`: `ManagedUdpDriver.cs`
- `Emberdelve/Net/`: `NetBootstrap.cs`, `NetClientProbe.cs`, `NetIdentityTable.cs`, `NetServer.RoyaleProof.cs`, `NetServer.cs`, `NetSocketPath.cs`
- `Emberdelve/NetRules/`: `MoveInputFrame.cs`, `MoveParamsData.cs`
- `Emberdelve/Runtime/Core/`: `InventoryInputFocus.cs`
- `Emberdelve/Runtime/Feedback/`: `WorldFootsteps.cs`
- `Emberdelve/Runtime/Input/`: `EmberdelveInput.cs`, `EmberdelveInputFallback.cs`
- `Emberdelve/Runtime/Movement/`: `PlayerLook.cs`, `PlayerMovement.cs`
- `Emberdelve/Runtime/Player/`: `ClassLoadout.cs`, `PlayerRig.cs`

### Перенести без изменений · 1
- `Emberdelve/Net/`: `NetUdpResetGuard.cs`

### Старые тесты, которые описывают это поведение · 11
- `Emberdelve/Tests/EditMode/Combat/`: `StairMovementTests.cs`
- `Emberdelve/Tests/EditMode/NetInventory/`: `DescentPortalNetworkTests.cs`, `ExtractionHoldRetryTests.cs`, `FloorMovementBarrierTests.cs`
- `Emberdelve/Tests/EditMode/NetRules/`: `InputSanitizerTests.cs`, `MoveInputAggregatorTests.cs`, `MoveInputFrameTests.cs`, `PredictionReconcilerTests.cs`, `PredictionStateTests.cs`, `ServerMoveInputBufferTests.cs`
- `Emberdelve/Tests/EditMode/Visual/`: `GameAudioTests.cs`

### Проверить
- Путь тела по участкам маршрута укладывается в допуск.
- Два клиента при 0, 50 и 150 мс и потере 1 % двигаются без заметных рывков.
- Доля подтверждённых попаданий при 150 мс не ниже, чем в старой игре.
- Повторный расчёт тика не создаёт второй снаряд, звук или урон.

**Шаг закончен, когда** два клиента с задержкой 150 мс двигаются и бьют без заметных рывков, путь тела укладывается в допуск.

### Остановиться и спросить человека
- Срез готов. Покажи его человеку и дождись решения: дальше объём работы резко растёт.
- После настройки путь тела всё ещё не укладывается в допуск.

**Как вернуть назад.** Срез живёт в отдельной сцене. Игра его не использует.

## Шаг 6. Бой

**Цель.** Перенести весь бой и сверить его со старым.

**Можно начинать, когда:** срез принят человеком.

### Сделать
1. Перенеси характеристики, здоровье и ману. Здоровье меняет только `DamageApplySystem`.
2. Перенеси ближний бой: фазы, цепочку, удар в стену. Формулы `SwingGeometry` и `CombatFlowRules` не меняй.
3. Перенеси дальний бой: натяжение, перезарядку, снаряды. Снаряд своего игрока создаётся в прогнозе. Столкновение — отрезок между положениями за тик.
4. Перенеси защиту и парирование. Заведи `GuardHistory[]`: в истории пакета щита нет.
5. В `HitResolveSystem` засчитывай защиту по смешанному правилу, для удара и снаряда одинаково. Тело цели всегда берётся из мира того тика, который видел атакующий. Если защищается живой игрок (нет ни `BotTag`, ни `EnemyTag`), поднятая защита, её начало и направление взгляда берутся из текущего тика сервера. Если защищается моб или бот — из `GuardHistory[]` за тик, который видел атакующий. Мобы и боты бьют без задержки, для их ударов оба тика совпадают.
6. До ответа сервера клиент атакующего показывает по игроку и по боту нейтральный контакт. Кровь или отбитый удар приходят реакцией от сервера. Для бота правило то же, потому что `BotTag` клиенту не передаётся и вид не должен его выдавать. По мобу реакцию можно показать сразу.
7. До переноса посмотри, по какому моменту защиту засчитывает старая игра, и запиши отличие в отчёт. Правило уже принято, под старое его не подгоняй.
8. Перенеси умения по одному: крик, рывок, несколько стрел, пробивающий выстрел.
9. Перенеси статусы и реакцию тела.
10. Переведи позу, руки и оружие на чтение компонентов. Упор клинка в стену — запрос к миру столкновений только на чтение.
11. После каждой механики прогоняй записанный бой через старую и новую логику.

### Системы
| Система | Группа | Что делает | Сборка |
|---|---|---|---|
| `StatRecalcSystem` | 4. Движение | складывает класс, вещи, аффиксы и эффекты | Simulation.Player |
| `VitalsRegenSystem` | 7. Урон и смерть | восстанавливает ману и просит лечение | Simulation.Player |
| `ActionIntentSystem` | 5. Действия | переводит кнопки в намерение | Simulation.Combat |
| `ActionGateSystem` | 5. Действия | снимает намерение, если действие запрещено | Simulation.Combat |
| `WeaponActionSystem` | 5. Действия | ведёт замах, удар, возврат и цепочку | Simulation.Combat |
| `MeleeSweepSystem` | 6. Попадания | проверяет траекторию клинка по телам и стенам | Simulation.Combat |
| `RangedActionSystem` | 5. Действия | ведёт натяжение и выстрел | Simulation.Combat |
| `ReloadSystem` | 5. Действия | перезаряжает и расходует стрелы | Simulation.Combat |
| `ProjectileSpawnSystem` | 6. Попадания | создаёт снаряд | Simulation.Combat |
| `ProjectileMoveSystem` | 6. Попадания | двигает снаряд и ищет пересечения | Simulation.Combat |
| `ProjectileEndSystem` | 6. Попадания | убирает снаряд или оставляет стрелу в мире | Simulation.Combat |
| `GuardSystem` | 5. Действия | поднимает и опускает защиту | Simulation.Combat |
| `RiposteSystem` | 6. Попадания | открывает окно ответного удара | Simulation.Combat |
| `HitResolveSystem` | 6. Попадания | выбирает цель и зону с учётом защиты | Simulation.Combat |
| `DamageApplySystem` | 7. Урон и смерть | единственная меняет здоровье | Simulation.Combat |
| `DeathSystem` | 7. Урон и смерть | отмечает смерть и сообщает о ней | Simulation.Combat |
| `StatusTickSystem` | 7. Урон и смерть | ведёт сроки эффектов | Simulation.Combat |
| `HitReactionSystem` | 7. Урон и смерть | включает оглушение и отбрасывание | Simulation.Combat |
| `SkillCastSystem` | 5. Действия | проверяет условие и ведёт фазы умения | Simulation.Combat |
| `SkillEffectSystem` | 5. Действия | раздаёт эффекты умения по буферам | Simulation.Combat |
| `DashSystem` | 5. Действия | выполняет рывок | Simulation.Combat |
| `CameraFollowSystem` | 14. Картинка и звук | ставит камеру к глазам тела | View |
| `PoseInputSystem` | 14. Картинка и звук | готовит вход для позы | View |
| `WeaponViewSystem` | 14. Картинка и звук | меняет модель и хват | View |

### Данные
| Имя | Вид | Что хранит | Кто меняет | По сети |
|---|---|---|---|---|
| `ActionIntent` | Входящий буфер | что персонаж хочет сделать; разбирают системы оружия, защиты и умений в группе 5 | ActionIntentSystem, ActionGateSystem, BrainSystem | нет |
| `AmmoState` | Компонент | заряжено и осталось | RangedActionSystem, ReloadSystem | да |
| `ApplyStatus[]` | Входящий буфер | запрос наложить эффект; разбирает StatusTickSystem | HitResolveSystem, SkillEffectSystem | нет |
| `ComboState` | Компонент | номер удара в цепочке и окно продолжения | WeaponActionSystem | да |
| `Cooldown[]` | Буфер | когда умение снова доступно | SkillCastSystem | да |
| `DamageEvent[]` | Входящий буфер | источник, тип, сила, зона; лечение идёт тем же путём; разбирает DamageApplySystem, у бочек BreakableSystem | HitResolveSystem, StatusTickSystem, ZoneSystem, SkillEffectSystem, ConsumableSystem, VitalsRegenSystem | нет |
| `DamagePayload` | Компонент | урон, который несёт снаряд | ProjectileSpawnSystem | нет |
| `Dead` | Включаемый флаг | персонаж погиб | DeathSystem | да |
| `DrawState` | Компонент | сила натяжения | RangedActionSystem | да |
| `GuardHistory[]` | Буфер | защита за последние тики, нужна, когда бьют моба или бота | GuardSystem | нет |
| `GuardState` | Компонент | поднятая защита и её начало | GuardSystem | да |
| `Health` | Компонент | здоровье и предел | DamageApplySystem | да |
| `HitCandidate[]` | Буфер | пересечения за тик до выбора цели | MeleeSweepSystem, ProjectileMoveSystem | нет |
| `HitReaction` | Компонент | вид, сила, окончание | HitReactionSystem | да |
| `HitVolume[]` | Буфер | объёмы тела и их зоны | запекается из префаба | нет |
| `Mana` | Компонент | мана и предел | VitalsRegenSystem | да |
| `MoveImpulse` | Входящий буфер | рывок и отбрасывание; разбирает CharacterMoveSystem | DashSystem, HitReactionSystem | нет |
| `ProjectileHit[]` | Буфер | кого снаряд уже задел | ProjectileMoveSystem | нет |
| `ProjectileOwner` | Компонент | кто выпустил снаряд | ProjectileSpawnSystem | да |
| `ProjectileState` | Компонент | позиция, скорость, пройденный путь | ProjectileMoveSystem | да |
| `RiposteWindow` | Компонент | до какого тика доступен ответный удар | RiposteSystem | да |
| `SkillCast` | Компонент | текущее применение и фаза | SkillCastSystem | да |
| `SpendMana[]` | Входящий буфер | запрос на расход маны; разбирает VitalsRegenSystem | SkillCastSystem | нет |
| `StatBlock` | Компонент | готовые характеристики | StatRecalcSystem | да |
| `StatModifier[]` | Входящий буфер | вклад вещей, эффектов и умений; разбирает StatRecalcSystem | EquipSystem, StatusTickSystem, SkillEffectSystem | нет |
| `StatsDirty` | Входящий буфер | характеристики нужно пересчитать; разбирает StatRecalcSystem | EquipSystem, StatusTickSystem | нет |
| `StatusEffect[]` | Буфер | вид, сила, срок | StatusTickSystem | да |
| `WeaponState` | Компонент | шаг удара, фаза, начало | WeaponActionSystem | да |

### Прочитать и воссоздать в новой схеме · 48
- `Emberdelve/Runtime/Combat/`: `BladeWarning.cs`, `CombatContracts.cs`, `CombatKit.cs`, `CombatReaction.cs`, `CombatSenders.cs`, `DamageAndScanning.cs`, `HealthComponent.cs`, `HitVolume.cs`, `LocalCombatAuthority.Kit.cs`, `LocalCombatAuthority.Movement.cs`, `LocalCombatAuthority.Projectiles.cs`, `LocalCombatAuthority.Reactions.cs`, `LocalCombatAuthority.Reports.cs`, `LocalCombatAuthority.Riposte.cs`, `LocalCombatAuthority.Senders.cs`, `LocalCombatAuthority.Swings.cs`, `LocalCombatAuthority.cs`, `ManaComponent.cs`, `MeleeCombat.cs`, `RangedCombat.cs`, `RiposteContracts.cs`, `StatusComponent.cs`
- `Emberdelve/Runtime/Items/`: `OfflineAmmunition.cs`, `ProjectileRecovery.cs`
- `Emberdelve/Runtime/Player/`: `FirstPersonArmsDriver.cs`, `PlayerAvatar.cs`, `RemoteWeaponPresentation.Body.cs`, `RemoteWeaponPresentation.Lateral.cs`, `RemoteWeaponPresentation.Quiver.cs`, `RemoteWeaponPresentation.RapierWall.cs`, `RemoteWeaponPresentation.Sight.cs`, `RemoteWeaponPresentation.Terrain.cs`, `RemoteWeaponPresentation.Turn.cs`, `RemoteWeaponPresentation.Utility.cs`, `RemoteWeaponPresentation.Wall.cs`, `RemoteWeaponPresentation.cs`, `WeaponVisualRig.cs`
- `Emberdelve/Runtime/Skills/Behaviors/`: `BattleCryBehavior.cs`, `DashBehavior.cs`, `MultiShotBehavior.cs`, `PiercingShotBehavior.cs`
- `Emberdelve/Runtime/Skills/`: `CharacterStatStack.cs`, `RangedSkillUtility.cs`, `SkillCaster.cs`, `SkillContracts.cs`, `SkillLoadoutStore.cs`
- `Emberdelve/Runtime/Stats/`: `EffectiveStatsSnapshot.cs`, `StatsComponent.cs`

### Перенести без изменений · 6
- `Emberdelve/Runtime/Combat/`: `CombatFlowRules.cs`, `SwingGeometry.cs`
- `Emberdelve/Runtime/Player/`: `BowGuardShape.cs`, `CrossbowGuardShape.cs`, `GuardBladeBox.cs`, `GuardShieldShape.cs`

### Перенести в сборки вида, интерфейса и звука · 21
- `DakaDakaCryptDemo/`: `CisternEffects.cs`, `CryptRaidEffects.cs`
- `Emberdelve/Runtime/AI/`: `MobClothSimulation.cs`
- `Emberdelve/Runtime/Combat/`: `ProjectileVisual.cs`
- `Emberdelve/Runtime/Player/`: `BodyFirstPersonView.cs`, `BodyRangedMotion.cs`, `BodySwordMotion.Greatsword.cs`, `BodySwordMotion.GreatswordEquip.cs`, `BodySwordMotion.cs`, `CombatEyeMotion.cs`, `CombatReactionPose.cs`, `CrossbowAppearance.cs`, `CrossbowGoatsFoot.cs`, `EquippedArmorView.cs`, `GuardReactionMotion.cs`, `GuardZoneVisual.cs`, `HandheldTorchVisual.cs`, `HumanJointRanges.cs`, `PortalSpectatorCamera.cs`, `PotionDrinkPresentation.cs`, `WornClothSimulation.cs`

### Старые тесты, которые описывают это поведение · 32
- `Emberdelve/Tests/EditMode/Combat/`: `AmmoOwnershipTests.cs`, `ArmorCurveTests.cs`, `CombatReactionRulesTests.cs`, `DamageOverTimeTests.cs`, `GuardShieldShapeTests.cs`, `HitStopTimeTests.cs`, `RangedMoveMultiplierTests.cs`, `RiposteDataTests.cs`, `ShieldHandContactTests.cs`, `ShieldSwordClearanceTests.cs`, `SkillLoadoutStoreTests.cs`, `SwingDamageOrderTests.cs`, `UnarmedPunchPoseTests.cs`, `WeaponClearanceTests.cs`
- `Emberdelve/Tests/EditMode/NetInventory/`: `AvatarCombatWireTests.cs`, `CombatReactionWireTests.cs`
- `Emberdelve/Tests/EditMode/Visual/`: `BowHandHoldTests.cs`, `CrouchJumpBodyTests.cs`, `FirstPersonSwingTests.cs`, `GreatswordEquipTests.cs`, `GreatswordMotionTests.cs`, `GuardReactionPresentationTests.cs`, `HipQuiverTests.cs`, `LateralFootworkTests.cs`, `PlayerWalkPresentationTests.cs`, `RangedHoldTests.cs`, `RapierWallTests.cs`, `StationaryTurnTests.cs`, `ThrustWallTests.cs`, `WalkingTerrainTests.cs`, `WeaponContactTests.cs`, `WeaponViewModelTests.cs`

### Проверить
- На эталонных положениях список урона совпадает точно: тик, цель, зона, число.
- Время до смерти и длительность боя укладываются в допуск.
- При 50 и 150 мс доля подтверждённых попаданий не ниже, чем «до». Отбитые удары считаются отдельно.
- Атакующий с задержкой 150 мс бьёт через 100 мс после того, как цель подняла защиту. Живой игрок удар отбивает, по мобу и боту удар проходит. При задержке 0 мс удар отбивают все.
- До ответа сервера клиент не показывает кровь ни по игроку, ни по боту.

**Шаг закончен, когда** на одном вводе урон совпадает точно, попадания подтверждаются и при задержке.

### Остановиться и спросить человека
- Правило защиты даёт заметно другой бой, чем в старой игре, даже без задержки.
- Старая и новая логика расходятся, и видно, что ошибалась старая.

**Как вернуть назад.** Новый бой включён только в новом мире. Отменяется ветка механики.

## Шаг 7. Предметы

**Цель.** Перенести вещи так, чтобы их нельзя было удвоить или потерять.

**Можно начинать, когда:** бой переносится без расхождений.

### Сделать
1. Опиши вещи как записи в буфере контейнера. Сумка, сундук, тело и предмет на полу — один и тот же контейнер.
2. Собери очередь команд: `InventoryRequest` проверяется, выполняется по одному и возвращает `InventoryResult`. Повтор с тем же номером ничего не меняет.
3. Перенеси взаимодействие: цель находит луч по слою Interact, удержание считает сервер.
4. Перенеси снаряжение, пояс, расходники, сундуки, обыск и тела.
5. Перенеси добычу. На одинаковых seed результат должен совпасть со старым. По имени файла эталонная запись добычи в проекте уже есть: `EmberdelveLootGoldenCaptureGate`.
6. Перенеси снимок входа `LoadoutSnapshot`.
7. Переведи HUD и окна инвентаря: читают компоненты, отправляют запросы.

### Системы
| Система | Группа | Что делает | Сборка |
|---|---|---|---|
| `InteractionTargetSystem` | 5. Действия | ищет предмет под взглядом лучом по слою Interact | Simulation.Player |
| `InteractionHoldSystem` | 8. Взаимодействие | считает удержание кнопки | Simulation.Player |
| `ConsumableSystem` | 5. Действия | ведёт применение зелья и лечение | Simulation.Player |
| `ItemIdentitySystem` | 9. Предметы | выдаёт номера экземпляров | Simulation.Items |
| `InventoryCommandSystem` | 9. Предметы | выполняет очередь перемещений по одному | Simulation.Items |
| `EquipSystem` | 9. Предметы | обновляет слоты и вклад вещей | Simulation.Items |
| `BeltSystem` | 9. Предметы | переключает пояс и активное оружие | Simulation.Items |
| `LootRollSystem` | 9. Предметы | бросает добычу по таблице и seed | Simulation.Items |
| `DropSystem` | 9. Предметы | просит создать вещь на полу | Simulation.Items |
| `ItemSpawnSystem` | 11. Создание и удаление | создаёт вещь на полу или сундук из префаба | Simulation.Items |
| `PickupSystem` | 9. Предметы | превращает подбор в запрос к контейнеру | Simulation.Items |
| `ChestOpenSystem` | 8. Взаимодействие | открывает сундук после удержания | Simulation.Items |
| `LootSearchSystem` | 9. Предметы | открывает вещи по мере обыска | Simulation.Items |
| `CorpseSpawnSystem` | 9. Предметы | переносит вещи погибшего в новую сущность | Simulation.Items |
| `HudBindSystem` | 14. Картинка и звук | передаёт в HUD изменившиеся значения, а из экранов — запросы | UI |

### Данные
| Имя | Вид | Что хранит | Кто меняет | По сети |
|---|---|---|---|---|
| `ActiveWeapon` | Компонент | что сейчас в руках | BeltSystem | да |
| `BeltSlot[]` | Буфер | быстрые ячейки пояса | BeltSystem | да |
| `ChestState` | Компонент | закрыт, открыт | ChestOpenSystem | да |
| `ConsumableUse` | Компонент | предмет в применении и таймер | ConsumableSystem | да |
| `ContainerAccess` | Компонент | кто сейчас обыскивает | LootSearchSystem | да |
| `ContainerInfo` | Компонент | вид и размер контейнера | запекается из префаба | да |
| `CorpseOwner` | Компонент | чьё это тело | CorpseSpawnSystem | да |
| `CorpseTag` | Метка | контейнер появился после смерти | CorpseSpawnSystem | да |
| `EquipmentSlotRef[]` | Буфер | номер вещи в каждом слоте | EquipSystem | да |
| `GuardShapeRef` | Компонент | форма защиты для этого оружия | EquipSystem | нет |
| `HealOverTime` | Компонент | лечение, растянутое по времени | ConsumableSystem | нет |
| `HoldProgress` | Компонент | удержание кнопки игроком | InteractionHoldSystem | да |
| `Interactable` | Компонент | тип и радиус действия | запекается из префаба | нет |
| `InteractionDone[]` | Входящий буфер | завершённое действие с целью; разбирает система самой цели: DoorSystem, ChestOpenSystem, WorldLightSystem, PickupSystem | InteractionHoldSystem | нет |
| `InteractionTarget` | Компонент | на что смотрит игрок | InteractionTargetSystem | нет |
| `InventoryItem[]` | Буфер | вещи в контейнере | InventoryCommandSystem | да |
| `InventoryResult` | Запрос RPC | ответ и причина отказа | InventoryCommandSystem | да |
| `ItemAffix[]` | Буфер | номер вещи, свойство, значение | InventoryCommandSystem | да |
| `ItemUid` | Singleton | счётчик номеров вещей на сервере | ItemIdentitySystem | нет |
| `SearchProgress[]` | Буфер | какие вещи уже раскрыты | LootSearchSystem | да |
| `WeaponRef` | Компонент | ссылка на Blob оружия | EquipSystem | нет |

### Прочитать и воссоздать в новой схеме · 28
- `Emberdelve/Net/`: `CorpseContainerScreenController.cs`
- `Emberdelve/Net/Rules/`: `CorpseContainerUiSession.cs`, `CorpsePresenceStateTable.cs`
- `Emberdelve/Runtime/Interaction/`: `ChestInteractable.cs`, `InteractionRules.cs`, `Interactor.cs`
- `Emberdelve/Runtime/Items/`: `ConsumableChannel.cs`, `ContainerSnapshot.cs`, `ContainerSnapshotValidator.cs`, `CorpseContainerModel.cs`, `CorpseLootManifest.cs`, `CorpseLootRegistry.cs`, `Equipment.cs`, `GearScore.cs`, `HotbarController.cs`, `Inventory.cs`, `InventoryCommand.cs`, `ItemInstance.cs`, `ItemInstanceAuthority.cs`, `ItemSnapshot.cs`, `ItemUidRegistry.cs`, `LoadoutSnapshot.cs`, `LootPickup.cs`, `LootRoller.cs`, `LootTableRollService.cs`, `NetworkLoadoutState.cs`, `RaidSession.cs`
- `Emberdelve/Runtime/Level/`: `ChestSpawner.cs`

### Перенести без изменений · 3
- `Emberdelve/Runtime/Core/`: `DeterministicRng.cs`
- `Emberdelve/Runtime/Items/`: `LootSearchRules.cs`, `QuickBeltRules.cs`

### Перенести в сборки вида, интерфейса и звука · 9
- `Emberdelve/Runtime/UI/`: `CharacterSidebar.cs`, `CharacterStatsView.cs`, `DeveloperSpawnPanel.cs`, `HudController.cs`, `InventoryScreenController.cs`, `InventoryScreenModel.cs`, `ItemTooltip.cs`, `LootPanelStyle.cs`, `QuickAccessWheelView.cs`

### Старые тесты, которые описывают это поведение · 23
- `Emberdelve/Tests/EditMode/Combat/`: `CorpseContainerModelTests.cs`, `CorpseLootManifestTests.cs`, `EquipAtomicityTests.cs`, `HandsRulesTests.cs`, `HealingStackCapacityTests.cs`, `InventoryInitializationTests.cs`, `LootReentrancyTests.cs`, `NetworkLoadoutStateTests.cs`, `PhysicalQuickBeltTests.cs`, `QuickBeltMigrationTests.cs`, `StackDropTransactionTests.cs`, `StackSplitTests.cs`, `SwordFamilyTests.cs`
- `Emberdelve/Tests/EditMode/NetInventory/`: `ChestNetworkIdTests.cs`, `CorpseContainerWireTests.cs`, `FloorLootWireTests.cs`, `InventoryIntentWireTests.cs`, `LootSearchTests.cs`, `RoyaleWorldRetirementTests.cs`
- `Emberdelve/Tests/EditMode/Visual/`: `ChestLidMotionTests.cs`, `HandheldTorchTests.cs`, `WornCloakPresentationTests.cs`, `WornSkinPresentationTests.cs`

### Проверить
- Добыча совпадает на всём наборе seed.
- Обрыв связи между запросом и ответом, повтор запроса и два игрока у одного сундука не меняют общее число вещей.
- Чужая сумка клиенту не приходит.

**Шаг закончен, когда** проверка на дубликаты проходит при потере пакетов и обрыве связи.

### Остановиться и спросить человека
- Меняется формат сохранения или снаряжения.
- Старая игра допускает то, что новая транзакция запрещает.

**Как вернуть назад.** Старый инвентарь продолжает работать в старой игре. Отменяется ветка.

## Шаг 8. Мир и мобы

**Цель.** Собрать настоящий этаж и заселить его.

**Можно начинать, когда:** вещи и бой работают на одной комнате.

### Сделать
1. Перенеси план этажа: сервер считает его из seed, отправляет один раз, клиент подтверждает сборку.
2. Собери этаж из одинаковых префабов-сущностей на сервере и клиенте. Комнаты и стены не реплицируются.
3. Перенеси двери и бочки. `ColliderStateSystem` работает и у клиента, и у сервера, иначе игрок упрётся в открытую дверь.
4. Запеки сетку навигации по тем же коллайдерам и сравни проходимость со старой.
5. Перенеси мобов по одному виду: данные, мозг, выбор атаки, облик, звук.
6. Перенеси ботов. Они пишут `PlayerCommand` и подчиняются тем же проверкам, что и человек.
7. Включи видимость комнат и `FloorRelevancySystem`: клиент получает сущности только своего этажа.
8. У вида комнат оставь упрощённые коллайдеры PhysX для обломков. На сервере их быть не должно.

### Системы
| Система | Группа | Что делает | Сборка |
|---|---|---|---|
| `FloorPlanSystem` | 11. Создание и удаление | рассчитывает план из seed | Simulation.World |
| `FloorBuildSystem` | 11. Создание и удаление | создаёт комнаты, двери и столкновения | Simulation.World |
| `FloorReadySystem` | 11. Создание и удаление | сообщает, что этаж собран | Simulation.World |
| `NavGridBuildSystem` | 11. Создание и удаление | склеивает сетку этажа из комнат | Simulation.World |
| `PathfindSystem` | 3. Решения ИИ | ищет путь по сетке в фоновой задаче | Simulation.World |
| `FloorPopulateSystem` | 11. Создание и удаление | расставляет мобов, сундуки и предметы | Simulation.World |
| `DoorSystem` | 8. Взаимодействие | открывает и закрывает двери | Simulation.World |
| `BreakableSystem` | 7. Урон и смерть | ломает бочки и другие предметы | Simulation.World |
| `ColliderStateSystem` | 4. Движение | ставит дверям и бочкам форму столкновения по их состоянию | Simulation.World |
| `WorldLightSystem` | 8. Взаимодействие | зажигает и гасит источники | Simulation.World |
| `PerceptionSystem` | 3. Решения ИИ | выбирает цели по зрению и слуху | Simulation.World |
| `BrainSystem` | 3. Решения ИИ | переключает состояние моба | Simulation.World |
| `AttackChoiceSystem` | 3. Решения ИИ | выбирает атаку | Simulation.World |
| `EnemySpawnSystem` | 11. Создание и удаление | создаёт моба из префаба | Simulation.World |
| `SteeringSystem` | 3. Решения ИИ | ведёт моба по точкам пути | Simulation.World |
| `BotPlanSystem` | 3. Решения ИИ | ставит боту цель: добыча, бой, выход | Simulation.World |
| `BotCommandSystem` | 3. Решения ИИ | превращает план бота в команду игрока | Simulation.World |
| `RoomVisibilitySystem` | 11. Создание и удаление | отмечает видимые комнаты | Simulation.World |
| `FloorRelevancySystem` | 12. Снимок | оставляет клиенту сущности его этажа | Net |
| `FloorPlanSendSystem` | 12. Снимок | отправляет план и ждёт подтверждения | Net |
| `FloorPlanReceiveSystem` | 2. Приём и проверка | собирает план этажа из сообщения | Net |
| `EnemyViewSystem` | 14. Картинка и звук | ведёт походку, замах и распад | View |
| `LightBudgetSystem` | 14. Картинка и звук | выбирает, какие лампы гореть | View |
| `RoomViewSystem` | 14. Картинка и звук | включает детали видимых комнат | View |
| `EnemyAudioSystem` | 14. Картинка и звук | ведёт длинные звуки мобов | Audio |

### Данные
| Имя | Вид | Что хранит | Кто меняет | По сети |
|---|---|---|---|---|
| `AggroTarget` | Компонент | текущая цель | PerceptionSystem | нет |
| `AttackChoice` | Компонент | выбранная атака | AttackChoiceSystem | нет |
| `BotBrain` | Компонент | цель и план бота | BotPlanSystem | нет |
| `BotGoal` | Компонент | текущее намерение: добыча, бой, выход | BotPlanSystem | нет |
| `Breakable` | Компонент | прочность | BreakableSystem | да |
| `DoorState` | Компонент | открыта, заперта | DoorSystem | да |
| `EncounterRef` | Компонент | набор мобов для комнаты | FloorBuildSystem | нет |
| `EnemyBrain` | Компонент | состояние и таймер | BrainSystem | да |
| `EnemyRef` | Компонент | ссылка на Blob моба | EnemySpawnSystem | да |
| `EnemyTag` | Метка | это моб | запекается из префаба | да |
| `FloorPlan` | Blob | какие комнаты где стоят; сервер считает, клиент получает | FloorPlanSystem, FloorPlanReceiveSystem | план |
| `FloorReadyRequest` | Запрос RPC | клиент сообщает, что этаж собран | FloorReadySystem | да |
| `LootSeed` | Компонент | число, от которого зависит бросок | FloorPopulateSystem | нет |
| `LootTableRef` | Компонент | таблица добычи | FloorPopulateSystem | нет |
| `NavBlocker` | Включаемый флаг | закрывает ячейку сетки | DoorSystem | нет |
| `NavGrid` | Blob | проходимая сетка этажа | NavGridBuildSystem | нет |
| `PathRequest` | Включаемый флаг | нужен новый путь | BrainSystem, BotPlanSystem | нет |
| `PathStep[]` | Буфер | точки пути | PathfindSystem | нет |
| `Perception` | Компонент | радиус, угол, очередь обновления | PerceptionSystem | нет |
| `RoomLink[]` | Буфер | проходы в соседние комнаты | FloorBuildSystem | нет |
| `RoomPlacement` | Компонент | модуль, позиция, поворот | FloorBuildSystem | нет |
| `RoomVisibility` | Включаемый флаг | комната видна игроку | RoomVisibilitySystem | нет |
| `SpawnPoint[]` | Буфер | где появляются мобы и вещи | запекается из префаба | нет |
| `SteerInput` | Входящий буфер | желаемое направление моба; разбирает CharacterMoveSystem | SteeringSystem | нет |
| `WorldLight` | Компонент | источник горит или потушен | WorldLightSystem | да |

### Прочитать и воссоздать в новой схеме · 26
- `Emberdelve/Art/Models/Original/EmberKeeper/`: `EmberKeeperFireball.cs`
- `Emberdelve/Runtime/AI/`: `BellRingerAudio.cs`, `BotOutfitter.cs`, `DoorwayMovementBlocker.cs`, `EnemyAgent.cs`, `EnemyBrain.cs`, `EnemyVisualDriver.cs`, `NavGridPathfinder.cs`, `NavGridSurface.cs`, `RoyaleBotController.cs`
- `Emberdelve/Runtime/Core/`: `NavGridData.cs`
- `Emberdelve/Runtime/Interaction/`: `BreakableBarrel.cs`, `DungeonDoorInteractable.cs`, `WorldLightInteractable.cs`
- `Emberdelve/Runtime/Level/`: `DungeonDoorwaySpawner.cs`, `DungeonModulePlanSession.cs`, `DungeonModuleSceneAssembler.cs`, `DungeonWayfinding.cs`, `FloorContentSpawner.cs`, `RatNest.cs`, `RoyaleClientMaps.cs`, `RoyaleMapSnapshot.cs`
- `Emberdelve/Runtime/Level/MiniMap/`: `CryptEncounters.cs`, `CryptPassage.cs`, `CryptRoomSight.cs`, `MiniMapAssembler.cs`

### Перенести без изменений · 7
- `Emberdelve/Runtime/AI/`: `EnemyAttackChoice.cs`, `EnemyAttackPhase.cs`
- `Emberdelve/Runtime/Level/`: `DungeonModulePlan.cs`, `DungeonModulePlanCodec.cs`, `DungeonModulePlanner.cs`
- `Emberdelve/Runtime/Level/MiniMap/`: `MiniMapPlanner.cs`, `MiniMapRaidPlan.cs`

### Перенести в сборки вида, интерфейса и звука · 8
- `Emberdelve/Runtime/AI/`: `EnemyDormantPose.cs`, `OathbrokenKnightVisual.cs`
- `Emberdelve/Runtime/Interaction/`: `ChestLidMotion.cs`
- `Emberdelve/Runtime/Level/`: `ChestVisualDriver.cs`, `ChestVisualSet.cs`
- `Emberdelve/Runtime/Level/MiniMap/`: `CryptEmberSeal.cs`, `CryptLightBudget.cs`
- `Emberdelve/Runtime/Player/`: `FloorTransitPresentation.cs`

### Старые тесты, которые описывают это поведение · 27
- `Emberdelve/Tests/EditMode/Combat/`: `BreakableBarrelTests.cs`, `EnemyGuardAndStaggerTests.cs`
- `Emberdelve/Tests/EditMode/Level/`: `BellKeeperTests.cs`, `CryptFloorTests.cs`, `CryptRoomSightTests.cs`, `CryptVesselTests.cs`, `DungeonDoorInteractableTests.cs`, `DungeonFurnishingAccessTests.cs`, `DungeonLayoutFamilyTests.cs`, `EnemyArcherTests.cs`, `EnemyDormancyTests.cs`, `EnemyMeleeBrainTests.cs`, `ExpandedRoomTraversalTests.cs`, `HeightNavigationTests.cs`, `NavGridSearchTests.cs`, `RatNestTests.cs`, `RoyaleFloorCatalogTests.cs`, `StagedDungeonFloorTests.cs`, `WorldLightInteractableTests.cs`
- `Emberdelve/Tests/EditMode/NetInventory/`: `DoorNetworkBridgeTests.cs`, `NetEnemyPresentationWireTests.cs`, `RoyaleEnemyRetirementTests.cs`
- `Emberdelve/Tests/EditMode/Visual/`: `EnemyBloodFeedbackTests.cs`, `EnemyVisualQuaterniusTests.cs`, `MobClothTests.cs`, `OathbrokenGreatswordTests.cs`, `RetiredFloorAvatarTests.cs`

### Проверить
- План этажа совпадает со старым на всём наборе seed.
- Мобы и боты проходят весь маршрут, никто не застревает.
- Клиент не получает сущности чужого этажа.
- Сборка этажа не даёт кадра длиннее порога.

**Шаг закончен, когда** этаж из того же seed совпадает со старым, мобы проходят весь маршрут.

### Остановиться и спросить человека
- Комнате нужен невыпуклый коллайдер с большим числом треугольников.
- Проходимость отличается от старой.

**Как вернуть назад.** Отдельная сцена с этажом, игра её не использует.

## Шаг 9. Рейд

**Цель.** Собрать полный рейд от лобби до итога.

**Можно начинать, когда:** этаж собирается, мобы и боты работают.

### Сделать
1. Раздели `RunDirector` на состояние рейда, часы, этажи, состав и население.
2. Перенеси спуск: волны порталов, удержание группой, переход на следующий этаж.
3. Перенеси зону. Урон снаружи идёт через `DamageEvent[]`, прямого доступа к здоровью у неё нет.
4. Перенеси эвакуацию и итог. Повторный итог с тем же номером не засчитывается.
5. Подключи лобби и профиль: на входе `LaunchRequest` и снаряжение, на выходе итог.
6. После рейда уничтожай оба мира целиком и проверяй, что память вернулась.
7. Офлайн запускай как сервер и клиент в одном процессе.

### Системы
| Система | Группа | Что делает | Сборка |
|---|---|---|---|
| `RaidTeardownSystem` | Вне тика | передаёт итог профилю и закрывает миры | App |
| `RaidPhaseSystem` | 10. Рейд | переключает фазу матча | Simulation.Raid |
| `RosterSystem` | 10. Рейд | ведёт список участников | Simulation.Raid |
| `RaidClockSystem` | 10. Рейд | ведёт часы и расписание | Simulation.Raid |
| `FloorFlowSystem` | 10. Рейд | открывает и закрывает этажи | Simulation.Raid |
| `DescentSystem` | 10. Рейд | выпускает волны порталов и считает удержание | Simulation.Raid |
| `FloorTransitSystem` | 10. Рейд | переводит отряд на следующий этаж | Simulation.Raid |
| `ZoneSystem` | 10. Рейд | сужает зону и наносит урон снаружи | Simulation.Raid |
| `PopulationSystem` | 10. Рейд | добирает ботов и мобов | Simulation.Raid |
| `ExtractionSystem` | 10. Рейд | проверяет выход из рейда | Simulation.Raid |
| `RaidResultSystem` | 10. Рейд | собирает итог | Simulation.Raid |
| `DevSpawnSystem` | 10. Рейд | создаёт сущности по команде разработчика | Simulation.Raid |
| `MusicMixSystem` | 14. Картинка и звук | смешивает фон и боевую музыку | Audio |

### Данные
| Имя | Вид | Что хранит | Кто меняет | По сети |
|---|---|---|---|---|
| `BotTag` | Метка | участником управляет сервер | PopulationSystem | нет |
| `DescentPortal` | Компонент | волна и вместимость | DescentSystem | да |
| `ExtractionPoint` | Компонент | выход открыт или закрыт | ExtractionSystem | да |
| `FloorId` | Компонент | на каком этаже сущность | FloorTransitSystem | да |
| `FloorPhase` | Компонент | строится, готов, закрыт | FloorFlowSystem | да |
| `FloorTransit` | Включаемый флаг | персонаж между этажами | FloorTransitSystem | да |
| `GroupHold[]` | Буфер | кто из отряда удерживает портал | DescentSystem | да |
| `PopulationTarget` | Singleton | сколько участников и мобов нужно | PopulationSystem | нет |
| `RaidClock` | Singleton | обратный отсчёт в тиках сервера | RaidClockSystem | да |
| `RaidSeed` | Singleton | число, из которого строится весь рейд | RaidPhaseSystem | да |
| `RaidState` | Singleton | фаза матча | RaidPhaseSystem | да |
| `RosterEntry[]` | Буфер | участники и их статус | RosterSystem | да |
| `RunResultData` | Запрос RPC | исход и вынесенная добыча | RaidResultSystem | да |
| `ZoneState` | Singleton | радиус и фаза зоны | ZoneSystem | да |

### Прочитать и воссоздать в новой схеме · 16
- `Emberdelve/Runtime/Core/`: `RunContext.cs`
- `Emberdelve/Runtime/Feedback/`: `DungeonAmbience.cs`
- `Emberdelve/Runtime/Flow/`: `DeveloperRaidSpawner.cs`, `PlayerRaidClock.cs`, `RoyaleDescentDriver.cs`, `RoyaleFloorCoordinator.cs`, `RoyaleFloorEncounter.cs`, `RoyalePopulationDriver.cs`, `RoyaleZoneBoundary.cs`, `RunDirector.cs`
- `Emberdelve/Runtime/Interaction/`: `DescentPortalGroup.cs`, `DescentPortalSlot.cs`, `ExtractionPoint.cs`
- `Emberdelve/Runtime/Items/`: `OfflineProfile.cs`, `OfflineProfileSession.cs`
- `Emberdelve/Runtime/Net/`: `NetLobbyBridge.cs`

### Перенести без изменений · 1
- `Emberdelve/Runtime/Items/`: `StrictJson.cs`

### Перенести в сборки вида, интерфейса и звука · 6
- `Emberdelve/Runtime/UI/`: `LobbyController.cs`, `LobbyOnlinePanel.cs`, `LobbyScreenView.cs`, `RaidPreparationScreen.cs`, `ResultScreenController.cs`, `SkillLoadoutScreen.cs`

### Старые тесты, которые описывают это поведение · 23
- `Emberdelve/Tests/EditMode/Combat/`: `AmmoOwnershipRuntimeTests.cs`, `BotOutfitterTests.cs`, `CarriedAmmoRuntimeTests.cs`, `HeldTorchCombatTests.cs`, `InteractorPortalTargetTests.cs`, `OfflineAmmunitionTests.cs`, `OfflineProfileTests.cs`, `RoyaleDescentRuntimeTests.cs`, `RoyaleInitialPopulationTests.cs`, `RoyaleSourceRetirementTests.cs`, `RunDirectorTerminalInputTests.cs`, `StackDropAuthorityTests.cs`
- `Emberdelve/Tests/EditMode/Level/`: `DungeonModulePlannerTests.cs`, `FloorScopedChestTests.cs`, `RaidInspectionModeTests.cs`, `RoyaleMapSnapshotTests.cs`
- `Emberdelve/Tests/EditMode/NetInventory/`: `InventoryDropRollbackTests.cs`, `NetBotRegistrationTests.cs`, `RecoveredAmmoTests.cs`, `RoyaleClockTests.cs`, `RunResultWireTests.cs`
- `Emberdelve/Tests/EditMode/NetRules/`: `NetResultNavigationTests.cs`
- `Emberdelve/Tests/EditMode/Visual/`: `RaidReadabilityTests.cs`

### Проверить
- Автоматический рейд доходит до эвакуации офлайн, на хосте и на выделенном сервере.
- Десять рейдов подряд не увеличивают память.
- Профиль после рейда совпадает со старым на тех же данных.

**Шаг закончен, когда** автоматический рейд доходит до эвакуации офлайн и на выделенном сервере.

### Остановиться и спросить человека
- Меняется формат профиля.
- Старые режимы запуска ведут себя по-разному, и непонятно, какой правильный.

**Как вернуть назад.** Новый рейд включается флагом запуска.

## Шаг 10. Переключение

**Цель.** Сделать новый путь основным и доказать, что игра не стала хуже.

**Можно начинать, когда:** полный рейд проходит во всех режимах.

### Сделать
1. Включи новый путь по умолчанию, старый оставь за флагом запуска.
2. Сними все замеры «после» на той же машине и в тех же условиях, что на шаге 1. Чередуй старую и новую сборку.
3. Заполни таблицу сравнения и дай по каждой строке один из четырёх выводов: лучше, без изменений, хуже, нельзя сравнить.
4. Проведи слепую проверку управления: люди играют в обе версии и не знают, где какая.
5. Разбери каждую строку «хуже»: причина, цена исправления, предложение.

### Проверить
- Полный набор проверок проходит на новом пути.
- Точные сравнения совпали, остальные уложились в пороги.

**Шаг закончен, когда** полный набор проверок зелёный, замеры «после» не хуже порогов.

### Остановиться и спросить человека
- Решение о переключении принимает человек по таблице сравнения.

**Как вернуть назад.** Флаг запуска возвращает старый путь.

## Шаг 11. Удаление старого

**Цель.** Убрать всё, что заменено.

**Можно начинать, когда:** человек принял переключение, новый путь отработал согласованный срок.

### Сделать
1. Поставь тег. Покажи человеку список на удаление и дождись согласия.
2. Удали файлы из списка ниже и старые версии перестроенных файлов.
3. Удали пакет `com.unity.netcode.gameobjects`.
4. Пакеты OpenKCC и Ragdoll: рабочий код к ним не обращается. Проверь префабы и сцены, затем предложи удалить.
5. Переведи стенды и инструменты, которые ссылались на старые классы. Старые тесты замени новыми с тем же смыслом.
6. Проверь PhysX: к нему обращаются только `Emberdelve.View` и стенды.

### Удалить · 63
- `Emberdelve/Net/`: `AvatarArmorWire.cs`, `AvatarCombatWire.cs`, `CorpseContainerWire.cs`, `CorpseLootWorldPresenter.cs`, `CorpseWorldInteractable.cs`, `DescentPortalWire.cs`, `FloorLootWire.cs`, `FloorMovementWire.cs`, `InventoryIntentWire.cs`, `NetBreakableWorld.cs`, `NetCombatSender.cs`, `NetCombatServer.cs`, `NetCombatWire.cs`, `NetDescentPortalViews.cs`, `NetDungeonModulePlanClient.cs`, `NetEnemyViews.cs`, `NetExtractionClient.cs`, `NetExtractionServer.cs`, `NetFinalExitView.cs`, `NetInputSender.cs`, `NetInventoryClient.cs`, `NetInventoryServer.cs`, `NetMoveWire.cs`, `NetMovementServer.cs`, `NetOwnerCombatView.cs`, `NetOwnerPrediction.cs`, `NetOwnerRunResultView.cs`, `NetOwnerSkillView.cs`, `NetPlayerRig.cs`, `NetPrefabCatalog.cs`, `NetRatNests.cs`, `NetRoyaleMapClient.cs`, `NetRoyaleMapServer.cs`, `NetRoyaleZoneBoundary.cs`, `NetSkillSender.cs`, `NetSkillServer.cs`, `NetSkillWire.cs`, `NetWorldLights.cs`, `NetworkLoadoutWire.cs`, `OfflineLootService.cs`, `OfflineRoyaleLoot.cs`, `OfflineRoyalePopulation.cs`, `RaidClockWire.cs`, `RoyaleZoneWire.cs`, `RunResultWire.cs`
- `Emberdelve/NetRules/`: `CombatVitalsData.cs`, `MoveInputAggregator.cs`, `PredictedState.cs`, `PredictionRing.cs`, `ReconcileRules.cs`, `ServerMoveInputBuffer.cs`, `SkillStateData.cs`
- `Emberdelve/Runtime/Combat/`: `IProjectileBurst.cs`
- `Emberdelve/Runtime/Core/`: `GameServices.cs`, `IRetiredFloorLootSink.cs`
- `Emberdelve/Runtime/Interaction/`: `ReplicatedDescentPortalSlot.cs`
- `Emberdelve/Runtime/Items/`: `ICorpseDeathCustodian.cs`, `IWorldLootContainerHost.cs`, `LocalInventoryAuthority.cs`
- `Emberdelve/Runtime/Net/`: `NetRole.cs`, `NetSceneRoles.cs`
- `Emberdelve/Runtime/Review/`: `AssemblyInfo.cs`
- `Emberdelve/Runtime/UI/`: `AssemblyInfo.cs`

### Перевести стенды и инструменты · 28
- `DakaDakaCryptDemo/`: `CisternDuel.cs`, `CisternPanel.cs`, `CisternReflection.cs`, `CryptDemoHands.cs`, `CryptFireParticles.cs`, `CryptSkullGaze.cs`
- `DakaDakaCryptStudy/`: `CryptSentry.cs`, `CryptWalkthrough.cs`
- `DakaDakaLowPolyTest/`: `LowPolyFlicker.cs`, `LowPolyWalker.cs`
- `DakaDakaTestKit/`: `TestKit.cs`, `TestKitCameras.cs`, `TestKitCombat.cs`, `TestKitDebugView.cs`, `TestKitDraw.cs`, `TestKitFree.cs`
- `Emberdelve/Art/Models/Original/CinderSacristan/`: `CinderSacristanCastPreview.cs`
- `Emberdelve/Art/Models/Original/EmberKeeper/`: `EmberKeeperThrowPreview.cs`
- `Emberdelve/Net/`: `PackagedLobbyHostReview.cs`, `PackagedRaidFrames.cs`, `PackagedRaidReview.cs`
- `Emberdelve/Runtime/Combat/`: `CombatDiagnostics.cs`
- `Emberdelve/Runtime/Feedback/`: `PixelFxPreview.cs`, `ProceduralAudio.cs`
- `Emberdelve/Runtime/Level/`: `ModularOfflineRunProof.cs`, `MovementProofGeometry.cs`
- `Emberdelve/Runtime/Review/`: `EmberdelveReviewBridge.cs`, `SkeletonStage.cs`

### Проверить
- Поиск `Unity.Netcode`, `GameServices` и `NetRole` по коду ничего не находит.
- Ссылок против слоёв — 0, проверка границ стала запретом.
- Игра собирается с нуля, полный набор проверок проходит.

**Шаг закончен, когда** нет ссылок на Netcode for GameObjects, к PhysX обращаются только картинка и стенды.

### Остановиться и спросить человека
- Файл из списка используется в сцене или префабе.
- Тест проверял поведение, для которого нет нового теста.

**Как вернуть назад.** Вернуться к тегу. Поэтому удаление идёт отдельной веткой.

## Шаг 12. Масштаб

**Цель.** Ускорить то, что действительно мешает.

**Можно начинать, когда:** старый код удалён, есть свежие замеры.

### Сделать
1. Найди по Profiler самую дорогую группу систем и запиши исходное число.
2. Включи Burst и фоновые задачи для поиска пути, восприятия и перебора попаданий, если замер показал их.
3. Если дорог прогноз при большой задержке, проверь `Multi Threaded` у `Physics Step` и размер пачки `MaxPredictionStepBatchSize`.
4. Если дорога отрисовка этажа, поставь Entities Graphics и проверь 25 своих шейдеров на DOTS Instancing.
5. После каждого изменения повтори тот же замер. Не дало выигрыша больше шума — отмени.

### Проверить
- Целевое число мобов и ботов держится в бюджете тика.
- Поведение по-прежнему совпадает с эталоном.

**Шаг закончен, когда** целевое число мобов и ботов держится в бюджете.

### Остановиться и спросить человека
- Ускорение требует изменить поведение или вид.

**Как вернуть назад.** Каждое ускорение — отдельный коммит.

## Отчёт после каждого шага
1. Что сделано: пункты шага и ссылки на коммиты.
2. Где карта разошлась с кодом и какое решение принято.
3. Какие проверки запущены и что они вывели.
4. Замеры этого шага рядом с исходными.
5. Что осталось, какие есть риски и вопросы к человеку.

## Замеры

Порядок: сначала поведение, потом скорость. «До» снимается на шаге 1, до установки пакетов. «После» — на шаге 10. Пороги стоят в столбце «Годится, если», человек утвердил их 26.12.2026.

### Когда измерять
| Когда | Что это | Что снять |
|---|---|---|
| Шаг 1 | «До» | Добавить в старую игру недостающие счётчики, собрать её и снять все замеры. Затем «до против до», чтобы узнать шум. Сборку игры сохранить. |
| Шаг 2 | Цена пакетов | Сборка, компиляция, размер, запуск и кадр старой игры с установленными пакетами. Иначе их цену припишут новому коду. |
| Шаги 3–9 | Поведение по частям | После каждой механики — её точные сравнения и допуски. Скорость на этих шагах только записывается. |
| Шаг 10 | «После» | Все замеры на новой игре. Старая и новая сборка чередуются на одной машине. По результату человек решает, переключаться ли. |
| Шаг 12 | После ускорений | Только те строки, которые должно было изменить ускорение, и всё поведение целиком. |

### Сцены
| Сцена | Что происходит | Что показывает |
|---|---|---|
| А. Стоянка | Один игрок стоит в пустой комнате 2 минуты. | Постоянная цена кадра и тика, мусор |
| Б. Маршрут | Запись команд: ровный пол, ступени, склон, прыжки, стена вдоль, дверной проём. | Движение и столкновения |
| В. Бой | Запись команд: один игрок против 1, 10 и 30 мобов. Все виды оружия и умений. | Урон, реакции, рост цены от числа мобов |
| Г. Рейд | Автоматический рейд от лобби до эвакуации с полным составом ботов, один и тот же seed. | Кадр, тик, память в настоящей игре |
| Д. Сеть | Выделенный сервер и два клиента, остальные — боты. Задержка туда и обратно 0, 50 и 150 мс, потери 0 и 1 %. Помехи создаёт один и тот же внешний эмулятор сети: инструмент Netcode старую игру не замедлит. | Отклик, попадания, трафик, цена прогноза |
| Е. Серия | 10 рейдов подряд без перезапуска. | Утечки и накопление ошибок |

### Условия, которые записываются вместе с числами
- Машина, ОС, драйвер, режим питания
- Коммит и версия Unity
- Тип сборки и scripting backend: одинаковые у обеих версий
- Разрешение, качество, VSync и ограничение кадров выключены
- Сцена, seed, число игроков, ботов и мобов
- Задержка и потери
- Длительность, прогрев, номер прогона

### Поведение

Проверяется первым. Пока оно расходится, скорость сравнивать нельзя: это две разные игры.

| № | Замер | Сцена | Как снять | До | После | Тип | Годится, если |
|---|---|---|---|---|---|---|---|
| П1 | Путь тела | Б | Положение тела каждый тик. Маршрут разбить на участки, каждый начинать с эталонной точки: иначе ранняя ошибка накопится и испортит весь хвост. | Записать команды и положения, 3 прогона | Подать те же команды новому телу | допуск | 95 % тиков в пределах 5 см на ровном полу и 10 см на ступенях и склонах, время участка ±2 % |
| П2 | Урон | В | Список: тик, кто, кого, зона, число. Новой логике подаются эталонные положения, чтобы разница в движении не мешала. | Записать список | Сравнить построчно | точно | совпадает полностью |
| П3 | Добыча | — | Броски по таблицам на 1000 seed. | Сохранить результат | Повторить на тех же seed | точно | совпадает полностью |
| П4 | План этажа | — | Размещение комнат на 100 seed. | Сохранить планы | Повторить на тех же seed | точно | совпадает полностью |
| П5 | Сохранность вещей | Д | Обрыв связи, повтор запроса, два игрока у одного сундука. Считать вещи до и после. | Записать, где старая игра теряет или удваивает | Повторить те же случаи | точно | ни одной потери и ни одного дубля |
| П6 | Время до смерти | В | От первого удара до смерти цели, 50 боёв на каждый вид оружия. | Медиана и разброс | Медиана и разброс | допуск | медиана ±5 % |

### Сеть и отклик

Здесь виден главный смысл перехода: прогноз и откат.

| № | Замер | Сцена | Как снять | До | После | Тип | Годится, если |
|---|---|---|---|---|---|---|---|
| С1 | Подтверждённые попадания | Д | Клиент считает попадания, которые показал. Сервер — которые засчитал. Доля второго от первого. Отбитые удары считать отдельно, в долю не включать. | При 0, 50 и 150 мс | При 0, 50 и 150 мс | не хуже | не ниже «до», цель при 150 мс — 95 % |
| С2 | Отклик управления | Д | Время от нажатия до первого кадра, где тело сдвинулось. Записать тик ввода и номер кадра. | При 0 и 150 мс | При 0 и 150 мс | не хуже | не дольше «до», при 150 мс почти как при 0 |
| С3 | Поправки прогноза | Д | Сколько раз в минуту клиента поправил сервер и на сколько сантиметров. | Счётчик в `NetOwnerPrediction` | `PredictionErrorMetrics` из Netcode | не хуже | не чаще и не больше, чем «до» |
| С4 | Трафик | Д | Байт в секунду на клиента в обе стороны. Считать одним внешним измерителем, например счётчиком сетевого интерфейса: инструменты NGO и Netcode считают заголовки по-разному. | Средний и пиковый | Средний и пиковый | не хуже | не больше «до» + 10 % |
| С5 | Состав снимка | Д | Самые дорогие типы сущностей. Показывает Netcode Profiler. | Нет аналога | Первые 5 типов | для сведения | для поиска причин в С4 |

### Скорость

Все времена — в миллисекундах. Сборка Release, запись через `ProfilerRecorder` и `FrameTimingManager`.

| № | Замер | Сцена | Как снять | До | После | Тип | Годится, если |
|---|---|---|---|---|---|---|---|
| К1 | Кадр клиента | В, Г | Время кадра: медиана, p95, p99. Отдельно главный поток, рендер и видеокарта. | 6 прогонов | 6 прогонов | не хуже | медиана и p95 не хуже «до» + 5 %, p99 + 10 % |
| К2 | Тик сервера | Г, Д | Время тика: медиана, p95, p99 и доля тиков дольше бюджета. Бюджет равен 1000 / частота тика. | 6 прогонов | 6 прогонов | не хуже | p95 не хуже «до», тиков дольше бюджета не больше |
| К3 | Рост от числа мобов | В | Тик при 1, 10 и 30 мобах. Важен наклон: сколько стоит ещё один моб. | Наклон | Наклон | не хуже | наклон не круче «до» |
| К4 | Цена прогноза | Д | Кадр клиента при 150 мс минус кадр при 0 мс. | Разница | Разница | не хуже | кадр при 150 мс укладывается в порог К1 |
| К5 | Мусор | А, Г | Байт на кадр и число сборок мусора за рейд. | За рейд | За рейд | не хуже | не больше «до», цель в симуляции — 0 |
| К6 | Сборка этажа | Г | Общее время и самый длинный кадр при переходе на этаж. | Каждый этаж | Каждый этаж | не хуже | самый длинный кадр не хуже «до» |

### Память и размер

| № | Замер | Сцена | Как снять | До | После | Тип | Годится, если |
|---|---|---|---|---|---|---|---|
| Р1 | Пик памяти | Г | Клиент и сервер отдельно. | За рейд | За рейд | не хуже | не больше «до» + 10 % |
| Р2 | Рост за серию | Е | Память после выхода в лобби: рейд 2 против рейда 10. | Разница | Разница | не хуже | не больше шума |
| Р3 | Размер и запуск | — | Размер сборки, запуск до лобби, загрузка рейда. | 3 холодных запуска | 3 холодных запуска | для сведения | рост обсудить, если больше 10 % |

### Разработка

Ради этого проект и перестраивается. Первые три строки «до» уже посчитаны по индексу карты.

| № | Замер | Сцена | Как снять | До | После | Тип | Годится, если |
|---|---|---|---|---|---|---|---|
| Т1 | Самый большой цикл | — | Сколько рабочих файлов ссылаются друг на друга по кругу. | 180 из 427 | Пересчитать индекс | цель | цикл не выходит за одну сборку |
| Т2 | Радиус правки | — | Сколько файлов зависит от среднего файла, прямо и по цепочке. | 292 | Пересчитать индекс | цель | в разы меньше |
| Т3 | Ссылки против слоёв | — | Счётчик границ из шага 1. | 698 | Счётчик | цель | 0 |
| Т4 | Правка и проверка | — | Изменить один файл боя: время компиляции, вход в Play Mode. По 6 раз. | Медиана | Медиана | не хуже | не хуже «до» + 20 %: генераторы кода и Burst добавляют работы |
| Т5 | Тесты | — | Время всего набора и доля тестов, которым не нужна сцена. | 184 теста, только на чистые правила — 40 | Пересчитать | цель | доля без сцены растёт |
| Т6 | Сборка игры | — | Чистая и повторная сборка клиента и сервера. | 3 раза | 3 раза | для сведения | рост обсудить, если больше 20 % |

### Картинка и звук

| № | Замер | Сцена | Как снять | До | После | Тип | Годится, если |
|---|---|---|---|---|---|---|---|
| В1 | Кадры сравнения | В, Г | Одинаковые точки камеры и моменты боя: позы, хват, свет, ткань. | Набор кадров | Те же кадры рядом | допуск | человек не видит нежелательной разницы |
| В2 | Реакции | В | Число звуков и вспышек каждого типа за один записанный бой. | По типам | По типам | точно | совпадает, повторов нет |
| В3 | Ощущение управления | Б, В | Слепая проверка: 5 человек играют в обе версии в случайном порядке и отвечают, где лучше. | — | После настройки тела | допуск | новую версию не называют худшей чаще старой |

### Как сравнивать
1. **Сначала поведение, потом скорость.** Если урон или путь не совпали, быстрый кадр ничего не доказывает: возможно, игра просто делает меньше. Строка «точно» либо совпала полностью, либо нет. Правила ниже — для чисел с разбросом.
2. **Узнай шум.** Сравни «до» с «до» по тем же правилам. Самая большая разница между парами и есть шум. Всё, что меньше него, — не результат.
3. **Чередуй сборки.** До, после, до, после — 6 пар. Так нагрев, фоновые программы и кэш одинаково влияют на обе версии.
4. **Отбрось прогрев.** Первый запуск и первую минуту каждого прогона не считай: там загрузка и подготовка шейдеров.
5. **Бери медиану и p95, а не средний FPS.** Среднее прячет рывки. p95 — время, в которое укладываются 95 кадров из 100. По p99 видны редкие рывки, для него нужно несколько тысяч кадров.
6. **Считай в миллисекундах.** С 30 до 36 FPS — это 5,6 мс выигрыша, со 100 до 120 — всего 1,7 мс, хотя рост в процентах одинаковый.
7. **Считай разницу внутри пары.** (после − до) / до. Итог строки — медиана шести разниц.
8. **Решай по правилу.** Разница настоящая, если она больше шума и все 6 пар сдвинулись в одну сторону. Случайно так бывает в 1 случае из 32.
9. **Порог — до замера.** Пороги утверждены до начала работ. Менять их, увидев результат, нельзя.

Пример с условными числами. Тик сервера, p95: до 12,1 · 12,4 · 11,9 · 12,6 · 12,2 · 12,3 мс, после 9,0 · 9,3 · 8,8 · 9,5 · 9,1 · 9,2 мс. Медиана разниц −25,3 %, шум 3 %, все 6 пар в одну сторону. Вывод: лучше.

### Выводы
| Вывод | Когда | Что делать |
|---|---|---|
| Лучше | больше шума, все пары в одну сторону, в нужную | Записать выигрыш. Проверить, что поведение совпадает. |
| Без изменений | меньше шума или пары расходятся | Так и писать. Не называть это выигрышем или потерей. |
| Хуже | больше шума, все пары в одну сторону, в плохую | В пределах порога — записать. За порогом — разобрать до переключения. |
| Нельзя сравнить | разные условия, поведение не совпало или шум больше порога | Исправить условия и повторить. Вывод не делать. |

### Как читать результат
| Что видно | Что это значит | Что делать |
|---|---|---|
| Тик сервера быстрее, кадр клиента прежний | Клиента держит не симуляция, а рендер или вид. | Смотреть К1 по частям: главный поток, рендер, видеокарта. |
| При 0 мс всё хорошо, при 150 мс кадр длиннее | Клиент пересчитывает много тиков. | Проверить, что предсказываются только свой игрок и его снаряды. Затем настройки физики и пачки тиков из шага 12. |
| Медиана лучше, p99 хуже | Обычный кадр ускорился, но появились рывки. | Искать массовое создание сущностей, сборку этажа, мусор. |
| Путь тела расходится с первого же участка | Другие настройки тела: размер, ступень, прилипание, ускорение. | Настраивать `CharacterTuning` на ровном полу, потом ступени, потом склоны. |
| Путь расходится только у стен и в дверях | Другая форма коллайдера или слой. | Сравнить коллайдеры и `CollisionLayers`, а не скорость. |
| Урон расходится при эталонных положениях | Ошибка в правилах, а не в физике. | Искать первую разную строку: дальше ошибки идут следом. |
| Урон совпадает на эталоне, но не в живой игре | Разницу даёт движение или задержка. | Вернуться к П1 и С1. |
| Доля попаданий падает с ростом задержки | Откат выключен, берётся не тот тик или короткая история. | Проверить `NetCodePhysicsConfig` и задержку команды. |
| Клиент показывает попадание, сервер не засчитывает | Живой игрок отбил удар — это правило защиты, а не ошибка. В остальных случаях берётся не тот тик или короткая история. | Вычесть отбитые удары. Для остальных проверить `GuardHistory[]` и глубину истории. |
| Трафик вырос | Реплицируются лишние поля или чужой этаж, мало сжатия. | Смотреть С5, затем `FloorRelevancySystem` и точность полей. |
| Память растёт от рейда к рейду | Мир не уничтожен, вид не вернулся в пул, Blob не освобождён. | Снять Memory Profiler после 2-го и 10-го рейда и сравнить. |
| Компиляция стала дольше | Генераторы кода и Burst. Или правка по-прежнему задевает много сборок. | Сначала сверить с замером шага 2, затем проверить границы сборок. |
| Скорость не изменилась | Нормально для первого переключения: Burst и фоновые задачи в своём коде включаются на шаге 12. | Решать по поведению, отклику и строкам Т1–Т5. |

### Частые ошибки
- Мерить в Editor. Там другие накладные расходы и проверки безопасности.
- Сравнивать Development с Release или Mono с IL2CPP.
- Оставить VSync: кадр прилипнет к частоте монитора.
- Снимать итоговые числа с включённым Deep Profile.
- Делать вывод по одному прогону.
- Сравнивать рейды с разным числом мобов.
- Сравнивать показания профайлера NGO с профайлером Netcode напрямую.
- Менять пороги после замера.

### Инструменты
- [Profiler и Memory Profiler](https://docs.unity3d.com/6000.2/Documentation/Manual/Profiler.html) — Поиск причины. Memory Profiler 1.1.8 в проекте уже стоит.
- [Profile Analyzer](https://docs.unity3d.com/Packages/com.unity.performance.profile-analyzer@1.2/manual/compare-view.html) — Сравнивает две записи Profiler рядом. Нужно поставить.
- [ProfilerRecorder](https://docs.unity3d.com/6000.2/Documentation/ScriptReference/Unity.Profiling.ProfilerRecorder.html) — Пишет счётчики в файл прямо из игры, работает и в Release.
- [FrameTimingManager](https://docs.unity3d.com/6000.2/Documentation/Manual/frame-timing-manager.html) — Время процессора и видеокарты по кадрам.
- [Netcode Profiler](https://docs.unity3d.com/Packages/com.unity.netcode@1.10/manual/testing/network-profiler.html) — Снимки, трафик, ошибки прогноза. Включается символом `NETCODE_PROFILER_ENABLED`.
- [PlayMode Tool](https://docs.unity3d.com/Packages/com.unity.netcode@1.10/manual/testing/playmode-tool.html) — Задержка, потери и лёгкие клиенты в Editor.

### Формат записи
Одна строка CSV на прогон:
```
metric,scene,version,commit,run,rtt_ms,loss_pct,bots,mobs,median,p95,p99,unit,note
```
