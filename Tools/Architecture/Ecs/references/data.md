# Данные и их хозяева

Реестр всех типов данных. Его читает `scripts/check_ecs.py`, поэтому новый тип появляется здесь в том же изменении, что и в коде. Файл длинный: ищи по имени типа или по слову из описания, целиком он не нужен. Здесь то, что **должно** быть: есть ли тип в коде, покажет `check_ecs.py --find <слово>`.

**Кто меняет** — единственный хозяин. Если перечислены несколько систем, их список закрыт: они делят тип по смыслу (например, клиент и сервер), и новую туда добавляет только человек. Начальное значение, которое ставит Baker или система создания, вторым хозяином не считается.

**Входящий** — исключение: в столбце стоят отправители, их по замыслу много. Новый отправитель дописывает себя сам. Кто разбирает и очищает буфер, сказано в последнем столбце.

**Виды**

| Вид | Что это | В коде |
|---|---|---|
| Компонент | состояние сущности | `IComponentData` |
| Буфер | список у сущности, в таблице имя с `[]` | `IBufferElementData` |
| Входящий | запрос чужой механике, живёт до разбора | буфер или компонент |
| Флаг | редкое состояние, включается без смены архетипа | `IEnableableComponent` |
| Метка | признак без полей | `IComponentData` |
| Singleton | одна сущность на мир | `IComponentData` |
| Blob | неизменяемые данные контента | `BlobAssetReference` |
| Команда | ввод игрока за тик | `IInputComponentData` |
| RPC | разовый запрос или ответ по сети | `IRpcCommand` |
| Реакция | запись для картинки и звука | буфер с номером тика |

**По сети** — «да»: тип уходит клиентам или серверу; «—»: живёт только у себя. Лишняя реплика — это трафик и подсказка нечестному клиенту, поэтому по умолчанию «—».

