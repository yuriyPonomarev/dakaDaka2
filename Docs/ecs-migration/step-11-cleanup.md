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
* Скомпилированы 10 внешних сценариев редактора из Tools/Art и Tools/Audio с библиотеками Unity. Отдельно проверена компиляция Runtime и Review с символом DEVELOPMENT_BUILD. На этом этапе отдельная запись изображения и звука не выполнялась. Вход в Solo проверен ниже. Игра двух клиентов и ручная проверка остаются открытыми.
* [Первая сборка Windows без NGO](../../Logs/runs/20261229-023410-102/build.log) прошла. В [версии 030327-007](../../Logs/runs/20261229-030327-007/build.log) обнаружен чёрный экран при запуске Solo. Исправление проверено в сборке 034251-233.
* Планировщик затронул 71 проверку из-за удаления сборок и изменения состава сцен. По просьбе владельца оставлены целевые проверки компиляции, предметов, входа и сохранений. Полная матрица и соответствие каждого прежнего сценария новому не подтверждены. [Бэклог шага 10](backlog.md) сохраняет цели по FPS и памяти.

## Вход из лобби в Solo после удаления старой сети

[Исправленный Windows Player](../../Builds/ECS-SoloFix-18/EmberdelveNet.exe) · [Сборка](../../Logs/runs/20261229-034251-233/build.log) · [Видеозапись](../../Logs/acceptance/ecs-solo-fix-18/Solo.mp4) · [Журнал входа](../../Logs/acceptance/ecs-solo-fix-18/player-entry.log) · [Метки кадров](../../Logs/acceptance/ecs-solo-fix-18/shots.csv)

После запуска Solo в Player.log дважды возникла ошибка чтения типа 12849934065896511659 в секции 82e698ca7b491f048a3491ae3fa1efdb.0.entities. В журнале экспорта Unity это FootstepPhase. Редактор включал поля счётчиков шагов, прыжков, приземлений и громкости, а обычная сборка исключала их. Теперь поля хранятся во всех версиях. Условная компиляция осталась только на записи диагностических значений.

В [промежуточной сборке 032945-646](../../Logs/acceptance/ecs-solo-fix-17/Solo.mp4) появилась картинка, но в SlicePresentation.Rent возникло 411 исключений. При удалении NetEnemyViews потерялась единственная регистрация ISliceMonster. Восстановлены только функции отображения из собственного адаптера проекта на метке `ecs/pre-step-11`, файл Assets/Emberdelve/Net/NetEnemyViews.cs. EcsRaidProfile при запуске связывает пул с [EnemyVisualDriver](../../Assets/Emberdelve/Runtime/AI/EnemyVisualDriver.cs). Драйвер использует исходные префабы, фазы атаки и попадания из компонентов ECS, без старого сетевого протокола. Звонарь отключён. В [стенде](../../Tools/Run-RaidComparison.ps1) исключение в Player.log отклоняет результат даже при коде выхода 0. Для проверки с камерой требуется хотя бы одна модель моба с аниматором.

Для подготовленного Solo передача экипировки ждёт успешной загрузки секций в обоих локальных мирах. Ошибка заголовка или секции, отсутствие фабрики моделей либо тайм-аут в 120 секунд завершают запуск с отменой выхода и возвратом в лобби. Отдельно повреждение новой сцены не моделировалось.

Проверка Roslyn перед сборкой сравнивает поля структур Components с вариантами Release, Development и RaidSample. [Исходная версия отклонена](../../Logs/acceptance/ecs-solo-fix-17/layout-proof.txt) по FootstepPhase.Requests для Release и RaidSample. В 19 проверенных файлах после исправления расхождений нет. В тестах проверки слоёв 7 из 7. Работа над оставшимися 557 связями приостановлена по просьбе владельца, пока исправлялся вход.

