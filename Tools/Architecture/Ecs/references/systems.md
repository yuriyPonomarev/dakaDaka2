# Системы и порядок тика

Реестр всех систем. Его читает `scripts/check_ecs.py`, поэтому новая система появляется здесь в том же изменении, что и в коде.

- Это список того, что **должно** быть, а не того, что уже написано. Есть ли система в коде и где, покажет `check_ecs.py --find <слово>`.
- Строки внутри группы стоят в порядке выполнения. Новую систему ставь туда, где её входные данные уже готовы, а результат ещё никто не прочитал.
- «Тип в коде» — имя класса группы для `[UpdateInGroup]`. Прочерк значит, что для группы ещё нет типа. Создать его в `Emberdelve.Components` и вписать сюда имя - обычная работа, спрашивать не нужно. Вопрос человеку нужен для группы, которой в этом файле нет, и для перестановки групп. Если типов несколько, перечисли через запятую: например, подгруппы, которые задают порядок между системами разных сборок.
- Группы 4–6 выполняются на клиенте и на сервере и пересчитываются при прогнозе. Группы 3 и 7–10 — только на сервере.
- Место группы в мире задаёт `[WorldSystemFilter]` на самой группе, вместе с `childDefaultFlags`. Тогда система наследует его и не проверяет роль сама.

## 0. Запуск и завершение мира

Где: вне тика.
Тип в коде: —

| Система | Сборка | Что делает |
|---|---|---|
| `GameBootstrap` | Emberdelve.App | создаёт миры сервера и клиента |
| `WorldSetupSystem` | Emberdelve.App | ставит singleton с настройками и каталогами |
| `RaidTeardownSystem` | Emberdelve.App | передаёт итог профилю и закрывает миры |

## 1. Сбор ввода

Где: клиент · GhostInput.
Тип в коде: —
Работает в `GhostInputSystemGroup`.

| Система | Сборка | Что делает |
|---|---|---|
| `GatherPlayerInputSystem` | Emberdelve.App | читает Input System и заполняет команду тика |
| `UiFocusSystem` | Emberdelve.App | закрывает ввод, пока открыт экран |

## 2. Приём и проверка

Где: сервер: команды · клиент: снимок.
Тип в коде: —

| Система | Сборка | Что делает |
|---|---|---|
| `ProbeJoinSystem` | Emberdelve.Net | только пробная сцена, обмен готовностью после загрузки маркера |
| `FloorCatalogBaker` | Emberdelve.Authoring | запекает каталоги этажей и шаблоны локальных комнат |
| `ConnectApprovalSystem` | Emberdelve.Net | проверяет версию и данные игрока |
| `PlayerJoinSystem` | Emberdelve.Net | связывает соединение с персонажем |
| `DisconnectSystem` | Emberdelve.Net | обрабатывает обрыв связи |
| `RpcReceiveSystem` | Emberdelve.Net | превращает запрос клиента в компонент |
| `EquippedProfileSystem` | Emberdelve.Simulation.Combat | на клиенте привязывает локальный профиль к оружию из снимка перед предсказанием |
| `CommandSanitizeSystem` | Emberdelve.Net | обрезает команду до допустимых значений |
| `IntentGateSystem` | Emberdelve.Net | проверяет повторы и частоту, формирует очередь команд |
| `InventoryReplySystem` | Emberdelve.Net | сохраняет адресные ответы в клиентском буфере |
| `FloorPlanReceiveSystem` | Emberdelve.Net | собирает план этажа из сообщения |
| `GhostUpdateSystem` | пакет Unity | применяет снимок на клиенте |

## 3. Решения ИИ

Где: сервер.
Тип в коде: —

