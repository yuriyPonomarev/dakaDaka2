# DakaDaka asset standards

Use the current asset family and game camera as the baseline. The production project uses Unity 6000.2.5f1 and URP 17.2. Production weapons use the project FBX and URP material conventions. The Processional Crypt study uses a separate 256 px point-sampled atlas, documented in [the cast report](../Tasks/PROCESSIONAL_CAST_20261128.md). The existing Meshy crossbow and weapons use the project's URP Lit PBR path. Preserve those asset-specific choices on revision.

| Asset family | Initial triangles |
|---|---:|
| Small prop | 50–500 |
| Environment module | 200–2,000 |
| Third-person weapon | 300–1,500 |
| First-person weapon | 1,000–4,000 |
| First-person arms | 2,000–5,000 |
| Regular enemy | 3,000–8,000 |
| Complex enemy | 8,000–15,000 |
| Boss | 10,000–20,000 |

The project limit is 20,000 triangles per delivered game model, as set by the owner on 30 November 2026. For a character count the body, clothing, armor and its equipped items together. A model split across meshes or materials still counts as one model. The family ranges are design targets within this limit. Measure the submitted model after modifiers and triangulation, and confirm the count in the target import. Work in meters, verify one meter in Unity, and measure the longest dimension, attachment origin and expected orientation in both apps. The smoke example is a 1.115 m sword with 240 tris, blade along Blender +Z and Unity +Y, origin at the handle. It is an original test fixture.

## Realistic low-poly and anatomy

