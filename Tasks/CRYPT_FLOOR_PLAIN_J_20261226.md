# Возврат обычной брусчатки в первой крипте

26 декабря 2026. По решению владельца оставлена исходная брусчатка PavingStones142. [Цветная разбивка](CRYPT_FLOOR_TINT_J_20261226.md) и [смешанный вариант с Rock030](CRYPT_FLOOR_BLEND_J_20261226.md) отклонены. В J снова две кнопки. «Текущий» показывает обычные камни, отдельный «Классический» из [прежней задачи](CRYPT_FLOOR_STYLE_J_20261226.md) доступен по выбору. Убраны окраска плит в DungeonWorldStoneRelief.shader, передача параметра в CisternEffects.cs и третья кнопка в CisternPanel.cs. Контрольные суммы этих трёх файлов совпадают с [состоянием до экспериментов](../Logs/acceptance/floor-j-2612/2512/launch.json).

В ключе ClassicFloor только 1 включает классический пол. Значение 2 от убранного режима при чтении означает обычные камни, после изменения и сохранения параметров записывается 0. Принудительного сброса личного профиля нет.

Сверены [инвентаризация](DARKER_MODULE_REFERENCE_20261122.md) и локальные файлы относительно C:/Users/yrapa/Downloads/DarkAndDarker-extracted/. В pakchunk602-Windows/DungeonCrawler/Content/DungeonCrawler/Environment/Dungeon/Crypt/Asset/Meshes/SM_Floor_Large_02.uheader есть MI_Floor_01, в pakchunk1700-Windows/DungeonCrawler/Content/DungeonCrawler/UI/Widgets/Game/Common/Menu/WB_MenuOptionsVideos.uheader есть WB_TextureQuality и WB_MenuOptionSlot_ComboBox. Вернули собственные материал и интерфейс проекта.

[План](../Logs/acceptance/floor-plain-2612/plan.json) выбрал 71 сценарий из-за общего шейдера и каталога. Для возврата трёх файлов к проверенной версии выбраны [тесты ввода](../Logs/runs/20261226-221300-122/summary.txt) и проверка отображения в Play. Геометрия, правила боя и сетевое состояние не изменялись.

[Снимок пола](../Logs/acceptance/floor-plain-2612/current.png) · [Меню](../Logs/acceptance/floor-plain-2612/menu-current.png) · [Проверки](../Logs/acceptance/floor-plain-2612/checks.txt) · [Результат](../Logs/acceptance/floor-plain-2612/result.txt)

2/2 теста ввода прошли. Временный сценарий на зеркале review записал в изолированный профиль 2 перед входом в Solo за воина, раскладка 2512/3E0C8625. В девяти модулях загружены исходные камни без параметров экспериментального шейдера. Проверены две кнопки, переключение на классический пол и обратно, сброс и сохранение 0. Пройдены 180 кадров в библиотеке на игровой камере в 1920 × 1080, PC High, Direct3D 11, без ботов и основного HUD. Меню привязано к камере для снимка. Сетевой режим и FPS отдельно не проверялись.