| Тип | Вид | По сети | Кто меняет | Что хранит |
|---|---|---|---|---|
| `RoomLoadout[]` | Буфер | — | Baker | разрешённые префабы комплектов для проверки класса и создания игрока в сетевой комнате |
| `SliceRoom` | Singleton | — | Baker | префабы игроков и моба отдельного сетевого среза |
| `ObserverClient` | Метка | — | SliceLauncher | второй локальный клиент без повторного вывода звука и картинки |
| `SliceControl` | Компонент | — | `GatherPlayerInputSystem`, `UiFocusSystem` | локальный ввод и управление стендом до построения команды |
| `MovementStats` | Компонент | — | `StatRecalcSystem` | скорости класса с поправками от ловкости и вещей |
| `Steering` | Компонент | — | `SteeringSystem` | направление, скорость и цель, сквозь которую разрешён пролёт при вращении вдовы |
| `FootstepPhase` | Компонент | — | `FootstepSystem` | дистанция между слышимыми шагами, последние значения таймеров прыжка и приземления у клиента |
| `DoorShape` | Компонент | — | Baker | исходная форма и состояние двери среза |
| `SliceMetrics` | Singleton | — | `WeaponActionSystem`, `MeleeSweepSystem`, `HitResolveSystem`, `DamageApplySystem`, `IntentGateSystem`, `DeathSystem`, `SkillCastSystem`, `ProjectileSpawnSystem` | отдельные счётчики действий, контактов, урона и отказов, симуляция их не читает |
| `PlayerCommand` | Команда | да | `GatherPlayerInputSystem`, `BotCommandSystem`, `CommandSanitizeSystem` | движение, взгляд, нажатие, удержание и отпускание атаки, удержание защиты, смена рук и оружия, две кнопки умений, перезарядка |
| `InputLocked` | Флаг | — | `UiFocusSystem` | ввод закрыт открытым экраном |
| `LookAngles` | Компонент | да | `LookSystem` | поворот и наклон взгляда |
| `MoveState` | Компонент | да | `CharacterMoveSystem` | стойка, скорость разгона, фактическая горизонтальная скорость после столкновений и опора |
| `KinematicCharacterBody` | Компонент | да | `CharacterMoveSystem` | скорость и опора, компонент пакета Character Controller |
| `KinematicCharacterProperties` | Компонент | — | Baker, `CharacterMoveSystem` | параметры тела задаёт Baker. KinematicCharacterDataAccess требует RefRW, процессор читает свойства |
| `CharacterTuning` | Компонент | — | Baker | высота ступени, предельный уклон, прилипание к земле |
| `PhysicsCollider` | Компонент | — | Baker, `ColliderStateSystem`, `MoveParamsSystem`, `CharacterMoveSystem` | запечённая форма. Мир переключает дверь, движение выбирает капсулу стойки до сборки физики. Процессор KCC получает RefRW по контракту пакета и читает форму |
| `CollisionLayers` | Перечисление | — | задаётся в коде | слои World, Body, Hitbox, Interact, Projectile и кто с кем сталкивается |
| `PhysicsStep` | Singleton | — | Baker | настройки физического мира, шаг динамики выключен |
| `NetCodePhysicsConfig` | Singleton | — | Baker | когда физика идёт в прогнозе и сколько тиков хранить для отката |
| `PhysicsWorldHistorySingleton` | Singleton | — | Netcode | мир столкновений за последние тики |
| `MoveParams` | Компонент | — | `MoveParamsSystem` | итоговые пределы движения |
| `StatBlock` | Компонент | да | `StatRecalcSystem` | готовые характеристики, прибавки к скоростям и доля штрафа экипировки |
| `StatModifier[]` | Входящий | — | `LoadoutApplySystem`, `EquipSystem`, `StatusTickSystem`, `SkillEffectSystem` | вклад вещей, эффектов и умений; разбирает `StatRecalcSystem` |
| `StatsDirty` | Входящий | — | `LoadoutApplySystem`, `EquipSystem`, `StatusTickSystem` | характеристики нужно пересчитать; разбирает `StatRecalcSystem` |
| `Health` | Компонент | да | `DamageApplySystem` | здоровье, предел и тик последнего урона |
| `Mana` | Компонент | да | `VitalsRegenSystem` | мана и предел |
| `SpendMana[]` | Входящий | — | `SkillCastSystem` | запрос на расход маны; разбирает `VitalsRegenSystem` |
| `Dead` | Флаг | да | `ActorBaker`, `DeathSystem` | при запекании выключен. Во время игры только DeathSystem отмечает смерть |
| `ClassRef` | Компонент | да | `PlayerSpawnSystem` | ссылка на Blob класса |
| `InteractionTarget` | Компонент | — | `InteractionTargetSystem` | на что смотрит игрок |
| `Interactable` | Компонент | — | Baker | тип и радиус действия |
| `HoldProgress` | Компонент | да | `InteractionHoldSystem` | удержание кнопки игроком |
| `InteractionDone[]` | Входящий | — | `InteractionHoldSystem` | завершённое действие с целью; разбирает система самой цели: `DoorSystem`, `ChestOpenSystem`, `WorldLightSystem`, `PickupSystem` |
| `ConsumableUse` | Компонент | да | `ConsumableSystem` | номер стопки и остаток применения только для владельца |
| `UtilityAppearance` | Компонент | да | `ConsumableSystem` | видимый предмет, начало и длительность применения, возможность прерывания |
| `HealOverTime[]` | Буфер | — | `ConsumableSystem` | остаток лечения и время действия для каждого выпитого зелья |
| `MoveImpulse[]` | Входящий | да | `DashSystem`, `HitReactionSystem` | рывок и отбрасывание; разбирает `CharacterMoveSystem` |
| `ActionIntent[]` | Входящий | — | `ActionIntentSystem`, `ActionGateSystem`, `BrainSystem`, `SkillCastSystem` | запросы натяжения для выбранного умения, оружия, защиты и умений, в том числе удержание для следующего удара в группе 5 |
| `WeaponRef` | Компонент | — | `EquipSystem` | ссылка на Blob оружия |
| `CombatKitRef` | Компонент | — | Baker, `EnemySpawnSystem`, `EquippedProfileSystem`, `WeaponActionSystem`, `LoadoutApplySystem`, `EquipSystem` | локальный профиль класса и оружия. При смене оружия и откате предсказания выбирается из доступных профилей |
| `EquippableKit[]` | Буфер | — | `ActorBaker` | локальные профили оружия и кулаков для данного класса. Сервер и клиент выбирают запись по идентификатору оружия |
| `CombatProfile` | Blob | — | Baker | параметры и траектории оружия, геометрия защиты, урон, кривые выпадов и скорости при каждом значении ловкости |
| `StrikeStop[]` | Входящий | да | `MeleeSweepSystem` | тик контакта со стеной для WeaponActionSystem |
| `MeleeContact[]` | Буфер | — | `MeleeSweepSystem`, `WeaponActionSystem` | окно выбора зоны для каждой цели. Только сервер и первый полный прогноз, без дублей при повторном расчёте |
| `FireRequest[]` | Входящий | — | `SkillEffectSystem`, `RangedActionSystem` | число стрел и заряд для ProjectileSpawnSystem |
| `ParryEvent[]` | Входящий | — | `HitResolveSystem` | успешное парирование для RiposteSystem |
| `ReactionRequest[]` | Входящий | — | `HitResolveSystem` | тип реакции и импульс для HitReactionSystem |
| `CombatLedger[]` | Буфер | — | `DamageApplySystem` | журнал тика, цели, зоны, урона и блока только при наличии тестового буфера |
| `WeaponState` | Компонент | да | `WeaponActionSystem`, `LoadoutApplySystem`, `EquipSystem`, `HitResolveSystem` | подтверждение попадания, оружие, наличие щита, фаза и тик начала, номер удара, столкновение со стеной |
| `SwingWindow` | Компонент | — | `WeaponActionSystem`, `EquipSystem` | локальный номер замаха, уже открывшего окно контактов клиента, включая начало из сетевого снимка |
| `ComboState` | Компонент | да | `WeaponActionSystem`, `EquipSystem` | номер удара в цепочке и окно продолжения |
| `DrawState` | Компонент | да | `RangedActionSystem`, `EquipSystem` | сила натяжения |
| `AmmoState` | Компонент | да | `RangedActionSystem`, `ReloadSystem`, `EquipSystem` | заряжено и осталось |
| `ProjectileState[]` | Буфер | да | `AttackChoiceSystem`, `ProjectileSpawnSystem`, `ProjectileMoveSystem`, `HitResolveSystem`, `ProjectileEndSystem` | владелец буфера и есть стрелок. Ключ стрелы состоит из тика выпуска и номера в залпе |
| `DamagePayload` | Поля контакта | — | `ProjectileMoveSystem`, `MeleeSweepSystem` | урон, сила и замедление |
| `ProjectileHit[]` | Буфер | да | `ProjectileMoveSystem`, `ProjectileEndSystem` | ранее задетые цели до удаления стрелы |
| `GuardState` | Компонент | да | `GuardSystem`, `EquipSystem` | момент подъёма, взгляд, тип защиты |
| `GuardHistory[]` | Буфер | — | `GuardSystem` | защита за последние тики, нужна, когда бьют моба или бота |
| `GuardShapeRef` | Компонент | — | `EquipSystem` | форма защиты для этого оружия |
| `RiposteWindow` | Компонент | да | `RiposteSystem` | до какого тика доступен ответный удар |
| `HitVolume[]` | Буфер | — | Baker | объёмы тела и их зоны |
| `HitCandidate[]` | Буфер | — | `MeleeSweepSystem`, `ProjectileMoveSystem` | пересечения за тик до выбора цели |
| `DamageEvent[]` | Входящий | — | `HitResolveSystem`, `StatusTickSystem`, `ZoneSystem`, `DoorSystem`, `SkillEffectSystem`, `ConsumableSystem`, `VitalsRegenSystem`, `StatRecalcSystem` | источник, тип, сила, зона; лечение идёт тем же путём; разбирает `DamageApplySystem`, у бочек `BreakableSystem` |
| `StatusEffect[]` | Буфер | да | `StatusTickSystem` | вид, сила, срок |
| `ApplyStatus[]` | Входящий | — | `HitResolveSystem`, `SkillEffectSystem` | запрос наложить эффект; разбирает `StatusTickSystem` |
| `HitReaction` | Компонент | да | `HitReactionSystem`, `HitResolveSystem` | вид, сила, окончание, время и направление удара |
| `SkillSlot[]` | Буфер | да | `LoadoutApplySystem` | выбранные умения и пассивные навыки из каталога класса |
| `SkillCast` | Компонент | да | `SkillCastSystem` | текущее применение и фаза |
| `Cooldown[]` | Буфер | да | `SkillCastSystem` | когда умение снова доступно |
| `BakedSettings` | Компонент | — | `SettingsBaker` | ссылки до публикации в мире, движение, бой, рейд и звуки |
| `MovementBlob` | Blob | — | `SettingsBaker` | движение, бой, рейд и звуки |
| `CombatBlob` | Blob | — | `SettingsBaker` | движение, бой, рейд и звуки |
| `RaidBlob` | Blob | — | `SettingsBaker` | движение, бой, рейд и звуки |
| `CueSoundMapBlob` | Blob | — | `SettingsBaker` | движение, бой, рейд и звуки |
| `SoundCueBlob` | Blob | — | `SettingsBaker` | движение, бой, рейд и звуки |
| `CharacterClassBlob` | Blob | — | `SettingsBaker` | CharacterClassData |
| `AttributeCurveProfileBlob` | Blob | — | `SettingsBaker` | AttributeCurveProfile |
| `HitLocationTableBlob` | Blob | — | `SettingsBaker` | HitLocationTable |
| `StatusRuleBlob` | Blob | — | `SettingsBaker` | движение, бой, рейд и звуки |
| `CurvePointBlob` | Blob | — | `SettingsBaker` | CurvePoint |
| `AttributeBonusEntryBlob` | Blob | — | `SettingsBaker` | AttributeBonusEntry |
| `CombatFlowTuningBlob` | Blob | — | `SettingsBaker` | CombatFlowTuning |
| `BakedWeapon` | Компонент | — | `WeaponBaker` | ссылки до публикации в мире, оружие и траектории |
| `WeaponCatalogBlob` | Blob | — | `WeaponBaker` | оружие и траектории |
| `SwingPatternBlob` | Blob | — | `WeaponBaker` | SwingPatternData |
| `ContactPathBlob` | Blob | — | `WeaponBaker` | WeaponContactPath |
| `ComboStepBlob` | Blob | — | `WeaponBaker` | ComboStep |
| `SwingKeyBlob` | Blob | — | `WeaponBaker` | SwingKey |
| `ImpactZoneBlob` | Blob | — | `WeaponBaker` | ImpactZone |
| `ProjectileFalloffKeyBlob` | Blob | — | `WeaponBaker` | ProjectileFalloffKey |
| `TravelCurveBlob` | Blob | — | `WeaponBaker` | оружие и траектории |
| `TravelKeyBlob` | Blob | — | `WeaponBaker` | оружие и траектории |
| `WeaponCatalogRef` | Singleton | — | `WorldSetupSystem` | оружие и траектории |
| `BakedItemCatalog` | Компонент | — | `ItemCatalogBaker` | ссылки до публикации в мире, предметы, аффиксы и внешний вид |
| `ItemCatalogBlob` | Blob | — | `ItemCatalogBaker` | предметы, аффиксы и внешний вид |
| `AffixDefinitionBlob` | Blob | — | `ItemCatalogBaker` | AffixDefinition |
| `EquipmentRuleBlob` | Blob | — | `ItemCatalogBaker` | предметы, аффиксы и внешний вид |
| `AffixRouteBlob` | Blob | — | `ItemCatalogBaker` | предметы, аффиксы и внешний вид |
| `RarityRuleBlob` | Blob | — | `ItemCatalogBaker` | предметы, аффиксы и внешний вид |
| `ItemIndexBlob` | Blob | — | `ItemCatalogBaker` | ItemCatalog |
| `ItemVisualCatalogBlob` | Blob | — | `ItemCatalogBaker` | ItemVisualCatalog |
| `ItemVisualBlob` | Blob | — | `ItemCatalogBaker` | Entry |
| `WearPartBlob` | Blob | — | `ItemCatalogBaker` | WearPart |
| `WearSkinBlob` | Blob | — | `ItemCatalogBaker` | WearSkin |
| `WearClothBlob` | Blob | — | `ItemCatalogBaker` | WearCloth |
| `ClothCapsuleBlob` | Blob | — | `ItemCatalogBaker` | ClothCapsule |
| `StatModifierBlob` | Blob | — | `ItemCatalogBaker` | StatModifier |
| `BakedSkill` | Компонент | — | `SkillBaker` | ссылки до публикации в мире, умения и их наборы |
| `SkillCatalogBlob` | Blob | — | `SkillBaker` | умения и их наборы |
| `SkillPoolBlob` | Blob | — | `SkillBaker` | SkillPool |
| `SkillCatalogRef` | Singleton | — | `WorldSetupSystem` | умения и их наборы |
| `BakedEnemy` | Компонент | — | `EnemyBaker` | ссылки до публикации в мире, характеристики мобов |
| `EnemyCatalogBlob` | Blob | — | `EnemyBaker` | характеристики мобов |
| `EnemyCatalogRef` | Singleton | — | `WorldSetupSystem` | характеристики мобов |
| `BakedModule` | Компонент | — | `ModuleBaker` | ссылки до публикации в мире, комнаты и навигация |
| `ModuleCatalogBlob` | Blob | — | `ModuleBaker` | комнаты и навигация |
| `LayoutBlob` | Blob | — | `ModuleBaker` | DungeonLayoutData |
| `FloorBlob` | Blob | — | `ModuleBaker` | DungeonModuleCatalog |
| `MiniMapBlob` | Blob | — | `ModuleBaker` | MiniMapModuleData |
| `AnchorBlob` | Blob | — | `ModuleBaker` | комнаты и навигация |
| `RoomNavigationBlob` | Blob | — | `ModuleBaker` | комнаты и навигация |
| `LampBlob` | Blob | — | `ModuleBaker` | Lamp |
| `PoolBlob` | Blob | — | `ModuleBaker` | Pool |
| `ShaftBlob` | Blob | — | `ModuleBaker` | Shaft |
| `PostBlob` | Blob | — | `ModuleBaker` | Post |
| `RoomSpecBlob` | Blob | — | `ModuleBaker` | RoomSpec |
| `CorridorSpecBlob` | Blob | — | `ModuleBaker` | CorridorSpec |
| `LootSpawnSpecBlob` | Blob | — | `ModuleBaker` | LootSpawnSpec |
| `EnemySpawnSpecBlob` | Blob | — | `ModuleBaker` | EnemySpawnSpec |
| `TorchSpecBlob` | Blob | — | `ModuleBaker` | TorchSpec |
| `ChestSpawnSpecBlob` | Blob | — | `ModuleBaker` | ChestSpawnSpec |
| `BakedLootTable` | Компонент | — | `LootTableBaker` | ссылки до публикации в мире, параметры добычи и таблицы выпадения |
| `LootBlob` | Blob | — | `LootTableBaker` | параметры добычи и таблицы выпадения |
| `LootEntryBlob` | Blob | — | `LootTableBaker` | LootEntry |
| `RarityWeightBlob` | Blob | — | `LootTableBaker` | RarityWeight |
| `ItemCatalogRef` | Singleton | — | `WorldSetupSystem` | каталог предметов |
| `InventoryItem[]` | Буфер | да | `InventoryCommandSystem` | стопки, размеры и позиции в контейнере, содержимое сумки получает владелец. Заряд конкретного оружия хранит сервер |
| `ItemRecipes` | Компонент | — | Baker | таблицы и определения для комнаты |
| `ItemShapes` | Компонент | — | Baker | коллайдеры взаимодействия |
| `EntryLoadout` | Компонент | — | EcsLoadoutSnapshot, `InventoryCommandSystem`, `EquipSystem` | проверенный комплект соединения, выбранный набор, привязка заряда к экземпляру и запас по типу оружия |
| `LootRoom` | Компонент | — | `ItemSpawnSystem` | seed комнаты и номер контейнера |
| `PendingDrop` | Компонент | — | `InventoryCommandSystem` | позиция вещи, списанной из сумки вместе со свойствами. `DropSystem` оформляет контейнер до конца тика |
| `ItemPlacement` | Компонент | — | `DropSystem`, `CorpseSpawnSystem`, `ItemSpawnSystem`, `ProjectileEndSystem` | позиция ожидающего размещения контейнера |
| `CorpseCreated` | Метка | — | `CorpseSpawnSystem` | исключает повторное создание тела |
| `NearbyLoot[]` | Буфер | да | `NearbyLootSystem` | ближайшие цели и ключ модели предмета на земле, без содержимого контейнеров |
| `LootRoll` | Компонент | — | `ItemSpawnSystem`, `CorpseSpawnSystem` | однократное наполнение по таблице |
| `EquipmentRevision` | Компонент | — | `EquipSystem` | применённая версия экипировки и рук |
| `UseOrder[]` | Входящий | — | `InventoryCommandSystem` | применение проверенного предмета в ConsumableSystem |
| `UseDebit[]` | Входящий | — | `ConsumableSystem`, `ReloadSystem` | списание расходника или патронов по UID в InventoryCommandSystem |
| `InventoryVersion` | Компонент | да | `InventoryCommandSystem` | номер последнего изменения, у сумки передаётся только владельцу |
| `InventoryIntent[]` | Входящий | — | `IntentGateSystem` | проверенная очередь с отправителем и статусом, разбирает InventoryCommandSystem |
| `InventoryReply[]` | Буфер | — | `InventoryReplySystem` | последние адресные ответы на клиенте для экрана сумки |
| `BagDeparture[]` | Входящий | — | `DisconnectSystem`, `DescentSystem` | передача сумки при разрыве связи или эвакуации соперника |
| `RetainedBag` | Компонент | — | `InventoryCommandSystem` | серверное хранение сумки отключившегося участника или эвакуированного соперника |
| `ItemAffix[]` | Буфер | да | `InventoryCommandSystem` | номер вещи, свойство, значение |
| `ItemUid` | Singleton | — | `ItemIdentitySystem` | счётчик номеров вещей на сервере |
| `ContainerInfo` | Компонент | да | Baker, `ItemSpawnSystem` | вид и размер задаёт шаблон, сервер назначает номер при размещении |
| `RecoveredRound[]` | Входящий | — | `ProjectileEndSystem` | только сервер передаёт тип боеприпаса и место падения в ItemIdentitySystem до выделения UID |
| `SearchDiscovery[]` | Буфер | — | `LootSearchSystem` | открытые UID для каждого обыскивающего на этом сундуке или теле до конца этажа |
| `ContainerAccess` | Компонент | да | `LootSearchSystem` | доступ игрока к текущей цели, её номер, размеры и версия |
| `InventoryRequest` | RPC | да | `HudBindSystem`, `PickupSystem`, `IntentGateSystem` | номер, ожидаемые версии, действие, адрес контейнера, номера стопок и ячейка назначения |
| `InventoryResult` | RPC | да | `InventoryCommandSystem` | номер запроса, результат, версии сумки и внешнего контейнера |
| `LootGrant[]` | Входящий | — | `ActorBaker`, `LootRollSystem`, `CorpseSpawnSystem`, `ItemSpawnSystem`, `DevSpawnSystem`, `LoadoutApplySystem`, `ItemIdentitySystem` | вещи, которые нужно положить в контейнер; разбирает `InventoryCommandSystem` |
| `EquipmentSlotRef[]` | Буфер | да | `EquipSystem` | номер вещи в каждом слоте |
| `BeltSlot[]` | Буфер | да | `BeltSystem` | быстрые ячейки пояса |
| `ActiveWeapon` | Компонент | да | `BeltSystem` | оружие и щит обоих наборов, выбранный набор и ключи видимой брони в шести слотах без UID и содержимого сумки |
| `LootTableRef` | Компонент | — | `FloorPopulateSystem` | таблица добычи |
| `LootSeed` | Компонент | — | `FloorPopulateSystem` | число, от которого зависит бросок |
| `ChestState` | Компонент | да | `ChestOpenSystem` | закрыт, открыт |
| `RevealedAffix[]` | Буфер | да | `LootSearchSystem` | свойства только уже раскрытых предметов у владельца |
| `SearchProgress[]` | Буфер | да | `LootSearchSystem` | какие вещи уже раскрыты |
| `CorpseTag` | Метка | — | `CorpseSpawnSystem` | контейнер появился после смерти |
| `CorpseOwner` | Компонент | — | `CorpseSpawnSystem` | чьё это тело |
| `ModuleCatalogRef` | Singleton | — | `WorldSetupSystem` | каталог комнат |
| `FloorSeed` | Компонент | — | SliceLauncher | серверный выбор этажа, режима и seed |
| `FloorCatalog` | Компонент | — | `FloorCatalogBaker` | ссылка на описания этажей |
| `FloorDefinitions` | Blob | — | `FloorCatalogBaker` | порядок модулей, доступные стороны, размеры и точки появления мобов |
| `VesselTemplate[]` | Буфер | — | `FloorCatalogBaker` | формы и положение разбиваемых сосудов в модулях |
| `RoomTemplate[]` | Буфер | — | `FloorCatalogBaker` | локальные префабы комнат в порядке каталога |
| `RoomTerrain` | Компонент | — | Baker | поверхность модуля и общий составной коллайдер |
| `FloorShapes` | Компонент | — | Baker | формы объектов |
| `EnemyProfile[]` | Буфер | — | Baker | параметры поведения и ссылка на CombatProfile каждого вида из EnemyData |
| `EnemyPostCount` | Singleton | — | `FloorPopulateSystem` | сколько мобов нужно создать до запуска часов этажа |
| `FloorProp` | Компонент | — | `FloorBuildSystem`, `NavGridBuildSystem` | вид объекта, номер и комната |
| `PassageLever` | Компонент | — | `DoorSystem` | положение порога и состояние рычага тайного прохода. Открытие передаётся одним битом `FloorChanges.Doors` |
| `PassageBurn[]` | Буфер | — | `DoorSystem` | задержка между ожогами на пороге для каждого персонажа |
| `DoorLatch` | Компонент | — | `DoorSystem`, `BotCommandSystem` | открыта ли дверь, кто проходит, сторона входа и срок приоритета. Клиенту передаётся только состояние двери через `FloorChanges` |
| `PropHit[]` | Входящий | — | `MeleeSweepSystem`, `ProjectileMoveSystem` | урон от попадания по бочке, разбирает BreakableSystem |
| `PropState` | Компонент | — | `ColliderStateSystem` | применённое локально состояние объекта |
| `FloorChanges` | Компонент | да | `FloorChangesSystem` | битовые маски дверей, разбитых бочек и погашенных ламп для владельца |
| `FloorResident` | Компонент | да | `PlayerSpawnSystem`, `EnemySpawnSystem`, `FloorPopulateSystem` | этаж персонажа, фильтр перед отправкой |
| `EnemySpawn[]` | Входящий | — | `FloorPopulateSystem`, `DevSpawnSystem` | вид, направление, точки появления и патруля для EnemySpawnSystem |
| `FloorMap` | Компонент | — | `FloorPlanSystem`, `FloorPlanReceiveSystem` | собранный план текущего мира |
| `FloorBuilt` | Компонент | — | `FloorBuildSystem` | метка готовности и контрольное значение плана |
| `FloorPlanSent` | Компонент | — | `FloorPlanSendSystem`, `FloorReadySystem` | сервер отправил план, клиент подтвердил сборку в своём мире |
| `FloorPlanMessage` | RPC | да | `FloorPlanSendSystem` | разовый план, индексы, повороты, связи, заполнения проёмов |
| `FloorPlan` | Blob | план этажа | `FloorPlanSystem`, `FloorPlanReceiveSystem` | какие комнаты где стоят; сервер считает, клиент получает |
| `RoomPlacement` | Компонент | — | `FloorBuildSystem` | модуль, позиция, поворот |
| `RoomLink[]` | Буфер | — | `FloorBuildSystem` | проходы в соседние комнаты |
| `SpawnPoint[]` | Буфер | — | `NavGridBuildSystem` | где появляются мобы и вещи |
| `EncounterRef` | Компонент | — | `FloorBuildSystem` | набор мобов для комнаты |
| `FloorId` | Компонент | да | `FloorTransitSystem` | на каком этаже сущность |
| `FloorPhase` | Компонент | — | `FloorFlowSystem` | строится, готов, закрыт |
| `NavGrid` | Компонент | — | `NavGridBuildSystem` | проходимая сетка этажа |
| `NavBlocker` | Флаг | — | `DoorSystem` | закрывает ячейку сетки |
| `PathRequest` | Компонент | — | `BrainSystem`, `BotPlanSystem`, `BotCommandSystem` | цель маршрута и временно занятая клетка для обхода |
| `PathStep[]` | Буфер | — | `PathfindSystem`, `BotCommandSystem`, `BotPlanSystem`, `BrainSystem` | точки пути в обратном порядке |
| `DoorState` | Компонент | да | `DoorSystem` | открыта, заперта |
| `Breakable` | Компонент | — | `BreakableSystem` | прочность на сервере, разрушение передаётся в FloorChanges |
| `WorldLight` | Компонент | — | `WorldLightSystem` | свет на сервере, состояние передаётся в FloorChanges |
| `Perception` | Компонент | — | `PerceptionSystem` | радиус, угол, очередь обновления |
| `AggroTarget` | Компонент | — | `PerceptionSystem`, `BrainSystem` | цель в поле зрения, на слух или по тревоге в том же зале |
| `EnemyBrain` | Компонент | — | `BrainSystem` | параметры вида, маршрут патруля, отступление и интервал тревоги |
| `AttackChoice` | Компонент | да | `BrainSystem`, `AttackChoiceSystem`, `MeleeSweepSystem`, `ProjectileMoveSystem` | пробуждение и тревога, вариант атаки, фазы, отдача и точка взрыва. Клиент получает направление и дистанцию для разметки, выбранная цель остаётся на сервере |
| `EnemyRef` | Компонент | да | `EnemySpawnSystem` | ссылка на Blob моба |
| `EnemyTag` | Метка | да | Baker | это моб |
| `SteerInput` | Входящий | — | `SteeringSystem` | желаемое направление моба; разбирает `CharacterMoveSystem` |
| `BotTag` | Метка | — | `PopulationSystem` | участником управляет сервер |
| `BotBrain` | Компонент | — | `FloorPopulateSystem`, `BotPlanSystem`, `BotCommandSystem`, `StatRecalcSystem`, `InventoryCommandSystem`, `DescentSystem` | роль, цель, патруль, замер смещения, поворот, поиск добычи, уход из зоны и удержание портала |
| `BotPatrolStop[]` | Буфер | — | `FloorPopulateSystem`, `FloorBuildSystem` | ячейки старта участников для патруля, удаляются при смене этажа |
| `BotGoal` | Компонент | — | `BotPlanSystem` | текущее намерение: добыча, бой, выход |
| `RoomVisibility` | Флаг | — | `RoomVisibilitySystem` | комната видна игроку |
| `RaidSettings` | Singleton | — | `FloorCatalogBaker` | длительность рейда в тиках и число ботов |
| `RaidSnapshot` | Компонент | да | `RaidSnapshotSystem` | только владельцу игрока, фаза, номер этажа, старт, длительность, счётчики группы, радиус зоны, порталы и ход удержания |
| `RaidState` | Singleton | — | `RaidPhaseSystem` | фаза матча |
| `RaidSeed` | Singleton | — | `RaidPhaseSystem` | число, из которого строится весь рейд |
| `RaidClock` | Singleton | — | `RaidClockSystem` | обратный отсчёт в тиках сервера |
| `RosterEntry[]` | Буфер | — | `RosterSystem` | участники и их статус |
| `RosterChange[]` | Входящий | — | `PlayerSpawnSystem`, `FloorPopulateSystem`, `DisconnectSystem` | появление игрока или бота, отключение игрока. Смерть `RosterSystem` видит по `Health` |
| `PartyMember` | Компонент | да | `PlayerSpawnSystem` | номер отряда |
| `FloorReady[]` | Входящий | — | `RpcReceiveSystem` | подтверждения и комплект для входа в комнату, разбирает `ConnectApprovalSystem` |
| `FloorAdmissionRpc` | RPC | да | `FloorReadySystem` | клиент подтверждает сборку и передаёт версию, выбранный комплект и четыре позиции умений |
| `GateSites` | Компонент | — | `NavGridBuildSystem` | три достижимые позиции в центральной комнате |
| `DevSpawnRequest` | Компонент | — | разработчик | одноразовый запрос на моба локальному серверу в отладочной сборке |
| `DescentPortal` | Singleton | — | `DescentSystem` | волна и вместимость |
| `GroupHold[]` | Буфер | — | `DescentSystem` | кто из отряда удерживает портал |
| `RivalArrival` | Компонент | — | `DescentSystem`, `FloorPopulateSystem` | запись спуска на сервере. Содержит место, идентификатор, комплект, здоровье, ману, боезапас и оружие. Буферы предметов, свойств и умений переходят к новому персонажу однократно |
| `FloorTransit` | Singleton | — | `FloorTransitSystem` | целевой этаж, начало перехода и ожидание подтверждений |
| `ZoneState` | Singleton | — | `ZoneSystem` | радиус и фаза зоны |
| `PopulationTarget` | Singleton | — | `PopulationSystem` | режим заселения, этаж и число участников и мобов |
| `SpawnRequest[]` | Входящий | — | `PopulationSystem`, `FloorPopulateSystem`, `DevSpawnSystem`, `PlayerJoinSystem`, `DropSystem` | кого создать и где; разбирают `EnemySpawnSystem`, `PlayerSpawnSystem` и `ItemSpawnSystem`, каждая свой вид |
| `ExtractionPoint` | Singleton | — | `ExtractionSystem` | выход открыт или закрыт |
| `RunResultData` | RPC | да | `RaidResultSystem` | номер, исход, время, этаж и количество вынесенных вещей |
| `ResultAck` | RPC | да | `RaidTeardownSystem` | номер принятого итога |
| `ResultSent` | Компонент | — | `RaidResultSystem` | неизменяемый итог на сервере, активный набор и остаток боеприпасов для лука и арбалета |
| `ExtractedStack[]` | Буфер | — | `RaidResultSystem` | серверная копия предметов на момент выхода |
| `ExtractedStat[]` | Буфер | — | `RaidResultSystem` | свойства вынесенных предметов |
| `ResultAccepted` | Метка | — | `RaidResultSystem` | подтверждение получено с того же соединения |
| `RaidReceipt` | Singleton | — | `RaidTeardownSystem` | первый итог на клиенте до закрытия мира |
| `PreparedRaid` | Метка | — | SliceLauncher | допуск после проверки местного комплекта |
| `NetworkId` | Компонент | да | Netcode | номер клиента |
| `PlayerIdentity` | Компонент | да | `ConnectApprovalSystem` | постоянный идентификатор игрока |
| `CommandTarget` | Компонент | — | `PlayerJoinSystem` | чей ввод принимать от этого клиента |
| `ConnectionState` | Компонент | — | `ConnectApprovalSystem`, `DisconnectSystem`, `IntentGateSystem` | участник, персонаж, последнее намерение и тик проверки частоты |
| `PredictedGhost` | Компонент | — | Netcode | сущность предсказывается этим клиентом |
| `CueInbox` | Компонент | — | `GameBootstrap` | владелец буфера старой игры в локальном мире |
| `CueEvent[]` | Реакция | да | любая система симуляции | тип, тик, источник, точка, сила, высота звука, привязка, цвет и длительность. Идентификатор объекта только локальный. Записи удаляет `CueTrimSystem` |
| `FreshCue[]` | Буфер | — | `CueCollectSystem` | новые реакции этого кадра |
| `ViewPrefabId` | Компонент | да | Baker, `EnemySpawnSystem` | модель игрока, манекен или вид моба из CryptPostPlan |
| `ViewId` | Компонент | — | `ViewSpawnSystem` | номер созданного вида |
| `LaunchRequest` | Singleton | — | `GameBootstrap`, SliceLauncher | режим, адрес, размер отряда, seed и номер рейда |
| `BootstrapProbe` | Компонент | — | `BootstrapProbeAuthoring` | версия маркера пробной SubScene |
| `ProbeReadyRpc` | RPC | да | `ProbeJoinSystem` | клиент загрузил пробную SubScene |
| `MovementConfig` | Singleton | — | `WorldSetupSystem` | ссылка на Blob движения |
| `CombatConfig` | Singleton | — | `WorldSetupSystem` | ссылка на Blob боя |
| `LootConfig` | Singleton | — | `WorldSetupSystem` | ссылка на Blob добычи |
| `RaidConfig` | Singleton | — | `WorldSetupSystem` | ссылка на Blob рейда |
| `CueSoundMapRef` | Singleton | — | `WorldSetupSystem` | таблица «реакция и поверхность → клип» |
| `WeaponBlob` | Blob | — | `WeaponBaker` | удары, тайминги, зоны, пути клинка |
| `ItemBlob` | Blob | — | `ItemCatalogBaker` | вид, размер, слот, базовые свойства |
| `SkillBlob` | Blob | — | `SkillBaker` | условие, фазы, список эффектов |
| `EnemyBlob` | Blob | — | `EnemyBaker` | характеристики, атаки, таблица добычи моба |
| `ModuleBlob` | Blob | — | `ModuleBaker` | стыки и точки появления комнаты |
| `LootTableBlob` | Blob | — | `LootTableBaker` | веса и состав добычи |
| `NavBlob` | Blob | — | `ModuleBaker` | проходимые ячейки комнаты |
| `ContentId` | Компонент | да | Baker | общий номер данных, вида и звука |
| `PlayerAuthoring` | Authoring | — | редактор | из чего собрать игрока |
| `EnemyAuthoring` | Authoring | — | редактор | из чего собрать моба |
| `WeaponAuthoring` | Authoring | — | редактор | данные и вид оружия |
| `ModuleAuthoring` | Authoring | — | редактор | комната, стыки, точки появления |
| `InteractableAuthoring` | Authoring | — | редактор | предмет, с которым можно действовать |