| Система | Сборка | Что делает |
|---|---|---|
| `PerceptionSystem` | Emberdelve.Simulation.World | выбирает цели по зрению и слуху |
| `AttackChoiceSystem` | Emberdelve.Simulation.World | выбирает вариант удара по дистанции, фиксирует направление после выбора, отменяет замах при потере цели, выпускает стрелу или огненный шар с учётом потолка |
| `BrainSystem` | Emberdelve.Simulation.World | управляет пробуждением, погоней и отступлением, передаёт тревогу по залу |
| `PathfindSystem` | Emberdelve.Simulation.World | строит путь по сетке для живых персонажей и учитывает временно занятую клетку конкретного бота |
| `SteeringSystem` | Emberdelve.Simulation.World | ведёт моба по пути и применяет перемещение из кривой выпада с ограничением у цели |
| `BotPlanSystem` | Emberdelve.Simulation.World | для соперников выбирает видимого игрока, вход в зону с прогнозом на 10 с, доступный портал, предмет на земле или патруль. Спутник отряда выбирает моба или сундук |
| `BotCommandSystem` | Emberdelve.Simulation.World | проверяет ширину пути и связи клеток, отслеживает смещение при ходьбе и запрашивает обход. Выбирает одного бота для прохода по центру двери и отводит встречного в сторону. Сглаживает поворот, учитывает замах, управляет стрельбой и взаимодействием |

## 4. Движение

Где: клиент и сервер.
Тип в коде: —
`StatRecalcSystem`, `MoveParamsSystem`, `ColliderStateSystem`, мир столкновений и `CharacterMoveSystem` стоят в `PredictedFixedStepSimulationSystemGroup` и считают только целые тики. `LookSystem` — после неё, каждый кадр.

| Система | Сборка | Что делает |
|---|---|---|
| `StatRecalcSystem` | Emberdelve.Simulation.Player | складывает класс, вещи, аффиксы и эффекты |
| `MoveParamsSystem` | Emberdelve.Simulation.Player | считает пределы скорости с учётом замедлений |
| `ColliderStateSystem` | Emberdelve.Simulation.World | ставит дверям и бочкам форму столкновения по их состоянию |
| `PhysicsSystemGroup` | пакет Unity | строит мир столкновений для запросов и персонажей |
| `CharacterMoveSystem` | Emberdelve.Simulation.Player | двигает тело через KinematicCharacterUtilities |
| `LookSystem` | Emberdelve.Simulation.Player | применяет поворот взгляда |

## 5. Действия

Где: клиент и сервер.
Тип в коде: —
Прогноз. Запрос берёт сущности с `Simulate`, разовое действие — только при `IsFirstTimeFullyPredictingTick`.

| Система | Сборка | Что делает |
|---|---|---|
| `InteractionTargetSystem` | Emberdelve.Simulation.Player | ищет предмет под взглядом лучом по слою Interact |
| `ActionIntentSystem` | Emberdelve.Simulation.Combat | переводит кнопки в намерение |
| `ActionGateSystem` | Emberdelve.Simulation.Combat | снимает намерение, если действие запрещено |
| `WeaponActionSystem` | Emberdelve.Simulation.Combat | ведёт замах, удар, возврат и цепочку |
| `RangedActionSystem` | Emberdelve.Simulation.Combat | ведёт натяжение и выстрел |
| `ReloadSystem` | Emberdelve.Simulation.Combat | перезаряжает и расходует стрелы |
| `GuardSystem` | Emberdelve.Simulation.Combat | поднимает и опускает защиту |
| `SkillCastSystem` | Emberdelve.Simulation.Combat | проверяет условие и ведёт фазы умения |
| `SkillEffectSystem` | Emberdelve.Simulation.Combat | раздаёт эффекты умения по буферам |
| `DashSystem` | Emberdelve.Simulation.Combat | выполняет рывок |
| `ConsumableSystem` | Emberdelve.Simulation.Player | ведёт применение зелья и лечение |

## 6. Попадания

Где: клиент и сервер.
Тип в коде: —
Прогноз, правила те же, что в группе 5. `HitResolveSystem` засчитывает защиту по смешанному правилу, см. `network.md`.

