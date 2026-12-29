# Шаг 11. Удаление прежней сети и перенос инструментов

29 декабря 2026 г. · ветка `ecs/step-11-cleanup` · локальная метка до удаления `ecs/pre-step-11` на `219eebcdf`

**Игровой путь переведён на NetCode for Entities. Строгая приёмка архитектуры остаётся открытой.** Владелец разрешил удаление старого кода. Сцены сборки — [лобби](../../Assets/Emberdelve/Scenes/Lobby.unity) и [этаж ECS](../../Assets/Emberdelve/ECS/Scenes/NetworkFloor.unity). Режимы одиночной игры, хоста, клиента и выделенного сервера описаны в [инструкции запуска](../NETWORK_PLAY.md). Для сравнения с классикой сохранены [Release 16](../../Builds/ECS-Stability-16/Compare-Blind.cmd) и метка. Флаг `-ember-classic-raid` в новой версии не выбирает другой рейд. Звонарь отключён.

## Что удалено

* Прежние сетевые сборки, регистрация сервисов, управляемый транспорт, каталог сетевых объектов, сцена запуска старой сети, сериализаторы, собственное предсказание и обработчики запросов NGO. Все 63 пути из плана освобождены. Переносы указаны ниже.
* Из [manifest.json](../../Packages/manifest.json) и [packages-lock.json](../../Packages/packages-lock.json) удалены Netcode for GameObjects, OpenKCC, Hairibar Ragdoll и Humanoid RagdollBuilder. Удалены их локальные архивы. В предварительной инвентаризации 25 сцен, 241 префаба и 1234 файлов данных прямые ссылки из этих четырёх пакетов были только на компоненты NGO. Пакеты Entities, NetCode for Entities, Unity Transport и Unity Physics сохранены.
* Из трёх демонстрационных сцен и их генератора убраны ссылки на старую роль сцены. Из префаба игрока убраны сетевые компоненты. [Манекен для редактора](../../Assets/Emberdelve/Editor/PreviewFighter.prefab) сохранил GUID. Папки с моделями, звуками и текстурами не удалялись.
* Удалены 47 файлов тестов форматов пакетов, прежних классов и поведения старой сети. Сохранившиеся правила в `Runtime/Rules/NetRules` входят в сборку Rules. Их используют стенды, тесты и общая логика. Источники прежних тестов доступны по метке.

## Игровой путь и инструменты

| Задача | Реализация |
|---|---|
| Вход в рейд и возврат | [Лобби](../../Assets/Emberdelve/Runtime/UI/LobbyController.cs), [мост](../../Assets/Emberdelve/Runtime/Net/NetLobbyBridge.cs), [профиль](../../Assets/Emberdelve/Runtime/Flow/EcsRaidProfile.cs) и [миры](../../Assets/Emberdelve/ECS/App/SliceLauncher.cs). Наличие сервера в том же процессе допустимо для одиночной игры. |
| Сохранение | [Сессия профиля](../../Assets/Emberdelve/Runtime/Items/OfflineProfileSession.cs) принимает снимок с идентификатором рейда. После ошибки записи повторяется исходный результат. Поздняя отмена входа не возвращает погибшему экипировку. Применение комплекта на макете персонажа доступно в редакторе. |
| Сетевые стенды | [Хост и гость](../../Assets/Emberdelve/Runtime/Review/PackagedLobbyHostReview.cs) и [наблюдение рейда](../../Assets/Emberdelve/Runtime/Review/PackagedRaidReview.cs) используют локальные миры и изолированные профили. В пакетном режиме захват экрана выключен. Режим встречи ждёт напарника в пределах кадра камеры. При проверке лута хост идёт к ближайшему маркеру из данных клиента, удерживает взаимодействие, запрашивает Take через HUD и ждёт увеличения числа предметов в сумке. Прямой подход не гарантирует обход стены. Видимость за преградой по проекции камеры не определяется. |
| Инструменты разработчика | [TestKit](../../Assets/DakaDakaTestKit/TestKit.cs) обращается к локальному персонажу, камере, столкновениям Unity Physics, боевым данным и управлению ИИ в одиночном мире. Изменение геометрии ECS клавишей F11 отключено. [Мост записи](../../Assets/Emberdelve/Runtime/Review/EmberdelveReviewBridge.cs) читает движение и шаги владельца. |
| Карта, двери, стены, звук и лут | [Общий адаптер редактора](../../Assets/Emberdelve/Editor/EcsReviewPlayer.cs) использует единственного локального персонажа, команды движения и состояния показа этажа. В проверках геометрии ИИ замораживается только на локальном сервере. Состояние двери и лампы проверяется после репликации. [Поиск в сундуке](../../Tools/Audio/LootSearchReview.cs) ставит персонажа рядом с сундуком, требует серверную цель и удержание взаимодействия, считывает выдачу предметов владельцу. |
| Запуск и маршрутизация | [Сетевые сценарии](../../Tools/gate-sets.json) — NetEcsWorld, NetEcsPlayer, NetEcsSlice, NetEcsItems, NetEcsFloor, NetEcsRaid и NetEcsEscape. Переведены ярлыки в Tools/net и [сценарий замеров](../../Tools/Run-RaidComparison.ps1). Сравнение с прежней версией возможно в отдельной сохранённой сборке. |