Запуск выполнен в том же Windows Release с поддержкой записи по флагу, через Tools/Run-RaidComparison.ps1 с параметрами -DefaultEcs -Single -Look -Video -NoCounters. Использован отдельный пустой профиль на зеркале, вывод звука отключён. Стенд выбрал Solo и воина в лобби, открыл подготовку и подтвердил вход. В мире клиента появился живой персонаж владельца в фазе Running. На старте рейда с ключом генерации 2043687868 было 15 ботов и 10 мобов. В пуле клиента обнаружено 10 моделей мобов с аниматорами. Исключений в журнале нет. В записи 160 кадров с игровой камеры за 11,9 с. На записи видны подземелье, интерфейс, движение, удары и поворот камеры. Камера в стартовой комнате не охватывает все виды мобов. В этом прогоне не проверялись FPS, звук и сетевой вход.

## Исправления по скриншотам из рейда

[Windows Release 23](../../Builds/ECS-Parity-23/EmberdelveNet.exe) · [Сборка](../../Logs/runs/20261229-050903-714/build.log) · [Управление](../NETWORK_PLAY.md) · [Лучник](../../Logs/acceptance/ecs-archer-21/Archer.mp4) · [Воин](../../Logs/acceptance/ecs-warrior-23/Warrior.mp4)

Сравнивал с кодом до удаления классики на `ecs/pre-step-11`, коммит `219eebcdf`. В этом выпуске прежняя сеть не возвращается. Версия протокола 20 обязательна у всех участников матча. Звонарь отключён.

### Инвентарь и оружие

- В [экипировке](../../Assets/Emberdelve/ECS/Simulation/Items/EquipmentSystems.cs) теперь учитываются настоящие экземпляры из слотов 1, 2, 12, 13. Профиль оружия зависит от предмета, класс и набор навыков остаются у героя. Воин может надеть рапиру со щитом. При смене на двуручное оружие сервер заранее проверяет место для освобождаемых предметов. Правила из `Equipment.TryCheckHandRules` и `ClassLoadout` дают кулаки при пустой правой руке первого комплекта. Если сняли активное запасное оружие, выбирается основной комплект. Клавиша 2 не выбирает пустой запасной.
- [Состояние при входе](../../Assets/Emberdelve/Runtime/Flow/EcsLoadoutSnapshot.cs) и [выходе](../../Assets/Emberdelve/Runtime/Flow/EcsRaidProfile.cs) сохраняет слоты. Заряд хранится у конкретного лука или арбалета, резерв стрел и болтов раздельный. Участники сетевого рейда без локального сохранения получают физические стартовые предметы.
- [Tab](../../Assets/Emberdelve/ECS/App/SliceInputSystems.cs) и I переключают сумку. Снова доступны колёса на 3 и 4. После выбора предмета ЛКМ применяет лечение, а 1 и 2 возвращают к оружию. Случайные свойства подсвечены по редкости одним форматтером. Сервер отдаёт свойства раскрытого лута только тому, кто обыскал контейнер. Вкладка CHARACTER показывает 14 строк и выбранные навыки. Базовые множители силы навыков и взаимодействия остаются 1× по фактическим правилам ECS.
- [Выброс](../../Assets/Emberdelve/ECS/Simulation/Items/InventorySystems.cs) по Q, Shift+ПКМ, на DROP или за пределы панелей переносит целую стопку в мир с тем же идентификатором, магазином и свойствами. Нельзя выбросить применяемый расходник или активное оружие в момент удара, натяжения и перезарядки. ПКМ по бинту переносит его между сумкой и поясом. Подсказка взаимодействия расположена выше иконок навыков.

### Стрельба, прыжок и расходники

