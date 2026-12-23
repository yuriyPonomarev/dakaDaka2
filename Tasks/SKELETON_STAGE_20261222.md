# Просмотр анимаций скелетов · 22 декабря

[Тестовая сцена Unity](../Assets/Emberdelve/Scenes/SkeletonStage.unity) · [Ролик с главами](../Logs/acceptance/skeleton-stage/SkeletonStage.mp4) · [Локальная страница с выбором клипа](../Logs/acceptance/skeleton-stage/index.html). Для локальной страницы держите HTML рядом с семью MP4.

В Unity Editor открыть сцену и включить Play. [Проигрыватель](../Assets/Emberdelve/Runtime/Review/SkeletonStage.cs) показывает по одному действующему префабу из Resources/Emberdelve/NetEnemyVisuals. До запуска виден пустой пол. Пробел ставит показ на паузу, стрелки влево и вправо выбирают клип, вверх и вниз меняют моба. R переключает повтор. Снизу можно перетаскивать ползунок времени, вверху есть кнопка половинной скорости. Сцена не включена в сборку игры.

| Начало | Моб | Клипов |
| --- | --- | ---: |
| 0:00,00 | [Топорщик](../Logs/acceptance/skeleton-stage/SkeletonAxeman.mp4) | 7 |
| 0:15,73 | [Лучник](../Logs/acceptance/skeleton-stage/Archer.mp4) | 10 |
| 0:40,03 | [Звонарь](../Logs/acceptance/skeleton-stage/BellKeeper.mp4) | 8 |
| 1:06,03 | [Хранитель углей](../Logs/acceptance/skeleton-stage/EmberKeeper.mp4) | 5 |
| 1:22,30 | [Храмовая вдова](../Logs/acceptance/skeleton-stage/TempleWidow.mp4) | 9 |
| 1:37,63 | [Рыцарь](../Logs/acceptance/skeleton-stage/OathbrokenKnight.mp4) | 9 |

Здесь 46 импортированных анимаций из шести FBX [игровых моделей](MARROW_ROSTER_20261222.md) и две версии атак Вдовы из отдельных .anim с игровым распределением времени. EmberKeeper_Concept_Pose в исходном FBX — статическая поза, в набор импортированных клипов Unity не входит. Исходные анимации, модели и рейд не менялись.

На сером полу один белый направленный свет и фоновое освещение. Сохраняются исходные позы, оружие, анимация костей, встроенные в меш эффекты и симуляция ткани. Показ идёт без ИИ, смещения от боевого кода, звука, дополнительного света мобов и спавна снарядов. Камера кадрирует клип по выборке геометрии, остаётся неподвижной на время исполнения. Запись показывает полный цикл при 1×. Для разделения движений последний кадр удерживается ещё 10 кадров.

План от before-skeleton-stage.json выбрал 71 набор из-за новых файлов. Для изолированной сцены без изменений боевого кода, префабов и клипов выполнены [проверка компиляции и разрешения клипов](../Logs/runs/20261222-190423-962/summary.txt) и профильная проверка в Play на зеркале review. Основной Editor не затрагивался. [Камера](../Logs/acceptance/skeleton-stage/camera.txt) · [настройки запуска](../Logs/acceptance/skeleton-stage/launch.json) · [3163 кадра Unity](../Logs/acceptance/skeleton-stage/result.txt) · [порядок съёмки](../Logs/acceptance/skeleton-stage/clips.tsv) · [таймкоды монтажа](../Logs/acceptance/skeleton-stage/playlist.json). В итоговом MP4 3643 кадра, 1600 × 900 при 30 Гц, 121,43 с, шесть глав. Проверены количество кадров, различия поз в каждом клипе и [границы изображения](../Logs/acceptance/skeleton-stage/audit.json). Просмотрены контрольные листы [1](../Logs/acceptance/skeleton-stage/Sheet-1.jpg), [2](../Logs/acceptance/skeleton-stage/Sheet-2.jpg), [3](../Logs/acceptance/skeleton-stage/Sheet-3.jpg), [4](../Logs/acceptance/skeleton-stage/Sheet-4.jpg). Логику навигации и повтора веб-страницы проверили в Node с имитацией плеера. Приёмка владельцем открыта.
