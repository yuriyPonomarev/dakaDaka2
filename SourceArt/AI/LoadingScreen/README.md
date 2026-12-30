# DakaDaka · Хранитель углей

Экран загрузки, версия 1. Два самостоятельных PNG в RGB, 1672 × 941 пиксель. Готовы к просмотру. В игру не подключены.

- [Макет](DakaDaka-EmberKeeper-Loading.png) показывает заголовок, русскую надпись и пример заполнения шкалы. Восьмилучевая звезда повторяется на застёжке, щите, знамени и под заголовком.
- [Фон](DakaDaka-EmberKeeper-Background.png) оставляет тёмными места для названия и шкалы. Это отдельная генеративная правка. Фактура камня и ткани немного отличается от макета.

## Ориентиры и проверка

[Визуальная библия 2.2](../../../Docs/AI-Pipeline/VISUAL_STYLE.md) и [окружение крипты 2](../../../Docs/Art/ENVIRONMENT_STYLE.md). Камера на галерее, справа поясной портрет, слева в глубине воин и лучник. Композиция и поза для этой иллюстрации выбраны отдельно. При просмотре обоих изображений проверены силуэт капюшона, подвес курильницы, тёплый свет на кости и холодный луч над лестницей. На макете читаются DAKADAKA и ЗАГРУЗКА. На фоне нет шкалы и текста.

- [Неф](../../../Docs/Art/References/Environment/CryptMasonry-nave.png) задаёт форму арок и столбов, тёплый свет и холодное окно. SHA-256 `19F6C737F0D3AD85434944E746E6B4AA91B69E5554499463AB7CAEF7351EB119`.
- [Хранитель углей](../../../Docs/Art/Concepts/Skeletons/Turnarounds-v2/01-ember-keeper.png) задаёт пропорции черепа, охристую пелерину, застёжку, крюк и курильницу. SHA-256 `625895E887E5C2BAF975B3CB57C2E04F353542E85D91818E3E57AA6CE7D2E780`.
- [Лобби](../../../Assets/Emberdelve/ECS/UI/LobbyScreenView.cs) и [оформление интерфейса](../../../Assets/Emberdelve/ECS/UI/DungeonUiStyle.cs) задают написание названия и ориентир для рисунка букв.

## Генерация

Встроенный OpenAI image_gen, непрозрачный фон. Версия модели не указана инструментом. Первый запрос использовал оба изображения проекта в указанном выше порядке. Второй использовал только готовый макет.

### Макет

`exec-146f778c-6618-4517-be8c-0fd0025ec5f7.png` · SHA-256 `EBA74F45F098F70E4A10B1468AD76B2BA15BCC8F841AA846105CC59E6D10152A`

```text
Use case: compositing / stylized-concept. Transform the supplied DakaDaka game artwork into a single, beautifully art-directed, widescreen 16:9 PC loading screen. Full bleed landscape 2048 × 1152, one uninterrupted cinematic illustration with its final clean UI. Adapt image 1, our dungeon nave, into the scene seen from its side gallery. Repose a single instance of the Ember Keeper from image 2 in this environment. Preserve its distinctive illustrated, realistically proportioned, faceted low-poly shapes and design, including the staff and the specific cowl. Remove the studio background and all repeated turnaround views.

Tell a story with light and scale. The moment the raiders realize the crypt is guarded. Deep on the LEFT, two small but unmistakable human adventurers (a helmeted swordsman with a round shield and a hooded archer with a bow) are carefully descending broad stone steps, black silhouettes edged by one shaft of dusty cold blue-green moonlight falling from the high lancet grille. They are looking toward the guardian. A single tiny torch reveals one edge of the shield. Receding rhythm of thick, chamfered wedge stone arches, square block piers, deep galleries, one faded oxblood hanging banner with the gold eight-spoked star from image 1. Catch just a few facets of damp flagstones in the reflected light. Evoke scale and air. Keep the upper left in deep restful charcoal darkness, integrated shadow of the vaulted ceiling behind the wordmark.

Dominating the RIGHT third in the immediate foreground, a very striking, cropped waist-up three-quarter portrait of our Ember Keeper, turned toward the left, its skull slightly bowed to peer down the stairs. Hollow black sockets, angular aged ivory bone with several missing teeth, torn ochre mantle and charcoal hood, circular spoked bronze clasp, visible rib arches, dark leather gauntlet gripping the upright shaft of the crook firmly. The hooked iron staff rises IN FRONT of him, just right of frame center, suspending the perforated bronze censer on three little chains. Its bowl of glowing red-orange coals is at the level of his jaw, separated clearly from his skull. Its fire casts a delicious bright amber raking light up across just the near cheekbone, hood, brass, fingers and a few robe folds. A few calligraphic drifting sparks in the gap between the two sides. Lost edges melt into deep shadows at right and bottom. Give the skull and fiery censer exceptional designed graphic clarity, the unmistakable main focal point. Sinister stillness.

Finish like a hand-painted premium dark fantasy game illustration of real faceted 3D forms. Visible broad angular planes, exquisite restrained brushwork, tactile worn linen and cast metal, sculptural silhouette, luminous edge highlights, deep velvety umbers against smoky desaturated petrol blue, rich middle values, carefully grouped detail, quiet darkness. No photorealism, no chibi, no neon eyes, no busy fantasy filigree.

Typography is part of the finished screen. Set exactly “DAKADAKA” in ONE uninterrupted line, eight uppercase Latin letters, in the dark upper left quadrant, with generous top and left padding, occupying about 38 percent of the canvas width. Strong beautifully spaced elegant ancient Roman wedge-serif capitals akin to Cinzel, with a lightly worn pale antique gold foil finish and sharp incised terminals. A delicate, small custom eight-point compass star motif between two tapered gilt rules directly below the title, referencing the cloak clasp. Nothing else near the title. Bottom 12 percent fades gently into near-black. Precisely centered near bottom set exactly “ЗАГРУЗКА” in small, legible, tracked warm ivory Cyrillic serif capitals. Just beneath that, with 5 percent lower safe margin, a single long, very fine antique brass loading track across about 76 percent of the screen width, with tiny diamond end stops, slender ember-gold fill two thirds across that terminates in one bright spark. Elegant and restrained. No numbers. Only those two words. No outer border, no decorative corners, no gameplay HUD, no additional labels, no watermark, no mockup device or letterboxing.
```

### Фон

`exec-3b1ad6e1-a11f-4321-b2f7-46d94ab10577.png` · SHA-256 `DFB91D0A0F9C7F21462AC5FD653DF1448013B510A4D92356C577BDE536FDBBE9`

```text
Use case: precise-object-edit. Make a clean background plate for this exact DakaDaka loading screen. Remove only the superimposed UI: erase the “DAKADAKA” gold wordmark, the thin gold lines and the star immediately below that wordmark in the upper left, and the Cyrillic loading label and the entire thin loading gauge with both end diamonds and the spark at the very bottom. Seamlessly restore ONLY the deep shadow of the vaulted ceiling and the very dark floor vignette that are behind those overlays. Maintain natural dark negative space in those two areas so we can overlay our real UI. Preserve the rest of the artwork as precisely as possible, including the character's exact face, pose, hand positions, hook and censer, the light, craft, textures, the pair of adventurers with the torch in the blue shaft, characteristic star on shield, banner and clasp, all scenery and the framing and aspect. No new elements, no text, no lines, no watermark, no resizing, no zoom, no relighting. One full bleed landscape 16:9 image.
```