## Что подтверждено

* [EditMode, 52 из 52](../../Logs/runs/20261229-023410-102/editmode/results.xml) в группе NetInventory. Из них 10 новых [сценариев ECS](../../Assets/Emberdelve/Tests/EditMode/NetInventory/EcsRequestTests.cs) охватывают в том числе владельца запроса, повтор номера, отказ до допуска, завершение рейда и переход.
* [EditMode, 18 из 18](../../Logs/runs/20261229-025632-509/editmode/results.xml) в группе OfflineProfileTests, включая повтор сохранения после блокировки файла и чужой идентификатор рейда.
* 32 теста маршрутизации и 6 тестов [пакетов и зависимостей](../../Tools/tests/test_ecs_packages.py). Добавлены проверки активных сцен, GUID удалённых компонентов и отсутствия старых точек входа в исходниках и инструментах лобби.
* Скомпилированы 10 внешних сценариев редактора из Tools/Art и Tools/Audio с библиотеками Unity. Отдельно проверена компиляция Runtime и Review с символом DEVELOPMENT_BUILD. Запись изображения, звука, игра двух клиентов и ручная проверка не выполнялись.
* [Первая сборка Windows без NGO](../../Logs/runs/20261229-023410-102/build.log) прошла. [Итоговый Windows Release](../../Builds/EmberdelveNet/EmberdelveNet.exe) собран без кэша сборщика на зеркале, [журнал](../../Logs/runs/20261229-030327-007/build.log). Автоматика встречи и подбора компилируется отдельно для отладочной версии.
* Планировщик затронул 71 проверку из-за удаления сборок и изменения состава сцен. По просьбе владельца оставлены целевые проверки компиляции, предметов, входа и сохранений. Полная матрица и соответствие каждого прежнего сценария новому не подтверждены. [Бэклог шага 10](backlog.md) сохраняет цели по FPS и памяти.

## Граница готовности

[Проверка слоёв](../../Tools/Architecture/check_layers.py) отклоняет новые нарушения. Из 664 прежних связей против правил осталось 557, новых нет. Список разрешённых ранее связей только сокращался. Крупнейшая группа взаимозависимых файлов содержит 129 файлов.

[Строгая проверка](../../Tools/Architecture/Ecs/scripts/check_ecs.py) с параметром `--finished` завершается с кодом 1. В [выводе](../../Logs/harness/ecs-step-11-strict.txt) зарегистрированы 111 из 111 систем. Остаются 3 сборки вне целевого списка (`Emberdelve.Runtime`, `Emberdelve.UI.Legacy`, `Emberdelve.Review`) и 255 файлов вне целевых сборок. В них есть рабочее лобби, UI инвентаря, представление персонажей, общие данные и старые механики демонстрационных сцен. Массовое удаление повредит действующей игре.

В двух активных сценах из компонентов Runtime напрямую сериализованы только LobbyController и LobbyOnlinePanel в лобби и PlayerAvatar на этаже. PlayerAvatar показывает позу через ISlicePose. Это наблюдение не охватывает косвенные ссылки внутри префабов и динамическое создание объектов.