- [Натяжение](../../Assets/Emberdelve/ECS/Simulation/Combat/RangedSystems.cs) продолжается до отпускания ЛКМ. Повторное нажатие во время восстановления записывается, пока игрок держит кнопку. Если отпускание прошлого натяжения и новое нажатие пришлись на один тик, выстрел относится к предыдущему натяжению. Остались минимальный заряд 20% и отмена ПКМ. Восстановление Hollow Bow по `releaseRecoverySeconds` занимает 0,97 с, округлённые вверх до 88 тиков. Применяется удержание R для оружия с `reloadWhileHeld`. Физика стрелы сохраняет профиль выпустившего её оружия при смене комплекта.
- В промежуточной записи Release 19 при разбеге первому кадру прыжка соответствовал подъём тела на 51,8 см и опускание глаз на 7,8 см. Следующий кадр поднимал глаза на 85,1 см. В [общей позе](../../Assets/Emberdelve/Runtime/Player/RemoteWeaponPresentation.Body.cs) отрыв определяется контактом контроллера и подъёмом относительно последней опоры. Стопы отпускают опору с подъёмом тела. В Release 21 убрано повторное приседание в воздухе, которое в Release 20 опускало глаза ещё на 3,7–3,9 см. Камера остаётся на глазах модели. Отдельных поправок для рук и оружия первого лица нет.
- Публичные данные применения содержат тип предмета, начало, длительность и признак прерывания. Идентификатор стопки остаётся у владельца. Они запускают общие `PoseUtility` и `PoseLinen`. Бинт прерывают урон, быстрое движение и смена рук. Лечение от уже выпитого зелья идёт параллельно с другим применением.

### Карта и обыск

- У входа в склеп Pyramid в классике предусмотрены проём 1,4 м и 21 ступень до отметки −4 м. Его сохранили. [Первый спуск](../../Logs/acceptance/ecs-crypttrial-21/Crypt.mp4) показал, что баррикада перекрывает выход на площадке. Между торцом и плоскостью стены оставалось 65 см по оси Z, а диаметр капсулы 68 см. Воин упёрся в доски на оси лестницы. Теперь проход 1,6 м совмещён с лестницей шириной 1,4 м. Правая секция в локальной системе комнаты, её коллайдер, факел и освещение сдвинуты на 1,6 м по X. Скорректированы [генератор](../../Assets/DakaDakaCryptDemo/Editor/MiniMap/MiniMap_Pyramid.cs) и существующий [префаб](../../Assets/DakaDakaCryptDemo/MiniMapModules_Raid/Pyramid.prefab). В объединённом меше перемещены только 124 вершины 48 треугольников факела. Проверено отсутствие общих индексов с соседними деталями, остальные данные совпали с исходной версией Git LFS.
- На этажах 2–3 копировались все четыре глухие заглушки каждой комнаты, хотя столкновения уже учитывали открытые проходы. Исправлено размещение по маске и повороту. Выровнены рамы и коллайдеры, подключены рычаг потайного прохода и огненный порог. Статически рассмотрены 320 сочетаний стороны и поворота в 20 префабах.
- [Стена зоны](../../Assets/Emberdelve/ECS/View/RaidGateViewSystem.cs) использует `RoyaleZoneBoundary`, штатный шейдер, радиус симуляции и высоту игрока. Контур цели обыска и HUD читают один результат серверного луча с учётом стен и дальности. Для тела выбирается поверхность под грудью и тазом, для обыска после смерти в воздухе сервер ищет опору под ногами.

### Проверка

В [проверках на зеркале](../../Logs/runs/20261229-043138-114/gates/summary.txt) прошли 68 проверок NetEcsItems и 410 NetEcsEscape. Включены открытие инвентаря, экипировка, обыск, единственность предметов, изоляция содержимого и три этажа с разными режимами подключения. Эти проверки относятся к симуляции Release 20. В Release 21 изменились перенос веса при отрыве и сценарии съёмки. В Release 22 изменились расположение секции в Pyramid, панель характеристик и съёмка портрета. Из широкого плана для всей рабочей копии выбраны проверки предметов, допуска, переходов и затронутые игровые эпизоды. Автоматические запуски проводились с отдельными тестовыми профилями.

[Переходы между этажами](../../Logs/acceptance/ecs-floors-20/Floors.mp4) в Release 20, карта 2043687869. Таймер передвинут к волне порталов, игрок установлен у портала. Удержание G, сборка этажей и допуск проходили штатно. По [логу](../../Logs/acceptance/ecs-floors-20/player-entry.log) после начала удержания до готовности второго и третьего этажа прошло 2,438 с и 2,212 с. Видео показывает площадки прибытия.

