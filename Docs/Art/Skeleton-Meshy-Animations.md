# Анимации Meshy для скелетов крипты

Подборка для [чистого скелета v4](../../SourceArt/Original/BellKeeper/Skeleton-v4-Unarmed.glb), [десяти концептов](Concepts/Skeletons/Crypt-Roster-v1/README.md) и Звонаря. Проверено 29 ноября 2026. Всего **268 ID** двуногих персонажей, включая 31 вариантов на месте. Карточки и GIF показывают манекен Meshy. Посадку движения на скелете v4 ещё предстоит проверить.

## Доступ в веб-редакторе

В Animate добавление доступного пресета расходует 0 кредитов. В общей библиотеке Meshy указывает 149 бесплатных анимаций, включая движения для четвероногих. Для применения клипов с отметкой Pro нужна подписка. API тарифицируется отдельно — 5 кредитов за авториг и 3 за действие. [Веб-редактор](https://docs.meshy.ai/en/webapp/guides/animate) · [Каталог](https://www.meshy.ai/animation-library) · [Тарифы API](https://docs.meshy.ai/en/api/pricing)

В этой подборке **14 Free** и **219 Pro** подтверждены в карточках самих движений. Ещё у 35 ID тариф не подтверждён. Версии на месте имеют собственный ID и проверяются отдельно. На странице движения можно повернуть камеру и прокрутить анимацию по кадрам.

## Что открыть первым на Free

| Состояние | Движения |
|---|---|
| Сон склепа → пробуждение → тревога | [Idle](https://www.meshy.ai/animation-library/daily-actions/idle/idle) · [Arise](https://www.meshy.ai/animation-library/daily-actions/looking-around/arise) · [Alert](https://www.meshy.ai/animation-library/daily-actions/looking-around/alert) |
| Патруль тяжёлого и шаткого скелетов | [Slow Orc Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/slow-orc-walk) · [Unsteady Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/unsteady-walk) |
| Обычный шаг и преследование | [Casual Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/casual-walk) · [Run 3](https://www.meshy.ai/animation-library/walk-and-run/running/run-03) · [Run Fast](https://www.meshy.ai/animation-library/walk-and-run/running/run-fast) |
| Атака, серия, сильная реакция и смерть | [Attack](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/attack) · [Triple Combo Attack](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/triple-combo-attack) · [BeHit FlyUp](https://www.meshy.ai/animation-library/fighting/getting-hit/be-hit-fly-up) · [Dead](https://www.meshy.ai/animation-library/fighting/dying/dead) |
| Альтернативные жесты для примерки | [Skill 1](https://www.meshy.ai/animation-library/body-movements/acting/skill-01) · [Skill 3](https://www.meshy.ai/animation-library/body-movements/acting/skill-03) |

## Подбор по персонажам

Цифры соответствуют ID в таблицах ниже. Ожидание, тревога, реакция на попадание и смерть нужны всему семейству. Здесь указаны движения, по которым легче всего отличить одну роль от другой.

| Персонаж | Первая примерка | Что сверять на нашей модели |
|---|---|---|
| Хранитель углей | 125, 126, 129–137, 337 | Вес жаровни остаётся в руке с посохом, жест заклинания читается свободной кистью. 337 — возможная основа для осмотра. |
| Счетовод душ | 17, 19, 130, 133, 310, 314 | Одна рука держит складень раскрытым, второй рукой можно дать знак. Сверить, какая кисть занята в каждом клипе. |
| Рыцарь нарушенной клятвы | 219, 242, 221, 149, 546 | 219 — удар правой рукой для нашей версии. 149 — явно двуручное парирование. 242 и 221 — кандидаты на тяжёлый удар, тип хвата проверить. Стойку с мечом на плече сверить с принятой анимацией. |
| Сабельник переправы | 97, 219, 90, 93, 147 | Сравнить направление дуги и то, с каким движением удобно связать выпад и отход. |
| Тихий ключник | 559, 523–526, 240, 285–289 | Подобрать тихий проход и жест у двери. Для короткого клинка проверить амплитуду 240. |
| Вдова склепа | 91, 93, 156, 158, 384, 404 | Проверить низкую стойку и независимое движение крюка и кинжала. |
| Склепный клепальщик | 85, 237, 335, 389 | Взять за основу короткий замах рабочей руки. Под размер короткого молотка потребуется проверить хват. |
| Гробовой молотник | 128, 127, 551, 382 | Сначала сравнить тяжёлый боковой замах и удар в землю. Для шага с опущенным молотом проверить положение обеих кистей. |
| Тисовый дозорный | 224–228, 230, 231, 150 | Стрельба с места, прицеливание на ходу, реакция с луком. Для поясного колчана проверить путь кисти к стреле. |
| Лучник соляных топей | 222, 223, 229, 258, 545, 547 | Извлечение из-за спины согласуется с местом колчана. Сравнить низкую стойку и две версии отхода. |
| Звонарь | 119, 123, 551, 552, 389 | Сравнить перенос веса и раскачивание занятой руки. Для самого звона понадобится привязать кисть к дужке и задать движение колокола. |

## Как сравнивать на общем риге

Сначала посмотреть рядом 119 и 123 на одном ракурсе в полный рост. В профиль проверить разгибание ноги и длительность опоры, спереди — асимметрию шага. Для оружейных клипов примерить предмет по месту хвата и проверить запястье, просвет у черепа и кирасы, контакт стопы при смене направления. Для состояния после смерти проверить последнюю позу 8 и удержание в движке.

## Каталог

Название открывает карточку Meshy, если она подтверждена. GIF ведёт прямо к предпросмотру из библиотеки. Варианты *на месте* подходят для проверки перемещения, которым управляет игровой контроллер.

### Ожидание, пробуждение и тревога (33)

| ID | Движение | Веб-доступ | Превью |
|---:|---|---|---|
| 0 | [Idle](https://www.meshy.ai/animation-library/daily-actions/idle/idle) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle.gif) |
| 11 | [Idle 1](https://www.meshy.ai/animation-library/daily-actions/idle/idle-02) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_02.gif) |
| 12 | [Idle 2](https://www.meshy.ai/animation-library/daily-actions/idle/idle-03) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_03.gif) |
| 243 | [Idle 3](https://www.meshy.ai/animation-library/daily-actions/idle/idle-3) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_3.gif) |
| 244 | Idle 4 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_4.gif) |
| 245 | [Idle 5](https://www.meshy.ai/animation-library/daily-actions/idle/idle-5) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_5.gif) |
| 246 | Idle 6 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_6.gif) |
| 247 | Idle 7 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_7.gif) |
| 248 | Idle 8 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_8.gif) |
| 249 | Idle 9 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_9.gif) |
| 250 | [Idle 10](https://www.meshy.ai/animation-library/daily-actions/idle/idle-10) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_10.gif) |
| 251 | [Idle 11](https://www.meshy.ai/animation-library/daily-actions/idle/idle-11) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_11.gif) |
| 252 | [Idle 12](https://www.meshy.ai/animation-library/daily-actions/idle/idle-12) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_12.gif) |
| 253 | Idle 13 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_13.gif) |
| 254 | Idle 14 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_14.gif) |
| 599 | Idle 15 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_15.gif) |
| 2 | [Alert](https://www.meshy.ai/animation-library/daily-actions/looking-around/alert) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Alert.gif) |
| 3 | [Arise](https://www.meshy.ai/animation-library/daily-actions/looking-around/arise) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Arise.gif) |
| 47 | [Listening Gesture](https://www.meshy.ai/animation-library/daily-actions/interacting/listening-gesture) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Listening_Gesture.gif) |
| 89 | [Combat Idle](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/combat-stance) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Combat_Stance.gif) |
| 377 | [Relax Arms, Then Strike Battle Pose](https://www.meshy.ai/animation-library/body-movements/acting/relax-arms-then-strike-battle-pose) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Relax_arms_then_strike_battle_pose.gif) |
| 386 | [Zombie Scream](https://www.meshy.ai/animation-library/body-movements/acting/zombie-scream) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Zombie_Scream.gif) |
| 336 | [Long Breathe and Look Around](https://www.meshy.ai/animation-library/daily-actions/looking-around/long-breathe-and-look-around) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Long_Breathe_and_Look_Around.gif) |
| 338 | [Short Breathe and Look Around](https://www.meshy.ai/animation-library/daily-actions/looking-around/short-breathe-and-look-around) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Short_Breathe_and_Look_Around.gif) |
| 339 | [Walking Scan with Sudden Look Back](https://www.meshy.ai/animation-library/daily-actions/looking-around/walking-scan-with-sudden-look-back) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walking_Scan_with_Sudden_Look_Back.gif) |
| 341 | [Walk Slowly and Look Around](https://www.meshy.ai/animation-library/daily-actions/looking-around/walk-slowly-and-look-around) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Slowly_and_Look_Around.gif) |
| 38 | [Dozing Elderly](https://www.meshy.ai/animation-library/daily-actions/idle/dozing-elderly) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Dozing_Elderly.gif) |
| 32 | [Chair Sit Idle Female](https://www.meshy.ai/animation-library/daily-actions/idle/chair-sit-idle-f) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Chair_Sit_Idle_F.gif) |
| 33 | [Chair Sit Idle Male](https://www.meshy.ai/animation-library/daily-actions/idle/chair-sit-idle-m) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Chair_Sit_Idle_M.gif) |
| 52 | [Sit to Stand Transition Female](https://www.meshy.ai/animation-library/daily-actions/transitioning/sit-to-stand-transition-f) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sit_to_Stand_Transition_F.gif) |
| 53 | [Sit to Stand Transition Male](https://www.meshy.ai/animation-library/daily-actions/transitioning/sit-to-stand-transition-m) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sit_to_Stand_Transition_M.gif) |
| 57 | [Stand to Sit Transition Male](https://www.meshy.ai/animation-library/daily-actions/transitioning/stand-to-sit-transition-m) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Stand_to_Sit_Transition_M.gif) |
| 60 | [Walk to Sit](https://www.meshy.ai/animation-library/daily-actions/transitioning/walk-to-sit) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_to_Sit.gif) |

### Походка нежити и преследование (28)

| ID | Движение | Веб-доступ | Превью |
|---:|---|---|---|
| 119 | [Slow Orc Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/slow-orc-walk) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Slow_Orc_Walk.gif) |
| 112 | [Frankenstein Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/monster-walk) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Monster_Walk.gif) |
| 113 | [Mummy Stagger](https://www.meshy.ai/animation-library/body-movements/acting/mummy-stagger) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Mummy_Stagger.gif) |
| 123 | [Unsteady Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/unsteady-walk) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Unsteady_Walk.gif) |
| 111 | [Injured Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/injured-walk) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Injured_Walk.gif) |
| 553 | [Elderly Shaky Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/elderly-shaky-walk) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Elderly_Shaky_Walk.gif) |
| 555 | [Limping Walk 1](https://www.meshy.ai/animation-library/walk-and-run/walking/limping-walk-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Limping_Walk_1.gif) |
| 556 | Limping Walk 2 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Limping_Walk_2.gif) |
| 557 | Limping Walk 3 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Limping_Walk_3.gif) |
| 558 | [Limping Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/limping-walk) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Limping_Walk.gif) |
| 562 | [Stumble Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/stumble-walk) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Stumble_Walk.gif) |
| 540 | Injured Walk Backward | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Injured_Walk_Backward.gif) |
| 543 | [Step Back](https://www.meshy.ai/animation-library/walk-and-run/walking/step-back) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Step_Back.gif) |
| 544 | [Walk Backward](https://www.meshy.ai/animation-library/walk-and-run/walking/walk-backward) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Backward.gif) |
| 20 | [Walk Fight Back](https://www.meshy.ai/animation-library/walk-and-run/walking/walk-fight-back) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Fight_Back.gif) |
| 21 | [Walk Fight Forward](https://www.meshy.ai/animation-library/walk-and-run/walking/walk-fight-forward) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Fight_Forward.gif) |
| 9 | [ForwardLeft Run Fight](https://www.meshy.ai/animation-library/fighting/transitioning/forward-left-run-fight) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/ForwardLeft_Run_Fight.gif) |
| 10 | [ForwardRight Run Fight](https://www.meshy.ai/animation-library/fighting/transitioning/forward-right-run-fight) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/ForwardRight_Run_Fight.gif) |
| 5 | [BackLeft Run](https://www.meshy.ai/animation-library/walk-and-run/running/back-left-run) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/BackLeft_run.gif) |
| 6 | BackRight Run | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/BackRight_Run.gif) |
| 14 | [Run 2](https://www.meshy.ai/animation-library/walk-and-run/running/run-02) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Run_02.gif) |
| 16 | [Run Fast](https://www.meshy.ai/animation-library/walk-and-run/running/run-fast) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/RunFast.gif) |
| 510 | [Standard Forward Charge](https://www.meshy.ai/animation-library/walk-and-run/running/standard-forward-charge) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Standard_Forward_Charge.gif) |
| 531 | [Sprint and Sudden Stop](https://www.meshy.ai/animation-library/walk-and-run/running/sprint-and-sudden-stop) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sprint_and_Sudden_Stop.gif) |
| 116 | [Run to Walk Transition](https://www.meshy.ai/animation-library/walk-and-run/walking/run-to-walk-transition) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Run_to_Walk_Transition.gif) |
| 30 | [Casual Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/casual-walk) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Casual_Walk.gif) |
| 15 | [Run 3](https://www.meshy.ai/animation-library/walk-and-run/running/run-03) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Run_03.gif) |
| 115 | [Quick Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/quick-walk) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Quick_Walk.gif) |

### Повороты и смена направления (11)

| ID | Движение | Веб-доступ | Превью |
|---:|---|---|---|
| 571 | [Run Turn Left](https://www.meshy.ai/animation-library/walk-and-run/turning-around/run-turn-left) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Run_Turn_Left.gif) |
| 572 | [Walk Turn Left](https://www.meshy.ai/animation-library/walk-and-run/turning-around/walk-turn-left) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Turn_Left.gif) |
| 574 | [Walk Turn Left with Weapon](https://www.meshy.ai/animation-library/walk-and-run/turning-around/walk-turn-left-with-weapon) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Turn_Left_with_Weapon.gif) |
| 575 | [Combat Idle Turn Left](https://www.meshy.ai/animation-library/walk-and-run/turning-around/combat-idle-turn-left) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Combat_Idle_Turn_Left.gif) |
| 576 | [Idle Turn Left](https://www.meshy.ai/animation-library/walk-and-run/turning-around/idle-turn-left) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_Turn_Left.gif) |
| 577 | [Idle Step Turn Left](https://www.meshy.ai/animation-library/walk-and-run/turning-around/idle-step-turn-left) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_Step_Turn_Left.gif) |
| 581 | [Run Sharp Turn Right](https://www.meshy.ai/animation-library/walk-and-run/turning-around/run-sharp-turn-right) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Run_Sharp_Turn_Right.gif) |
| 582 | [Run Turn Right](https://www.meshy.ai/animation-library/walk-and-run/turning-around/run-turn-right) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Run_Turn_Right.gif) |
| 583 | [Walk Turn Right](https://www.meshy.ai/animation-library/walk-and-run/turning-around/walk-turn-right) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Turn_Right.gif) |
| 586 | [Idle Turn Right](https://www.meshy.ai/animation-library/walk-and-run/turning-around/idle-turn-right) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_Turn_Right.gif) |
| 589 | [Alert Quick Turn Right](https://www.meshy.ai/animation-library/walk-and-run/turning-around/alert-quick-turn-right) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Alert_Quick_Turn_Right.gif) |

### Урон, падение и смерть (23)

| ID | Движение | Веб-доступ | Превью |
|---:|---|---|---|
| 7 | [BeHit FlyUp](https://www.meshy.ai/animation-library/fighting/getting-hit/be-hit-fly-up) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/BeHit_FlyUp.gif) |
| 171 | [Hit Reaction to Waist](https://www.meshy.ai/animation-library/fighting/transitioning/hit-reaction-to-waist) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Hit_Reaction_to_Waist.gif) |
| 172 | [Electrocution Reaction](https://www.meshy.ai/animation-library/fighting/getting-hit/electrocution-reaction) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Electrocution_Reaction.gif) |
| 174 | [Face Punch Reaction](https://www.meshy.ai/animation-library/fighting/getting-hit/face-punch-reaction) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Face_Punch_Reaction.gif) |
| 175 | [Face Punch Reaction 1](https://www.meshy.ai/animation-library/fighting/getting-hit/face-punch-reaction-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Face_Punch_Reaction_1.gif) |
| 176 | [Face Punch Reaction 2](https://www.meshy.ai/animation-library/fighting/getting-hit/face-punch-reaction-2) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Face_Punch_Reaction_2.gif) |
| 178 | [Hit Reaction](https://www.meshy.ai/animation-library/fighting/getting-hit/hit-reaction) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Hit_Reaction.gif) |
| 179 | [Hit Reaction 1](https://www.meshy.ai/animation-library/fighting/getting-hit/hit-reaction-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Hit_Reaction_1.gif) |
| 181 | [Electrocuted Fall](https://www.meshy.ai/animation-library/fighting/dying/electrocuted-fall) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Electrocuted_Fall.gif) |
| 187 | [Knock Down](https://www.meshy.ai/animation-library/fighting/dying/knock-down) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Knock_Down.gif) |
| 188 | [Fall Dead from Abdominal Injury](https://www.meshy.ai/animation-library/fighting/dying/fall-dead-from-abdominal-injury) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Fall_Dead_from_Abdominal_Injury.gif) |
| 189 | [Dying Backwards](https://www.meshy.ai/animation-library/fighting/dying/dying-backwards) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/dying_backwards.gif) |
| 190 | [Knock Down 1](https://www.meshy.ai/animation-library/fighting/dying/knock-down-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Knock_Down_1.gif) |
| 8 | [Dead](https://www.meshy.ai/animation-library/fighting/dying/dead) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Dead.gif) |
| 366 | [Falling Down](https://www.meshy.ai/animation-library/daily-actions/transitioning/falling-down) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/falling_down.gif) |
| 370 | [Stand to Side Lying](https://www.meshy.ai/animation-library/daily-actions/transitioning/stand-to-side-lying) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Stand_To_Side_Lying.gif) |
| 391 | [Head Hold in Pain](https://www.meshy.ai/animation-library/body-movements/acting/head-hold-in-pain) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Head_Hold_in_Pain.gif) |
| 416 | [Hit in Back While Running](https://www.meshy.ai/animation-library/body-movements/acting/hit-in-back-while-running) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Hit_in_Back_While_Running.gif) |
| 490 | [Fall Down](https://www.meshy.ai/animation-library/body-movements/hangingfrom-ledge/fall-down) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Fall_Down.gif) |
| 502 | [Fall 1](https://www.meshy.ai/animation-library/body-movements/falling-freely/fall1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Fall1.gif) |
| 503 | [Fall 2](https://www.meshy.ai/animation-library/body-movements/falling-freely/fall2) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Fall2.gif) |
| 504 | [Fall 3](https://www.meshy.ai/animation-library/body-movements/falling-freely/fall3) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Fall3.gif) |
| 505 | [Fall 4](https://www.meshy.ai/animation-library/body-movements/falling-freely/fall4) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Fall4.gif) |

### Защита и уклонения (29)

| ID | Движение | Веб-доступ | Превью |
|---:|---|---|---|
| 138 | [Block1](https://www.meshy.ai/animation-library/fighting/blocking/block1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Block1.gif) |
| 139 | [Block2](https://www.meshy.ai/animation-library/fighting/blocking/block2) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Block2.gif) |
| 140 | Block3 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Block3.gif) |
| 141 | [Block4](https://www.meshy.ai/animation-library/fighting/blocking/block4) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Block4.gif) |
| 142 | [Block5](https://www.meshy.ai/animation-library/fighting/blocking/block5) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Block5.gif) |
| 143 | [Block6](https://www.meshy.ai/animation-library/fighting/blocking/block6) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Block6.gif) |
| 144 | [Block8](https://www.meshy.ai/animation-library/fighting/blocking/block8) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Block8.gif) |
| 145 | [Block9](https://www.meshy.ai/animation-library/fighting/blocking/block9) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Block9.gif) |
| 146 | [Block10](https://www.meshy.ai/animation-library/fighting/blocking/block10) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Block10.gif) |
| 147 | [Sword Parry](https://www.meshy.ai/animation-library/fighting/blocking/sword-parry) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sword_Parry.gif) |
| 148 | [Sword Parry Backward](https://www.meshy.ai/animation-library/fighting/blocking/sword-parry-backward) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sword_Parry_Backward.gif) |
| 149 | [Two-handed Parry](https://www.meshy.ai/animation-library/fighting/blocking/two-handed-parry) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Two_Handed_Parry.gif) |
| 151 | [Sword Parry Backward 1](https://www.meshy.ai/animation-library/fighting/blocking/sword-parry-backward-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sword_Parry_Backward_1.gif) |
| 152 | Sword Parry Backward 2 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sword_Parry_Backward_2.gif) |
| 153 | Sword Parry Backward 3 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sword_Parry_Backward_3.gif) |
| 154 | [Sword Parry Backward 4](https://www.meshy.ai/animation-library/fighting/blocking/sword-parry-backward-4) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sword_Parry_Backward_4.gif) |
| 155 | [Sword Parry Backward 5](https://www.meshy.ai/animation-library/fighting/blocking/sword-parry-backward-5) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sword_Parry_Backward_5.gif) |
| 156 | [Stand Dodge](https://www.meshy.ai/animation-library/fighting/transitioning/stand-dodge) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Stand_Dodge.gif) |
| 157 | [Stand Dodge 1](https://www.meshy.ai/animation-library/fighting/transitioning/stand-dodge-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Stand_Dodge_1.gif) |
| 158 | [Roll Dodge](https://www.meshy.ai/animation-library/fighting/transitioning/roll-dodge) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Roll_Dodge.gif) |
| 159 | [Roll Dodge 1](https://www.meshy.ai/animation-library/fighting/transitioning/roll-dodge-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Roll_Dodge_1.gif) |
| 160 | [Roll Dodge 2](https://www.meshy.ai/animation-library/fighting/transitioning/roll-dodge-2) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Roll_Dodge_2.gif) |
| 161 | Roll Dodge 3 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Roll_Dodge_3.gif) |
| 162 | [Stand Dodge 2](https://www.meshy.ai/animation-library/fighting/transitioning/stand-dodge-2) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Stand_Dodge_2.gif) |
| 163 | [Roll Dodge 4](https://www.meshy.ai/animation-library/fighting/transitioning/roll-dodge-4) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Roll_Dodge_4.gif) |
| 164 | [Stand Dodge 3](https://www.meshy.ai/animation-library/fighting/transitioning/stand-dodge-3) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Stand_Dodge_3.gif) |
| 384 | [Quick Step and Spin Dodge](https://www.meshy.ai/animation-library/body-movements/acting/quick-step-and-spin-dodge) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Quick_Step_and_Spin_Dodge.gif) |
| 404 | [Crouch and Step Back](https://www.meshy.ai/animation-library/body-movements/acting/crouch-and-step-back) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Crouch_and_Step_Back.gif) |
| 468 | [Back Jump](https://www.meshy.ai/animation-library/body-movements/jumping/back-jump) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Back_Jump.gif) |

### Мечи, сабля, кинжал и парное оружие (20)

| ID | Движение | Веб-доступ | Превью |
|---:|---|---|---|
| 4 | [Attack](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/attack) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Attack.gif) |
| 219 | [Right-hand Sword Slash](https://www.meshy.ai/animation-library/fighting/punching/right-hand-sword-slash) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Right_Hand_Sword_Slash.gif) |
| 97 | [Left Slash](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/left-slash) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Left_Slash.gif) |
| 240 | [Thrust Slash](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/thrust-slash) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Thrust_Slash.gif) |
| 221 | [Charged Upward Slash](https://www.meshy.ai/animation-library/fighting/punching/charged-upward-slash) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Charged_Upward_Slash.gif) |
| 242 | [Charged Slash](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/charged-slash) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Charged_Slash.gif) |
| 91 | [Double Blade Spin](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/double-blade-spin) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Double_Blade_Spin.gif) |
| 90 | [Counterstrike](https://www.meshy.ai/animation-library/fighting/punching/counterstrike) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Counterstrike.gif) |
| 93 | [Dodge and Counter](https://www.meshy.ai/animation-library/fighting/punching/dodge-and-counter) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Dodge_and_Counter.gif) |
| 92 | [Double Combo Attack](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/double-combo-attack) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Double_Combo_Attack.gif) |
| 105 | [Triple Combo Attack](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/triple-combo-attack) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Triple_Combo_Attack.gif) |
| 199 | [Weapon Combo](https://www.meshy.ai/animation-library/fighting/punching/weapon-combo) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Weapon_Combo.gif) |
| 202 | Weapon Combo 1 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Weapon_Combo_1.gif) |
| 241 | [Weapon Combo 2](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/weapon-combo-2) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Weapon_Combo_2.gif) |
| 99 | [Reaping Swing](https://www.meshy.ai/animation-library/fighting/transitioning/reaping-swing) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Reaping_Swing.gif) |
| 101 | [Sword Shout](https://www.meshy.ai/animation-library/body-movements/acting/sword-shout) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sword_Shout.gif) |
| 102 | [Sword Judgment](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/sword-judgment) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sword_Judgment.gif) |
| 546 | [Walk Backward with Sword](https://www.meshy.ai/animation-library/walk-and-run/walking/walk-backward-with-sword) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Backward_with_Sword.gif) |
| 334 | [Lower Weapon, Look, Raise](https://www.meshy.ai/animation-library/daily-actions/looking-around/lower-weapon-look-raise) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Lower_Weapon_Look_Raise.gif) |
| 86 | [Jump Attack](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/basic-jump) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Basic_Jump.gif) |

### Тяжёлое оружие и щит (11)

| ID | Движение | Веб-доступ | Превью |
|---:|---|---|---|
| 85 | [Axe Stance](https://www.meshy.ai/animation-library/fighting/transitioning/axe-stance) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Axe_Stance.gif) |
| 127 | [Charged Ground Slam](https://www.meshy.ai/animation-library/fighting/casting-spell/charged-ground-slam) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Charged_Ground_Slam.gif) |
| 128 | [Heavy Hammer Swing](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/heavy-hammer-swing) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Heavy_Hammer_Swing.gif) |
| 237 | [Charged Axe Chop](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/charged-axe-chop) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Charged_Axe_Chop.gif) |
| 238 | [Axe Spin Attack](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/axe-spin-attack) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Axe_Spin_Attack.gif) |
| 335 | [Axe Breathe and Look Around](https://www.meshy.ai/animation-library/daily-actions/looking-around/axe-breathe-and-look-around) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Axe_Breathe_and_Look_Around.gif) |
| 382 | [Jump and Slam Back Down](https://www.meshy.ai/animation-library/body-movements/acting/jump-and-slam-back-down) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Jump_and_Slam_Back_Down.gif) |
| 220 | [Shield Push Left](https://www.meshy.ai/animation-library/fighting/punching/shield-push-left) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Shield_Push_Left.gif) |
| 548 | [Walk Backward with Sword & Shield](https://www.meshy.ai/animation-library/walk-and-run/walking/walk-backward-with-sword-shield) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Backward_with_Sword_Shield.gif) |
| 580 | [Sword and Shield Alert Turn Left](https://www.meshy.ai/animation-library/walk-and-run/turning-around/sword-and-shield-alert-turn-left) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sword_and_Shield_Alert_Turn_Left.gif) |
| 590 | [Sword and Shield Alert Turn Right](https://www.meshy.ai/animation-library/walk-and-run/turning-around/sword-and-shield-alert-turn-right) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sword_and_Shield_Alert_Turn_Right.gif) |

### Луки, колчаны и поиск цели (15)

| ID | Движение | Веб-доступ | Превью |
|---:|---|---|---|
| 224 | [Archery Shot](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/archery-shot) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Archery_Shot.gif) |
| 225 | [Archery Shot 1](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/archery-shot-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Archery_Shot_1.gif) |
| 226 | [Archery Shot 2](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/archery-shot-2) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Archery_Shot_2.gif) |
| 227 | [Archery Shot 3](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/archery-shot-3) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Archery_Shot_3.gif) |
| 222 | [Draw and Shoot from Back](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/draw-and-shoot-from-back) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Draw_and_Shoot_from_Back.gif) |
| 223 | [Draw and Shoot from Back 1](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/draw-and-shoot-from-back-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Draw_and_Shoot_from_Back_1.gif) |
| 229 | [Draw and Shoot from Back 2](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/draw-and-shoot-from-back-2) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Draw_and_Shoot_from_Back_2.gif) |
| 228 | [Walk Forward with Bow Aimed](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/walk-forward-with-bow-aimed) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Forward_with_Bow_Aimed.gif) |
| 230 | [Walk Backward with Bow Aimed](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/walk-backward-with-bow-aimed) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Backward_with_Bow_Aimed.gif) |
| 231 | [Archery Aim with Lateral Scan](https://www.meshy.ai/animation-library/fighting/attackingwith-weapon/archery-aim-with-lateral-scan) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Archery_Aim_with_Lateral_Scan.gif) |
| 150 | [Hit Reaction with Bow](https://www.meshy.ai/animation-library/fighting/blocking/hit-reaction-with-bow) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Hit_Reaction_with_Bow.gif) |
| 258 | [Crouchlookaroundbow](https://www.meshy.ai/animation-library/daily-actions/idle/crouch-look-around-bow) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/CrouchLookAroundBow.gif) |
| 514 | Female Bow Charge Left Hand | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Female_Bow_Charge_Left_Hand.gif) |
| 545 | [Walk Backward with Bow](https://www.meshy.ai/animation-library/walk-and-run/walking/walk-backward-with-bow) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Backward_with_Bow.gif) |
| 547 | Walk Backward with Bow 1 | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Backward_with_Bow_1.gif) |

### Магия и ритуалы (21)

| ID | Движение | Веб-доступ | Превью |
|---:|---|---|---|
| 125 | [Charged Spell Cast](https://www.meshy.ai/animation-library/fighting/casting-spell/charged-spell-cast) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Charged_Spell_Cast.gif) |
| 126 | [Charged Spell Cast 1](https://www.meshy.ai/animation-library/fighting/casting-spell/charged-spell-cast-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Charged_Spell_Cast_1.gif) |
| 129 | [Mage Spell Cast](https://www.meshy.ai/animation-library/fighting/casting-spell/mage-soell-cast) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/mage_soell_cast.gif) |
| 130 | [Mage Spell Cast 1](https://www.meshy.ai/animation-library/fighting/casting-spell/mage-soell-cast-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/mage_soell_cast_1.gif) |
| 131 | [Mage Spell Cast 2](https://www.meshy.ai/animation-library/fighting/casting-spell/mage-soell-cast-2) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/mage_soell_cast_2.gif) |
| 132 | [Mage Spell Cast 3](https://www.meshy.ai/animation-library/fighting/casting-spell/mage-soell-cast-3) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/mage_soell_cast_3.gif) |
| 133 | [Mage Spell Cast 4](https://www.meshy.ai/animation-library/fighting/casting-spell/mage-soell-cast-4) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/mage_soell_cast_4.gif) |
| 134 | [Mage Spell Cast 5](https://www.meshy.ai/animation-library/fighting/casting-spell/mage-soell-cast-5) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/mage_soell_cast_5.gif) |
| 135 | [Mage Spell Cast 6](https://www.meshy.ai/animation-library/fighting/casting-spell/mage-soell-cast-6) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/mage_soell_cast_6.gif) |
| 136 | [Mage Spell Cast 7](https://www.meshy.ai/animation-library/fighting/casting-spell/mage-soell-cast-7) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/mage_soell_cast_7.gif) |
| 137 | [Mage Spell Cast 8](https://www.meshy.ai/animation-library/fighting/casting-spell/mage-soell-cast-8) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/mage_soell_cast_8.gif) |
| 41 | [Formal Bow](https://www.meshy.ai/animation-library/daily-actions/interacting/formal-bow) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Formal_Bow.gif) |
| 310 | [Talk with Left Hand Raised](https://www.meshy.ai/animation-library/daily-actions/interacting/talk-with-left-hand-raised) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Talk_with_Left_Hand_Raised.gif) |
| 313 | [Talk with Hands Open](https://www.meshy.ai/animation-library/daily-actions/interacting/talk-with-hands-open) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Talk_with_Hands_Open.gif) |
| 314 | [Talk with Right Hand Open](https://www.meshy.ai/animation-library/daily-actions/interacting/talk-with-right-hand-open) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Talk_with_Right_Hand_Open.gif) |
| 362 | [Sit Cross-legged](https://www.meshy.ai/animation-library/daily-actions/transitioning/sit-cross-legged) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sit_Cross_Legged.gif) |
| 363 | [Sit Cross-legged on Floor](https://www.meshy.ai/animation-library/daily-actions/transitioning/sit-cross-legged-on-floor) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sit_Cross_Legged_on_Floor.gif) |
| 365 | [Kneel on One Knee and Stand](https://www.meshy.ai/animation-library/daily-actions/transitioning/kneel-on-one-knee-and-stand) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Kneel_on_One_Knee_and_Stand.gif) |
| 17 | [Skill 1](https://www.meshy.ai/animation-library/body-movements/acting/skill-01) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Skill_01.gif) |
| 18 | [Skill 2](https://www.meshy.ai/animation-library/body-movements/acting/skill-02) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Skill_02.gif) |
| 19 | [Skill 3](https://www.meshy.ai/animation-library/body-movements/acting/skill-03) | Free | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Skill_03.gif) |

### Скрытность, окружение и перенос предметов (32)

| ID | Движение | Веб-доступ | Превью |
|---:|---|---|---|
| 559 | [Sneaky Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/sneaky-walk) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sneaky_Walk.gif) |
| 523 | [Cautious Crouch Walk Backward](https://www.meshy.ai/animation-library/walk-and-run/crouch-walking/cautious-crouch-walk-backward) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Cautious_Crouch_Walk_Backward.gif) |
| 524 | [Cautious Crouch Walk Forward](https://www.meshy.ai/animation-library/walk-and-run/crouch-walking/cautious-crouch-walk-forward) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Cautious_Crouch_Walk_Forward.gif) |
| 525 | [Cautious Crouch Walk Left](https://www.meshy.ai/animation-library/walk-and-run/crouch-walking/cautious-crouch-walk-left) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Cautious_Crouch_Walk_Left.gif) |
| 526 | Cautious Crouch Walk Right | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Cautious_Crouch_Walk_Right.gif) |
| 520 | [Crouch Walk with Torch](https://www.meshy.ai/animation-library/walk-and-run/crouch-walking/crouch-walk-with-torch) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Crouch_Walk_with_Torch.gif) |
| 521 | [Crouch Walk Left with Torch](https://www.meshy.ai/animation-library/walk-and-run/crouch-walking/crouch-walk-left-with-torch) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Crouch_Walk_Left_with_Torch.gif) |
| 522 | [Crouch Walk Right with Torch](https://www.meshy.ai/animation-library/walk-and-run/crouch-walking/crouch-walk-right-with-torch) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Crouch_Walk_Right_with_Torch.gif) |
| 337 | [Torch Look Around](https://www.meshy.ai/animation-library/daily-actions/looking-around/torch-look-around) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Torch_Look_Around.gif) |
| 578 | [Idle Torch Turn Left](https://www.meshy.ai/animation-library/walk-and-run/turning-around/idle-torch-turn-left) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Idle_Torch_Turn_Left.gif) |
| 340 | [Crawl and Look Back](https://www.meshy.ai/animation-library/daily-actions/looking-around/crawl-and-look-back) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Crawl_and_Look_Back.gif) |
| 549 | [Crawl Backward](https://www.meshy.ai/animation-library/walk-and-run/walking/crawl-backward) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Crawl_Backward.gif) |
| 551 | [Carry Heavy Object Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/carry-heavy-object-walk) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Carry_Heavy_Object_Walk.gif) |
| 552 | [Carry Water Bucket Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/carry-water-bucket-walk) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Carry_Water_Bucket_Walk.gif) |
| 284 | [Collect Object](https://www.meshy.ai/animation-library/daily-actions/picking-up-item/collect-object) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Collect_Object.gif) |
| 276 | [Male Bend Over Pick Up](https://www.meshy.ai/animation-library/daily-actions/picking-up-item/male-bend-over-pick-up) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Male_Bend_Over_Pick_Up.gif) |
| 281 | [Female Bend Over Pick Up Inspect](https://www.meshy.ai/animation-library/daily-actions/picking-up-item/female-bend-over-pick-up-inspect) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Female_Bend_Over_Pick_Up_Inspect.gif) |
| 285 | [Open Door](https://www.meshy.ai/animation-library/daily-actions/interacting/open-door) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/open_door.gif) |
| 286 | [Open Door 1](https://www.meshy.ai/animation-library/daily-actions/interacting/open-door-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/open_door_1.gif) |
| 287 | [Open Door 2](https://www.meshy.ai/animation-library/daily-actions/interacting/open-door-2) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/open_door_2.gif) |
| 288 | [Open Door 3](https://www.meshy.ai/animation-library/daily-actions/interacting/open-door-3) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/open_door_3.gif) |
| 289 | [Open Door 4](https://www.meshy.ai/animation-library/daily-actions/interacting/open-door-4) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/open_door_4.gif) |
| 259 | [Step Forward and Push](https://www.meshy.ai/animation-library/daily-actions/pushing/step-forward-and-push) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Step_Forward_and_Push.gif) |
| 260 | [Push Forward and Stop](https://www.meshy.ai/animation-library/daily-actions/pushing/push-forward-and-stop) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Push_Forward_and_Stop.gif) |
| 261 | [Push and Walk Forward](https://www.meshy.ai/animation-library/daily-actions/pushing/push-and-walk-forward) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Push_and_Walk_Forward.gif) |
| 262 | [Crouch and Push Forward](https://www.meshy.ai/animation-library/daily-actions/pushing/crouch-and-push-forward) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Crouch_and_Push_Forward.gif) |
| 436 | [Ladder Mount Start](https://www.meshy.ai/animation-library/body-movements/climbing/ladder-mount-start) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Ladder_Mount_Start.gif) |
| 437 | [Slow Ladder Climb](https://www.meshy.ai/animation-library/body-movements/climbing/slow-ladder-climb) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Slow_Ladder_Climb.gif) |
| 438 | [Ladder Climb Loop](https://www.meshy.ai/animation-library/body-movements/climbing/ladder-climb-loop) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Ladder_Climb_Loop.gif) |
| 435 | [Ladder Climb Finish](https://www.meshy.ai/animation-library/body-movements/climbing/ladder-climb-finish) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Ladder_Climb_Finish.gif) |
| 441 | [Climb Stairs](https://www.meshy.ai/animation-library/body-movements/climbing/climb-stairs) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Climb_Stairs.gif) |
| 470 | [Jumping Down](https://www.meshy.ai/animation-library/body-movements/jumping/jumping-down) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Jumping_Down.gif) |

### Безоружные действия и сигналы (14)

| ID | Движение | Веб-доступ | Превью |
|---:|---|---|---|
| 88 | [Chest Pound Taunt](https://www.meshy.ai/animation-library/fighting/transitioning/chest-pound-taunt) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Chest_Pound_Taunt.gif) |
| 51 | [Shouting Angrily](https://www.meshy.ai/animation-library/body-movements/acting/shouting-angrily) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Shouting_Angrily.gif) |
| 26 | [Angry Stomp](https://www.meshy.ai/animation-library/daily-actions/interacting/angry-stomp) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Angry_Stomp.gif) |
| 255 | [Angry Ground Stomp](https://www.meshy.ai/animation-library/daily-actions/idle/angry-ground-stomp) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Angry_Ground_Stomp.gif) |
| 256 | [Angry Ground Stomp 1](https://www.meshy.ai/animation-library/daily-actions/idle/angry-ground-stomp-1) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Angry_Ground_Stomp_1.gif) |
| 257 | [Angry Ground Stomp 2](https://www.meshy.ai/animation-library/daily-actions/idle/angry-ground-stomp-2) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Angry_Ground_Stomp_2.gif) |
| 206 | [Spartan Kick](https://www.meshy.ai/animation-library/fighting/punching/spartan-kick) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Spartan_Kick.gif) |
| 212 | [Elbow Strike](https://www.meshy.ai/animation-library/fighting/punching/elbow-strike) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Elbow_Strike.gif) |
| 213 | [Leg Sweep](https://www.meshy.ai/animation-library/fighting/punching/leg-sweep) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Leg_Sweep.gif) |
| 389 | [Grip and Throw Down](https://www.meshy.ai/animation-library/body-movements/acting/grip-and-throw-down) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Grip_and_Throw_Down.gif) |
| 411 | [Neck Slashing Gesture](https://www.meshy.ai/animation-library/body-movements/acting/neck-slashing-gesture) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Neck_Slashing_Gesture.gif) |
| 318 | [Scheming Hand Rub](https://www.meshy.ai/animation-library/daily-actions/interacting/scheming-hand-rub) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Scheming_Hand_Rub.gif) |
| 290 | [Wave One Hand](https://www.meshy.ai/animation-library/daily-actions/interacting/wave-one-hand) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Wave_One_Hand.gif) |
| 291 | [Wave for Help](https://www.meshy.ai/animation-library/daily-actions/interacting/wave-for-help) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Wave_for_Help.gif) |

### Варианты на месте для перемещения средствами Unity (31)

| ID | Движение | Веб-доступ | Превью |
|---:|---|---|---|
| 606 | [BackLeft Run](https://www.meshy.ai/animation-library/walk-and-run/running/back-left-run-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/BackLeft_run.gif) |
| 607 | BackRight Run (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/BackRight_Run.gif) |
| 611 | [Carry Heavy Object Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/carry-heavy-object-walk-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Carry_Heavy_Object_Walk.gif) |
| 612 | [Carry Water Bucket Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/carry-water-bucket-walk-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Carry_Water_Bucket_Walk.gif) |
| 615 | [Cautious Crouch Walk Backward](https://www.meshy.ai/animation-library/walk-and-run/crouch-walking/cautious-crouch-walk-backward-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Cautious_Crouch_Walk_Backward.gif) |
| 616 | [Cautious Crouch Walk Forward](https://www.meshy.ai/animation-library/walk-and-run/crouch-walking/cautious-crouch-walk-forward-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Cautious_Crouch_Walk_Forward.gif) |
| 617 | Cautious Crouch Walk Left (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Cautious_Crouch_Walk_Left.gif) |
| 618 | [Cautious Crouch Walk Right](https://www.meshy.ai/animation-library/walk-and-run/crouch-walking/cautious-crouch-walk-right-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Cautious_Crouch_Walk_Right.gif) |
| 626 | [Elderly Shaky Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/elderly-shaky-walk-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Elderly_Shaky_Walk.gif) |
| 627 | [Female Bow Charge Left Hand](https://www.meshy.ai/animation-library/walk-and-run/running/female-bow-charge-left-hand-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Female_Bow_Charge_Left_Hand.gif) |
| 637 | Injured Walk (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Injured_Walk.gif) |
| 638 | [Injured Walk Backward](https://www.meshy.ai/animation-library/walk-and-run/walking/injured-walk-backward-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Injured_Walk_Backward.gif) |
| 645 | [Limping Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/limping-walk-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Limping_Walk.gif) |
| 646 | [Limping Walk 1](https://www.meshy.ai/animation-library/walk-and-run/walking/limping-walk-1-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Limping_Walk_1.gif) |
| 647 | Limping Walk 2 (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Limping_Walk_2.gif) |
| 648 | Limping Walk 3 (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Limping_Walk_3.gif) |
| 650 | Mummy Stagger (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Mummy_Stagger.gif) |
| 667 | [Run to Walk Transition](https://www.meshy.ai/animation-library/walk-and-run/walking/run-to-walk-transition-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Run_to_Walk_Transition.gif) |
| 669 | Slow Orc Walk (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Slow_Orc_Walk.gif) |
| 671 | [Sneaky Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/sneaky-walk-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Sneaky_Walk.gif) |
| 673 | [Standard Forward Charge](https://www.meshy.ai/animation-library/walk-and-run/running/standard-forward-charge-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Standard_Forward_Charge.gif) |
| 674 | [Stumble Walk](https://www.meshy.ai/animation-library/walk-and-run/walking/stumble-walk-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Stumble_Walk.gif) |
| 678 | Unsteady Walk (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Unsteady_Walk.gif) |
| 679 | Walk Backward (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Backward.gif) |
| 681 | Walk Backward with Bow (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Backward_with_Bow.gif) |
| 682 | Walk Backward with Bow 1 (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Backward_with_Bow_1.gif) |
| 683 | Walk Backward with Bow Aimed (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Backward_with_Bow_Aimed.gif) |
| 687 | [Walk Backward with Sword](https://www.meshy.ai/animation-library/walk-and-run/walking/walk-backward-with-sword-inplace) (на месте) | Pro | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Backward_with_Sword.gif) |
| 688 | Walk Fight Back (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Fight_Back.gif) |
| 689 | Walk Fight Forward (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Fight_Forward.gif) |
| 691 | Walk Forward with Bow Aimed (на месте) | Не подтверждён | [GIF](https://cdn.meshy.ai/webapp-assets/feature-demo/animation/preview/biped/Walk_Forward_with_Bow_Aimed.gif) |
