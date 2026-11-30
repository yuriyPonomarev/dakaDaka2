# Processional Crypt — визуальный референс DakaDaka

[Открыть видео рядом с этим файлом](Crypt-Sentry-Attacks.mp4) · [Открыть в ChatGPT](https://chatgpt.com/library?file_id=libfile_fde3_f-5f7332a9e3ac8191ae805b2a75f5c0f6_0c722fbc8ab881919381528b2036b198&account_id=personal)

Восемь секунд от первого лица, 1280 × 720, 30 кадров/с. Это офлайн-превью склепа с позами, просчитанными Unity. Используй его как образец пропорций, материалов, освещения и движения.

## Бриф для художника и аниматора

- **Форма.** Собирай склеп из крупных каменных блоков, плит и арочных рёбер. Толщина камня видна на уступах и в проёмах. Кладку разнообразь небольшими сколами, а значимые места выделяй силуэтом или рельефом. В ролике повторяется солнечный знак на алтаре и в каменной инкрустации пола.
- **Материалы.** На близком плане видны широкие плоские грани и мелкий пиксельный рисунок. Камень серо-бурый и матовый, кость цвета старой слоновой кости, железо тёмное. Узкая светлая кромка показывает поворот клинка. Для новых деталей подбирай масштаб граней по руке и мечу в кадре, плотность текстуры — по соседнему объекту.
- **Свет и кадр.** Янтарный огонь освещает пальцы, ближайший край свода и рёбра скелета. Холодный сине-зелёный свет у дальней лестницы отделяет её от тёплого зала. Сохраняй локальную дымку в освещённых местах и глубокие тени в нишах. Факел слева и меч справа обрамляют кадр, центр остаётся свободным для движения противника.
- **Движение.** Череп, локоть, кисть и клинок должны читаться в силуэте. У диагональной атаки меч поднимается к плечу и проходит поперёк корпуса. У вертикальной он поднимается над головой и опускается перед скелетом. Замах заметно длиннее активной части удара, затем рука возвращается в стойку. В этом ролике используются оба исходных клипа Hollow Servitor.
- **Сверка.** На первом кадре оцени глубину прохода и холодную лестницу. Примерно на 2-й секунде сравни силуэт диагонального замаха, примерно на 4-й — положение клинка над головой. На близкой дистанции кисть должна удерживать рукоять на всей дуге.

## Где лежат модели

Рабочий корень на этом компьютере — `C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff`. Все пути ниже отсчитываются от него. Сцена — `Assets/DakaDakaCryptStudy/ProcessionalCrypt.unity`.

| Что искать | Путь или имя файла |
| --- | --- |
| Скелет из видео с ригом | `Assets/DakaDakaCryptStudy/Cast/SentryRig.prefab` |
| Скин скелета с мечом | `Assets/DakaDakaCryptStudy/Cast/SentrySkin.asset` |
| Статические модели | В `Assets/DakaDakaCryptStudy/Cast/` лежат `Skeleton.asset`, `Warrior.asset`, `Archer.asset` и `Sword.asset` |
| Атлас и материал персонажей | `Assets/DakaDakaCryptStudy/Cast/CastPalette.png` и `CastPalette.mat` в той же папке |
| Руки и факел | В `Assets/DakaDakaCryptStudy/Geometry/` лежат `11_Left_torch_hand.asset`, `12_Right_sword_hand.asset` и `13_Pitch_torch.asset` |
| Архитектура и декор | `Assets/DakaDakaCryptStudy/Geometry/`. Свод — `05_Ribbed_barrel_vault.asset`, алтарные предметы — `07_Reliquaries_and_votives.asset`, рельефы и люстра — `16_Nave_reliefs_and_corona.asset` |
| Шейдер света и поверхностей | `Assets/DakaDakaCryptStudy/CryptSurface.shader` |
| Риг-донор и клипы рейда | В `Assets/Emberdelve/Prefabs/Visual/` лежат `EnemyVisual_Minion.prefab`, `EnemyVisual_Minion_Attack.anim` и `EnemyVisual_Minion_Overhead.anim` |
| Управление атаками в сцене | `Assets/DakaDakaCryptStudy/CryptSentry.cs` |

### Исходники Meshy для Blender и других DCC

- `SourceArt/AI/Meshy/ProcessionalCast/01a21f2a-0cd5-760e-a964-406fcbc9898b/Archer.glb`
- `SourceArt/AI/Meshy/ProcessionalCast/01a21f51-4d9e-710d-969e-265725dc9590/Skeleton.glb`
- `SourceArt/AI/Meshy/ProcessionalCast/01a21f2f-5d5f-7082-b857-aba4ba9a93fb/Sword.glb`
- `SourceArt/AI/Meshy/ProcessionalCast/01a21f2a-2927-7660-ae7f-06a4ed292186/Warrior.glb`