| Система | Сборка | Что делает |
|---|---|---|
| `ProjectileSpawnSystem` | Emberdelve.Simulation.Combat | записывает залп в буфер стрелка для прогноза |
| `MeleeSweepSystem` | Emberdelve.Simulation.Combat | проверяет траекторию клинка игрока и моба по частям тела, учитывает оба кинжала вдовы и останавливает удар у стены |
| `ProjectileMoveSystem` | Emberdelve.Simulation.Combat | проверяет полёт, попадание и урон в радиусе взрыва с учётом стен |
| `HitResolveSystem` | Emberdelve.Simulation.Combat | выбирает цель и зону с учётом защиты |
| `RiposteSystem` | Emberdelve.Simulation.Combat | открывает окно ответного удара |
| `ProjectileEndSystem` | Emberdelve.Simulation.Combat | удаляет закончившие полёт стрелы вместе с историей целей |

## 7. Урон и смерть

Где: сервер.
Тип в коде: —
Здоровье меняет только `DamageApplySystem`, лечение идёт тем же путём.

| Система | Сборка | Что делает |
|---|---|---|
| `StatusTickSystem` | Emberdelve.Simulation.Combat | ведёт сроки эффектов |
| `VitalsRegenSystem` | Emberdelve.Simulation.Player | восстанавливает ману и просит лечение |
| `DamageApplySystem` | Emberdelve.Simulation.Combat | единственная меняет здоровье |
| `BreakableSystem` | Emberdelve.Simulation.World | ломает бочки и другие предметы |
| `HitReactionSystem` | Emberdelve.Simulation.Combat | включает оглушение и отбрасывание |
| `DeathSystem` | Emberdelve.Simulation.Combat | отмечает смерть и сообщает о ней |

## 8. Взаимодействие

Где: сервер.
Тип в коде: —

| Система | Сборка | Что делает |
|---|---|---|
| `InteractionHoldSystem` | Emberdelve.Simulation.Player | считает удержание кнопки |
| `DoorSystem` | Emberdelve.Simulation.World | игрок открывает и закрывает дверь, повторная команда бота оставляет её открытой |
| `ChestOpenSystem` | Emberdelve.Simulation.Items | открывает сундук после удержания |
| `WorldLightSystem` | Emberdelve.Simulation.World | зажигает и гасит источники |
| `FloorChangesSystem` | Emberdelve.Simulation.World | собирает маски состояний объектов этажа для владельца |

## 9. Предметы

Где: сервер.
Тип в коде: —

| Система | Сборка | Что делает |
|---|---|---|
| `NearbyLootSystem` | Emberdelve.Simulation.Items | передаёт игрокам координаты контейнеров и модель открыто лежащего предмета без содержимого сундуков и тел |
| `ChestViewSystem` | Emberdelve.View | отображает сундук по публичному состоянию |
| `LootRollSystem` | Emberdelve.Simulation.Items | бросает добычу по таблице и seed |
| `ItemIdentitySystem` | Emberdelve.Simulation.Items | создаёт подборы стрел и болтов из очереди сервера и выдаёт номера экземпляров |
| `PickupSystem` | Emberdelve.Simulation.Items | превращает подбор в запрос к контейнеру |
| `InventoryCommandSystem` | Emberdelve.Simulation.Items | сохраняет заряд оружия по UID перед переносом предметов по очереди. Получение предмета ботом проходит через общие проверки доступа, версий и места |
| `LootSearchSystem` | Emberdelve.Simulation.Items | после переноса публикует оставшиеся предметы и открывает вещи по мере обыска |
| `EquipSystem` | Emberdelve.Simulation.Items | обновляет слоты и вклад вещей. По активному набору выбирает профиль оружия, щит и боеприпасы, сбрасывает боевое действие при замене оружия |
| `BeltSystem` | Emberdelve.Simulation.Items | переключает пояс и активное оружие |
| `DropSystem` | Emberdelve.Simulation.Items | превращает списанную стопку и её свойства в контейнер на полу после обработки команд |
| `CorpseSpawnSystem` | Emberdelve.Simulation.Items | переносит вещи погибшего в новую сущность |