[Первая запись с бинтом](../../Logs/acceptance/ecs-warrior-20/Warrior.mp4) на 12,88 с и [запись с луком](../../Logs/acceptance/ecs-archer-20/Archer.mp4) на 2,16 с показали предметы без видимого хвата. В ручной отрисовке тестового Player между сбросом прошлой позы и решением рук из ECS оставался вызов Camera.Render. В [стенде](../../Assets/Emberdelve/Runtime/Review/RaidPlayerSample.cs) ручная подача кадра перенесена в начало PostLateUpdate, после PresentationSystemGroup. Для бокового снимка в том же кадре перемещается камера. Положение суставов не меняется. На этих технических снимках голова осталась скрыта так же, как при виде из глаз. Они служат для проверки рук.

[Лучник в Release 21](../../Logs/acceptance/ecs-archer-21/Archer.mp4) на карте 2043687868. Удержаны два полных натяжения, повторное нажатие принято во время восстановления, после отпусканий на сервере и клиенте осталось 6 из 8 стрел, отмена не списала третью. [Та же поза из глаз](../../Logs/acceptance/ecs-archer-21/eye-bow.jpg) и [сбоку](../../Logs/acceptance/ecs-archer-21/side-bow.jpg) на 4,70 с. Комплекты выбраны в порядке 2, 2, 1, 1. В [выборке положения камеры](../../Logs/acceptance/ecs-archer-21/archer-input.csv) при начале прыжка стоя снижения нет, при разбеге снижение составило 0,91 мм. При покадровом просмотре 8,88–11,92 с рывка и перекрытия обзора нет. Игровая логика лучника с тех пор не менялась.

При повторном разборе [воина в Release 21](../../Logs/acceptance/ecs-warrior-21/Warrior.mp4) на 12,52–13,12 с рука ведёт рулон вокруг предплечья. Рулон ненадолго закрывает прицел. Проверялись видимость и непрерывность движений.

[Проход в Pyramid и обратно](../../Logs/acceptance/ecs-crypt-22/Crypt.mp4) в Release 22. Та же карта 2043687872, центр комнаты (32, 0, 32), поворот 270°. После установки игрока на подход к верхней ступени использовались направление взгляда и клавиша W. В [журнале](../../Logs/acceptance/ecs-crypt-22/player-entry.log) сервер зафиксировал нижнюю площадку на 3,40 с при локальных координатах (12, −3,99, 3,19), возврат на 7,91 с при (12, 0,01, 10,98). На видео видны ступени и обе площадки.

В [первой записи Release 22](../../Logs/acceptance/ecs-warrior-22/Warrior.mp4) не открылось окно характеристик. В [повторной записи](../../Logs/acceptance/ecs-warrior-22b/Warrior.mp4) на той же сборке клик прошёл. В Release 23 координаты указателя переводятся из пикселей экрана в координаты инвентаря по размеру области вывода и масштабу панели, без луча через движущуюся камеру. В ожидании ответа сервера на перенос вещей можно переключать вкладки. Сценарий отдельно наводит курсор, делает одно нажатие и проверяет, что панель видна до закрытия рюкзака. На открытие CHARACTER теперь выделен отдельный бит в результате проверки.

[Воин в Release 23](../../Logs/acceptance/ecs-warrior-23/Warrior.mp4) начал одиночный рейд из лобби на карте 2043687868. Стенд выдал рапиру со свойством, снизил здоровье на 80, поставил соперника рядом для падения и ускорил смену зоны. Остальные действия выполнялись через ввод и штатную симуляцию. Видны [характеристики](../../Logs/acceptance/ecs-warrior-23/stats.jpg), [пустая рука](../../Logs/acceptance/ecs-warrior-23/empty.jpg), [подсвеченный бонус рапиры](../../Logs/acceptance/ecs-warrior-23/equip.jpg), [экипированная рапира](../../Logs/acceptance/ecs-warrior-23/rapier.jpg), [зелье](../../Logs/acceptance/ecs-warrior-23/eye-vial.jpg), [бинт](../../Logs/acceptance/ecs-warrior-23/eye-linen.jpg), [контур выброшенного меча](../../Logs/acceptance/ecs-warrior-23/ground.jpg), [тело на полу](../../Logs/acceptance/ecs-warrior-23/corpse.jpg) и [зона](../../Logs/acceptance/ecs-warrior-23/zone.jpg). [Сервер](../../Logs/acceptance/ecs-warrior-23/player-entry.log) зафиксировал один экземпляр меча на земле, один израсходованный бинт и доступность обыска. У всех трёх версий совпадает сетевой протокол 20. Для игры использовать последнюю сборку.