В коде игрового мира под ECS запросы к PhysX остались в представлении. Вне него остаются компоненты прежнего боя, движения и генерации для старых сцен с прямыми запросами к PhysX. Нужно отделить эти компоненты от общих моделей и вынести оставшиеся демонстрационные зависимости из сборок игрока. 11 внешних сценариев моделей с PlayerRig или RunDirector открывают отдельные сцены CryptDemo, CryptMiniMap или ModularCrypts. Сценарии, запускающие рейд из Lobby, от этих классов освобождены.

## Судьба 28 файлов инструментов из плана

| Путь из плана относительно Assets | Текущее назначение |
|---|---|
| `DakaDakaCryptDemo/CisternDuel.cs` | Проверяет режим через мост с ECS |
| `DakaDakaCryptDemo/CisternPanel.cs` | Изолированная демонстрация вне сборки рейда |
| `DakaDakaCryptDemo/CisternReflection.cs` | Изолированная демонстрация вне сборки рейда |
| `DakaDakaCryptDemo/CryptDemoHands.cs` | Изолированная демонстрация вне сборки рейда |
| `DakaDakaCryptDemo/CryptFireParticles.cs` | Изолированная демонстрация вне сборки рейда |
| `DakaDakaCryptDemo/CryptSkullGaze.cs` | Изолированная демонстрация вне сборки рейда |
| `DakaDakaCryptStudy/CryptSentry.cs` | Изолированная демонстрация вне сборки рейда |
| `DakaDakaCryptStudy/CryptWalkthrough.cs` | Изолированная демонстрация вне сборки рейда |
| `DakaDakaLowPolyTest/LowPolyFlicker.cs` | Изолированная демонстрация вне сборки рейда |
| `DakaDakaLowPolyTest/LowPolyWalker.cs` | Изолированная демонстрация вне сборки рейда |
| `DakaDakaTestKit/TestKit.cs` | Режим рейда ECS и поддержка стендов |
| `DakaDakaTestKit/TestKitCameras.cs` | Режим рейда ECS и поддержка стендов |
| `DakaDakaTestKit/TestKitCombat.cs` | Режим рейда ECS и поддержка стендов |
| `DakaDakaTestKit/TestKitDebugView.cs` | Режим рейда ECS и поддержка стендов |
| `DakaDakaTestKit/TestKitDraw.cs` | Общий вывод отладочных линий |
| `DakaDakaTestKit/TestKitFree.cs` | Режим рейда ECS и поддержка стендов |
| `Emberdelve/Art/Models/Original/CinderSacristan/CinderSacristanCastPreview.cs` | Осмотр модели и эффекта |
| `Emberdelve/Art/Models/Original/EmberKeeper/EmberKeeperThrowPreview.cs` | Осмотр модели и эффекта |
| `Emberdelve/Net/PackagedLobbyHostReview.cs` | Перенесён в [Runtime/Review/PackagedLobbyHostReview.cs](../../Assets/Emberdelve/Runtime/Review/PackagedLobbyHostReview.cs) |
| `Emberdelve/Net/PackagedRaidFrames.cs` | Перенесён в [Runtime/Feedback/PackagedRaidFrames.cs](../../Assets/Emberdelve/Runtime/Feedback/PackagedRaidFrames.cs) |
| `Emberdelve/Net/PackagedRaidReview.cs` | Перенесён в [Runtime/Review/PackagedRaidReview.cs](../../Assets/Emberdelve/Runtime/Review/PackagedRaidReview.cs) |
| `Emberdelve/Runtime/Combat/CombatDiagnostics.cs` | Сохранён общий инструмент без зависимости от удалённой сети |
| `Emberdelve/Runtime/Feedback/PixelFxPreview.cs` | Сохранён общий инструмент без зависимости от удалённой сети |
| `Emberdelve/Runtime/Feedback/ProceduralAudio.cs` | Сохранён общий инструмент без зависимости от удалённой сети |
| `Emberdelve/Runtime/Level/ModularOfflineRunProof.cs` | Перенесён в [ECS/App/ModularOfflineRunProof.cs](../../Assets/Emberdelve/ECS/App/ModularOfflineRunProof.cs) |
| `Emberdelve/Runtime/Level/MovementProofGeometry.cs` | Перенесён в [Editor/MovementProofGeometry.cs](../../Assets/Emberdelve/Editor/MovementProofGeometry.cs) |
| `Emberdelve/Runtime/Review/EmberdelveReviewBridge.cs` | Данные локального персонажа ECS |
| `Emberdelve/Runtime/Review/SkeletonStage.cs` | Автономная сцена осмотра модели |