## 10. Рейд

Где: сервер.
Тип в коде: —

| Система | Сборка | Что делает |
|---|---|---|
| `RaidSnapshotSystem` | Emberdelve.Simulation.Raid | выдаёт владельцу сводку без серверных ссылок на участников |
| `RaidClockSystem` | Emberdelve.Simulation.Raid | ведёт часы и расписание |
| `RaidPhaseSystem` | Emberdelve.Simulation.Raid | переключает фазу матча |
| `ZoneSystem` | Emberdelve.Simulation.Raid | сужает зону и наносит урон снаружи |
| `FloorFlowSystem` | Emberdelve.Simulation.Raid | открывает и закрывает этажи |
| `DescentSystem` | Emberdelve.Simulation.Raid | открывает порталы и считает удержание команды. Прошедшему сопернику резервирует место и вещи на следующем этаже либо оформляет эвакуацию |
| `FloorTransitSystem` | Emberdelve.Simulation.Raid | переводит отряд на следующий этаж |
| `ExtractionSystem` | Emberdelve.Simulation.Raid | проверяет выход из рейда |
| `RosterSystem` | Emberdelve.Simulation.Raid | ведёт список участников |
| `PopulationSystem` | Emberdelve.Simulation.Raid | задаёт число мобов и ботов, в одиночном рейде заполняет свободные места до лимита RoyaleRoster |
| `RaidResultSystem` | Emberdelve.Simulation.Raid | собирает итог |
| `DevSpawnSystem` | Emberdelve.Simulation.Raid | создаёт сущности по команде разработчика |

## 11. Создание и удаление

Где: EntityCommandBuffer.
Тип в коде: —
Состав сущностей меняется здесь, через `EndSimulationEntityCommandBufferSystem`.

| Система | Сборка | Что делает |
|---|---|---|
| `FloorPlanSystem` | Emberdelve.Simulation.World | рассчитывает план из seed |
| `FloorBuildSystem` | Emberdelve.Simulation.World | при смене этажа удаляет старые комнаты, объекты и добычу, создаёт комнаты, двери и столкновения нового этажа |
| `NavGridBuildSystem` | Emberdelve.Simulation.World | склеивает сетку этажа из комнат |
| `FloorPopulateSystem` | Emberdelve.Simulation.World | выбирает посты, размещает сундуки и соперников, восстанавливает участников спуска на их местах, выдаёт экипировку новым ботам |
| `FloorReadySystem` | Emberdelve.Simulation.World | после сборки закрывает рукопожатие, сообщая версию, класс и контрольное значение этажа |
| `EnemySpawnSystem` | Emberdelve.Simulation.World | задаёт профиль боя, здоровье, состояние и внешний вид моба при создании |
| `PlayerSpawnSystem` | Emberdelve.Simulation.Player | создаёт игрока из префаба |
| `ItemSpawnSystem` | Emberdelve.Simulation.Items | создаёт вещь на полу или сундук из префаба |
| `LoadoutApplySystem` | Emberdelve.Simulation.Player | раскладывает снаряжение и умения |
| `RoomVisibilitySystem` | Emberdelve.Simulation.World | отмечает видимые комнаты |
| `EndSimulationEntityCommandBufferSystem` | пакет Unity | применяет отложенные создания и удаления |

## 12. Снимок

Где: сервер · GhostSend.
Тип в коде: —

| Система | Сборка | Что делает |
|---|---|---|
| `FloorRelevancySystem` | Emberdelve.Net | оставляет клиенту сущности его этажа |
| `FloorPlanSendSystem` | Emberdelve.Net | отправляет план и ждёт подтверждения |
| `CueTrimSystem` | Emberdelve.Net | удаляет реакции старше секунды |
| `GhostSendSystem` | пакет Unity | рассылает изменения состояния |