- Simplify topology, surface detail and material count while preserving believable silhouettes, scale and construction. Match human proportions and skeletal landmarks to an anatomy reference. For fantasy creatures, define the limb structure, joint axes and range of motion before rigging.
- Check the rest pose from front and side. Verify joint placement, anatomical articulation of the hands and feet, and readable silhouettes in the game camera. Check skinning and joint deformation in the most bent or twisted poses.
- Review motion in the actual game camera. Check joint limits, planted feet, transfer of weight, believable grip and equipment contact, and the body's response to impact. Review motion across anticipation, contact and recovery.
- [BodyParts3D](https://dbarchive.biosciencedbc.jp/en/bodyparts3d/lic.html) is a reference for human anatomy. For imported BodyParts3D data or adaptations, record the source, license and modifications in the asset manifest and include the required attribution in distributed materials. The data uses [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Use the credit “BodyParts3D, © The Database Center for Life Science licensed under CC Attribution 4.0 International”.

### Зубы скелетов

Для каждого нового скелета с видимой челюстью удали случайно выбранную половину зубов из обеих дуг. При нечётном числе округли до ближайшего целого. Распредели просветы асимметрично. Рядом могут уцелеть несколько зубов или выпасть два соседних. Выбирай рисунок один раз при моделировании и сохраняй его во всех позах, LOD и экспортах персонажа. Для процедурной сборки используй отдельное фиксированное зерно для каждого персонажа. При проверке сравни фронтальный вид и три четверти. Через пропуски должна читаться полость рта, края верхней и нижней челюсти должны оставаться целыми.

## Review checklist

- Confirm provenance, usage rights, references, asset path and ID. Save editable `.blend` or the provider source with lineage. Record asset-specific dimensions and camera distances.
- Confirm topology and normals, silhouettes, face winding, geometry tolerances, visible joins and expected bounds. Check topology at character joints and hands with bent poses. For dungeons read existing module sizes and connectors rather than assuming a fixed universal grid.
- Confirm UV islands and intentional overlaps, atlas padding, texture sizes, material count and draw cost. Match renderer and lighting settings to the intended target. Use LOD only when needed.
- Confirm names, meter scale, original pivot/attachments, positive transforms, rig weights and clip/root motion setup. Compare poses at anticipation, contact and recovery and also test gripping and planted feet.
- Confirm Unity importer, materials, prefab, applicable collision, motion bounds and Console. A production acceptance requires the applicable in-game review, including visual continuity across dungeon joins.

## Хват оружия

У любого оружия с рукоятью каждая удерживающая кисть обхватывает рукоять как минимум четырьмя пальцами. Указательный, средний, безымянный и мизинец сгибаются вокруг рукояти и охватывают её со стороны, противоположной ладони. При двуручном хвате это правило действует для каждой кисти отдельно.

Продольная ось рукояти в месте хвата проходит поперёк ладони, строго под **90° к её продольной оси**. Продольное направление ладони задаёт линия от центра запястья к основанию среднего пальца. Поперечное направление идёт вдоль ряда костяшек от указательного пальца к мизинцу. На рисунке владельца зелёным показана кисть, красным — рукоять.

![Схема владельца. Четыре пальца охватывают поперечно расположенную рукоять](../Art/References/Weapon-Grip-Owner-Diagram.png)

Хват сохраняется на всём интервале удержания, включая промежуточные кадры и переходы. [Проверка хвата на риге](../../.agents/skills/dakadaka-animation-contacts/SKILL.md)

## Анимация персонажей из внешних источников

- Для типового состояния сначала примерь готовый клип. Для точно заданного исполнения используй непрерывный видеореференс с началом и окончанием перехода. Для вариаций характера движения используй текст. В задании укажи исходную позу, последовательность, анатомическую сторону, опору, темп и конечную позу. В следующей попытке меняй один наблюдаемый признак.
- Экспортируй копию общего рига в исходной позе с мешем и весами. Сверь масштаб, направление вперёд, таз, кисти и стопы. Сначала перенеси один клип. При захвате с одной камеры подавай одного исполнителя в полный рост. Сравнительную склейку и разметку оставь для просмотра результата. [Разбор видеореференса](../../.agents/skills/dakadaka-motion-reference/SKILL.md)
- Для удерживаемого предмета задай точки хвата и интервалы контакта. Проверь вооружённый вариант и броню, опорную пятку или носок, переходы и возврат в стойку. После запекания заново открой экспорт. Для интеграции проверь в Unity стык состояний и единственный источник перемещения персонажа в каждой фазе. [Проверки контактов](../../.agents/skills/dakadaka-animation-contacts/SKILL.md)
- В записи о пробе укажи источник и название клипа, условия лицензии и требуемую атрибуцию, риг, режим перемещения и фактически проверенную стадию. Для сравнения держи одинаковыми модель, длительность воспроизведения и камеры. Сравни опору, хват и время ручной правки. Примерка без экипировки подтверждает движение тела; производственная приёмка включает игровой пропс и фактический переход в движке. [Инструменты, шаблоны промптов и примеры](../Art/AI_CHARACTER_ANIMATION.md)

### Поза боевого персонажа и приёмка

Правила по итогам девяти раундов правок владельца на мечнике № 03 (30 ноября 2026). [Отчёт с замерами](../Tasks/OATHBROKEN_GREATSWORD_20261129.md)

Поза, которую ждёт владелец, во всех клипах:
- Корпус прямой, без сутулости. Лицо смотрит горизонтально, на уровень глаз игрока перед персонажем. Повороты головы в стороны сохраняются.
- Плечи широко. Ключицы не сводят плечевые суставы. Локти согнуты и выведены за линию плеч. Руки не выпрямлены до предела, не прижаты к рёбрам и не обхватывают шлем.
- На двуручном оружии обе кисти крепко держат рукоять на каждом ключевом кадре.
- Оружие не прижато к телу. Наклон и высота в стойке как в исходном клипе.
- Стойка покоя совпадает с первым и последним кадром каждой атаки, реакции на удар и пробуждения: корпус, обе кисти, острие.
- Оружие не проходит через собственное тело и голову.
- Враг не пятится от подошедшего игрока: со стороны это выглядит, будто игрок его толкает. Если атаке нужна дистанция, в ближней зоне выбери другую атаку.

Клипы из библиотек вроде Mixamo по умолчанию нарушают эти правила. В них сутулый корпус, сведённые ключицы, вспомогательная кисть уходит с рукояти, голова опущена, выпад уносит корпус вперёд от корня. Каждое отклонение замерь и исправь при запекании, остальное движение не трогай.

Приёмка:
- До записи видео отрендери в Blender спереди и сбоку стойку и ключевые кадры атак (замах, контакт, конец) и сам посмотри на них. Числовые проверки не заменяют взгляд: в этих раундах зазоры и тесты проходили, а дефект был виден сразу.
- После любой правки позы проверь соседние свойства: стойку и концы атак, хват, изгиб рук, наклон и высоту оружия, взгляд. Каждая правка сдвигала что-то рядом.
- Если требования владельца противоречат друг другу (например, шире плечи при неподвижных кистях даёт прямые руки), опиши компромисс с цифрами и спроси. Не останавливайся молча на малом эффекте.
- Пересечения проверяй по поверхности меша: точки вдоль клинка, кулаков и предплечий с шагом около 1 см. У низкополигональной брони вершины редкие, и проверка по вершинам пропускает проход сквозь грань.
- Правила суставов и пересечений действуют для всех анимаций проекта: клипов мобов и классов, тел других игроков и ботов, рук от первого лица (владелец, 6 декабря 2026). Диапазоны суставов заданы в одном месте, `Assets/Emberdelve/Runtime/Player/HumanJointRanges.cs`; процедурные позы держат их сами. Проверка всего проекта: меню Emberdelve → Debug → Anatomy Audit (Edit Mode) (`EmberdelveAnatomyAudit`, отчёт в `Logs/review/anatomy-audit/`), постоянный тест `AnatomyRangeTests` в EditMode Visual. Новый клип или поза принимаются, только если аудит не показывает сустава за пределом, растянутой кости и прохода меша сквозь тело.
- Поправки, зависящие от кадра, решай для всего клипа сразу и ограничивай скачок между соседними кадрами. Отдельные решения по кадрам дают рывки.
- Проверяй обхват и угол рукояти на ключевых кадрах и между ними. Unity интерполирует кости по отдельности, поэтому проверку повторяй на импортированном клипе и на стыках состояний.
- Поза меняет бой. После правки движения проверь в Play, когда и в какую зону попадает каждый удар и с какой дистанции начинается атака с выпадом.
- Проверяй объект в той сцене, которую загружает игрок. Builder может хранить в сцене собственную копию визуала: клипы обновятся по ссылке, а меши останутся старыми. После пересборки префаба пересобери такие сцены и сверь число рендереров.