## Список удаления по исходным путям

Имена приведены относительно Assets по состоянию на метку возврата. В местах переноса сохранены необходимые интерфейсы представления и редактора. Проверены и ссылки из Unity YAML.

| Исходный каталог | Количество | Файлы |
|---|---:|---|
| `Emberdelve/Net` | 45 | `AvatarArmorWire.cs`, `AvatarCombatWire.cs`, `CorpseContainerWire.cs`, `CorpseLootWorldPresenter.cs`, `CorpseWorldInteractable.cs`, `DescentPortalWire.cs`, `FloorLootWire.cs`, `FloorMovementWire.cs`, `InventoryIntentWire.cs`, `NetBreakableWorld.cs`, `NetCombatSender.cs`, `NetCombatServer.cs`, `NetCombatWire.cs`, `NetDescentPortalViews.cs`, `NetDungeonModulePlanClient.cs`, `NetEnemyViews.cs`, `NetExtractionClient.cs`, `NetExtractionServer.cs`, `NetFinalExitView.cs`, `NetInputSender.cs`, `NetInventoryClient.cs`, `NetInventoryServer.cs`, `NetMoveWire.cs`, `NetMovementServer.cs`, `NetOwnerCombatView.cs`, `NetOwnerPrediction.cs`, `NetOwnerRunResultView.cs`, `NetOwnerSkillView.cs`, `NetPlayerRig.cs`, `NetPrefabCatalog.cs`, `NetRatNests.cs`, `NetRoyaleMapClient.cs`, `NetRoyaleMapServer.cs`, `NetRoyaleZoneBoundary.cs`, `NetSkillSender.cs`, `NetSkillServer.cs`, `NetSkillWire.cs`, `NetWorldLights.cs`, `NetworkLoadoutWire.cs`, `OfflineLootService.cs`, `OfflineRoyaleLoot.cs`, `OfflineRoyalePopulation.cs`, `RaidClockWire.cs`, `RoyaleZoneWire.cs`, `RunResultWire.cs` |
| `Emberdelve/Runtime/Rules/NetRules` | 7 | `CombatVitalsData.cs`, `MoveInputAggregator.cs`, `PredictedState.cs`, `PredictionRing.cs`, `ReconcileRules.cs`, `ServerMoveInputBuffer.cs`, `SkillStateData.cs` |
| `Emberdelve/Runtime/Combat` | 1 | `IProjectileBurst.cs` |
| `Emberdelve/Runtime/Core` | 2 | `GameServices.cs`, `IRetiredFloorLootSink.cs` |
| `Emberdelve/Runtime/Interaction` | 1 | `ReplicatedDescentPortalSlot.cs` |
| `Emberdelve/Runtime/Items` | 3 | `ICorpseDeathCustodian.cs`, `IWorldLootContainerHost.cs`, `LocalInventoryAuthority.cs` |
| `Emberdelve/Runtime/Net` | 2 | `NetRole.cs`, `NetSceneRoles.cs` |
| `Emberdelve/Runtime/Review` | 1 | `AssemblyInfo.cs` |
| `Emberdelve/Runtime/UI` | 1 | `AssemblyInfo.cs` |

Контракт эффекта снаряда сохранён в [View](../../Assets/Emberdelve/ECS/View/IProjectileBurst.cs). Команды для тестов макета сумки доступны в [редакторе](../../Assets/Emberdelve/Editor/PreviewInventoryCommands.cs). Для восстановления прежней версии используйте метку `ecs/pre-step-11` в отдельной копии. Старую сетевую библиотеку и сцены нужно брать вместе из одной версии.