## 13. Реакции

Где: клиент.
Тип в коде: —

| Система | Сборка | Что делает |
|---|---|---|
| `CueCollectSystem` | Emberdelve.Net | отбирает новые реакции по типу, тику и источнику |

## 14. Картинка и звук

Где: клиент · PresentationSystemGroup.
Тип в коде: —
Только чтение симуляции. Здесь можно `SystemBase` и ссылки на GameObject.

| Система | Сборка | Что делает |
|---|---|---|
| `ViewSpawnSystem` | Emberdelve.View | создаёт GameObject для сущности |
| `ViewTransformSystem` | Emberdelve.View | сглаживает позицию владельца и скрывает дальние тела вне поля зрения и за стенами с учётом видимости комнат и теней |
| `ViewDespawnSystem` | Emberdelve.View | освобождает модели снарядов и возвращает вид в пул |
| `HudBindSystem` | Emberdelve.UI | передаёт показатели локального игрока, пояса и рейда в общий HUD через `IRaidHud`, отправляет запросы инвентаря |
| `CameraFollowSystem` | Emberdelve.View | привязывает камеру к высоте глаз. В сетевой комнате камера за плечом |
| `PoseInputSystem` | Emberdelve.View | готовит вход для позы |
| `WeaponViewSystem` | Emberdelve.View | меняет модель и хват, показывает летящие снаряды независимо от видимости стрелка |
| `EnemyViewSystem` | Emberdelve.View | передаёт скорость, вариант и фазы атаки, параметры предупреждения, пробуждение и смерть контроллеру модели |
| `CombatFxSystem` | Emberdelve.View | проигрывает вспышки и искры |
| `LightBudgetSystem` | Emberdelve.View | выбирает источники в видимых комнатах по расстоянию и радиусу света, ограничивает число теней |
| `RoomViewSystem` | Emberdelve.View | готовит комнаты склепа по одной, начиная с видимых, передаёт проёмы и освещение в `CryptRoomSight` через `IRaidEffectsView` |
| `FootstepSystem` | Emberdelve.Audio | запускает шаги, прыжок и приземление по состоянию движения |
| `CombatAudioSystem` | Emberdelve.Audio | озвучивает удары, блоки, умения |
| `OwnerActionAudioSystem` | Emberdelve.Audio | озвучивает действия своего игрока |
| `EnemyAudioSystem` | Emberdelve.Audio | ведёт длинные звуки мобов |
| `WorldPropAudioSystem` | Emberdelve.Audio | маршрутизирует звуки окружения из очереди |
| `RaidSoundSystem` | Emberdelve.Audio | озвучивает изменения дверей, бочек, сундука, раскрытие добычи и ответы сервера на перенос |
| `RaidGateViewSystem` | Emberdelve.View | рисует доступные порталы, выход и границу зоны |
| `MusicMixSystem` | Emberdelve.Audio | смешивает фон и боевую музыку |
| `AudioPlaySystem` | Emberdelve.Audio | выбирает клип, громкость и источник |
| `AttachedAudioSystem` | Emberdelve.Audio | ведёт источник за сущностью |

## —. Запекание

Где: редактор.
Тип в коде: —

| Система | Сборка | Что делает |
|---|---|---|
| `WeaponBaker` | Emberdelve.Authoring | запекает оружие |
| `ItemCatalogBaker` | Emberdelve.Authoring | запекает предметы и аффиксы |
| `SkillBaker` | Emberdelve.Authoring | запекает умения |
| `EnemyBaker` | Emberdelve.Authoring | запекает мобов |
| `ModuleBaker` | Emberdelve.Authoring | запекает комнаты и их сетку |
| `LootTableBaker` | Emberdelve.Authoring | запекает таблицы добычи |