### Что не подтверждено

- Полный обход всех вариантов комнат, каждого стыка дверных рам и ступеней под разными углами, все сочетания оружия и брони и повторный замер FPS и памяти сюда не входят. Звук в тестовых процессах отключён. Нет численной приёмки углов пальцев и контактов с точностью 2° и 3 мм. Сравнение с классикой основано на исходниках и прежних материалах, синхронного прогона двух клиентов классики и ECS не было.
- Выброс пока работает со всей стопкой. Назначение на пояс доступно через перетаскивание и ПКМ. В сетевой игре другой игрок видит применение после ЛКМ. Боты не сохраняют раздельный остаток в каждом магазине. Подбор извлечённых стрел и болтов в запас и формулы влияния мудрости и харизмы из классики остаются отдельными задачами.
- Очистка оставшихся трёх сборок шага 11 продолжается отдельно. Текущая проверка границ показывает 554 прежних связи и 0 новых.

### Основания для сравнения

Управление, правила, числа и позы сверялись с кодом классики. У проверенных локальных материалов корень `C:/Users/yrapa/Downloads/DarkAndDarker-extracted/`. Пути ниже даны относительно него. Имена в пакетах описывают структуру, сами по себе не устанавливают размеры, цвета и правила ввода. В проект не переносились сторонние ассеты.

- `pakchunk500-Windows_0_P/DungeonCrawler/Content/DungeonCrawler/Item/Weapon/RecurveBow/Animations/AM_RecurveBow_Stand_Attack.uheader` и `.uexp` указывают на AimHold, End и событие запуска. Для повторного нажатия использованы `Runtime/Combat/RangedCombat.cs` и [сравнение движений](../Reviews/FIRST_PERSON_MOVEMENT_20261214.md).
- `pakchunk500-Windows_0_P/DungeonCrawler/Content/DungeonCrawler/Item/Weapon/Rapier/BP_Rapier.uheader` содержит ссылки на модель и активацию. `pakchunk800-Windows/DungeonCrawler/Content/DungeonCrawler/Item/Weapon/BareHands/BareHands.uheader` содержит фазы доставания и покоя кулаков.
- В `pakchunk1700-Windows/DungeonCrawler/Content/DungeonCrawler/UI/Widgets/Game/Common/Inventory/` проверены `WB_IngameInventoryPage.uheader`, `v2_WB_BagItem.uheader`, `v2_WB_EquipmentSlot.uheader`, `v2_WB_ItemTooltip_Stat.uheader`, `WB_Inventory_CharacterStatus.uheader` и `WB_Inventory_CharacterStatusDetail.uheader`. Выделены область выброса, визуал переноса, группы основных и дополнительных параметров.
- `pakchunk700-Windows/DungeonCrawler/Content/DungeonCrawler/FX/DeathSwarm/Resources/Materials/M_DeathSwarm_Surface_Simple.uheader` содержит Depthfade, Camera Cutoff, Solid Outline, Emissive. В `pakchunk700-Windows/DungeonCrawler/Content/DungeonCrawler/FX/Shared_Resource/Materials/M_Common_Outline_Depthfade.uheader` есть CameraDepthFade и ColorSecondary. Для зоны и контура взяты существующие эффекты проекта.
- `pakchunk500-Windows_0_P/DungeonCrawler/Content/DungeonCrawler/Data/Generated/V2/Props/PropsInteract/Id_PropsInteract_CorpseLoot_Player.uheader` содержит признаки интерактивного обыска. Опора по лучам и расстояния до пола выбраны в проекте.

## Граница готовности

[Проверка слоёв](../../Tools/Architecture/check_layers.py) отклоняет новые нарушения. Из 664 прежних связей против правил осталось 554, новых нет. Список разрешённых ранее связей только сокращался. Крупнейшая группа взаимозависимых файлов содержит 129 файлов.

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
