import 'exercise.dart';

/// Локальный набор упражнений (60 штук). Категории чередуются, поэтому
/// упражнения по кругу не повторяют одну и ту же часть тела подряд. Новые
/// упражнения добавлены в конец десятью циклами «глаза → руки → тело».
const List<Exercise> exerciseCatalog = <Exercise>[
  Exercise(
    id: 'eyes-palming',
    name: 'Пальминг',
    description:
        'Закройте глаза и накройте их ладонями без давления. Посидите в '
        'темноте, пока глаза не расслабятся.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-lock',
    name: 'Замок',
    description:
        'Сцепите пальцы в замок, вытяните руки вперёд ладонями наружу и '
        'потянитесь.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-head-tilt',
    name: 'Наклоны головы',
    description:
        'Наклоните голову к правому плечу, задержитесь, затем плавно '
        'переведите к левому.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-far-look',
    name: 'Взгляд вдаль',
    description:
        'Найдите за окном самый далёкий предмет и рассматривайте его, не '
        'напрягая глаза.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-rotate',
    name: 'Вращение кистей',
    description:
        'Вращайте кистями по кругу сначала в одну сторону, затем в другую.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-head-turn',
    name: 'Повороты головы',
    description:
        'Поверните голову вправо до упора, задержитесь и так же плавно '
        'поверните влево.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-clock',
    name: 'Часовые стрелки',
    description:
        'Медленно переводите взгляд по кругу: вверх, вправо, вниз, влево. '
        'Голова неподвижна.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-fists',
    name: 'Кулаки',
    description:
        'Сожмите кулаки на пару секунд и разожмите, растопырив пальцы как '
        'можно шире.',
    duration: Duration(seconds: 20),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-shoulders-up',
    name: 'Плечи вверх',
    description:
        'Поднимите плечи к ушам, задержите на пару секунд и резко опустите.',
    duration: Duration(seconds: 20),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-blink',
    name: 'Частое моргание',
    description:
        'Поморгайте без усилия, затем закройте глаза и дайте им отдохнуть.',
    duration: Duration(seconds: 20),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-finger-pull',
    name: 'Растяжка пальцев',
    description:
        'Мягко отгибайте пальцы назад по одному, задерживаясь на пару секунд.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-shoulder-circles',
    name: 'Вращение плечами',
    description:
        'Вращайте плечами назад большими кругами, затем вперёд.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-figure-eight',
    name: 'Восьмёрка',
    description:
        'Рисуйте взглядом горизонтальную восьмёрку на стене перед собой.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-eight',
    name: 'Восьмёрка кистями',
    description:
        'Опишите кистями большую восьмёрку перед собой, работая только '
        'запястьями.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-back-arch',
    name: 'Прогиб в спине',
    description:
        'Сядьте ровно, положите руки на поясницу и мягко прогнитесь назад.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-left-right',
    name: 'Влево-вправо',
    description:
        'Переводите взгляд от крайней левой точки к крайней правой и '
        'обратно, не поворачивая голову.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-wrists',
    name: 'Разминка запястий',
    description:
        'Согните кисти вверх и вниз, помогая другой рукой, по несколько раз.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-twist',
    name: 'Повороты корпуса',
    description:
        'Сидя поверните корпус вправо, держась за спинку стула, затем влево.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-up-down',
    name: 'Вверх-вниз',
    description:
        'Поднимите взгляд к потолку, задержите, опустите к полу и снова '
        'поднимите.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-palms',
    name: 'Массаж ладоней',
    description:
        'Разотрите ладони друг о друга, затем помассируйте основание большого '
        'пальца.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-fold',
    name: 'Наклон вперёд',
    description:
        'Встаньте и мягко наклонитесь вперёд, позволяя рукам свободно '
        'свисать.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-nose',
    name: 'Взгляд на кончик носа',
    description:
        'Сведите взгляд к кончику носа, задержите на пару секунд и '
        'посмотрите вдаль.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-fingers-snap',
    name: 'Щелчки пальцами',
    description:
        'По очереди соединяйте большой палец с остальными, начиная с '
        'указательного.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-squats',
    name: 'Полуприседы',
    description:
        'Сделайте несколько неглубоких приседаний, держа спину прямой.',
    duration: Duration(seconds: 40),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-letters',
    name: 'Буквы взглядом',
    description: 'Нарисуйте взглядом своё имя по стене крупными буквами.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-thumbs',
    name: 'Вращение больших пальцев',
    description:
        'Сожмите руки в кулаки и вращайте большими пальцами в обе стороны.',
    duration: Duration(seconds: 20),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-reach',
    name: 'Потягивание вверх',
    description: 'Встаньте, поднимите руки вверх и потянитесь всем телом.',
    duration: Duration(seconds: 20),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-window-square',
    name: 'Квадрат на стекле',
    description:
        'Обведите взглядом угол оконной рамы по периметру, затем посмотрите '
        'вдаль.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-forearm',
    name: 'Растяжка предплечий',
    description:
        'Вытяните руку ладонью вверх и мягко потяните пальцы на себя другой '
        'рукой.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-march',
    name: 'Шаги на месте',
    description:
        'Пройдитесь на месте, высоко поднимая колени и свободно размахивая '
        'руками.',
    duration: Duration(seconds: 40),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-squeeze',
    name: 'Зажмуривание',
    description:
        'Плотно зажмурьтесь на несколько секунд, затем медленно откройте '
        'глаза и расслабьте веки.',
    duration: Duration(seconds: 20),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-shake',
    name: 'Встряхните кисти',
    description:
        'Поднимите руки и свободно встряхните кистями, будто стряхиваете '
        'воду. Пальцы пусть остаются расслабленными.',
    duration: Duration(seconds: 20),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-nod',
    name: 'Кивки головой',
    description:
        'Медленно кивайте головой вверх и вниз, будто соглашаетесь. Движение '
        'делайте плавно, без рывков.',
    duration: Duration(seconds: 20),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-finger-track',
    name: 'Слежение за пальцем',
    description:
        'Вытяните руку с поднятым указательным пальцем и медленно '
        'перемещайте им в разные стороны перед собой, не поворачивая головы. '
        'Плавно следите за пальцем только глазами.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-fingertip-press',
    name: 'Кончики пальцев вместе',
    description:
        'Соедините кончики пальцев обеих рук перед грудью и мягко надавите '
        'ими друг на друга. Задержитесь на несколько секунд и расслабьтесь.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-side-bend',
    name: 'Наклоны в стороны',
    description:
        'Сидя на стуле, наклоняйте корпус то вправо, то влево, скользя рукой '
        'по боку. Спину держите прямой.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-diagonals',
    name: 'Диагонали',
    description:
        'Переводите взгляд из правого верхнего угла в левый нижний, затем из '
        'левого верхнего в правый нижний. Голову держите неподвижно.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-prayer',
    name: 'Ладони вместе',
    description:
        'Сложите ладони вместе перед грудью и мягко прижмите их друг к '
        'другу. Задержитесь и опустите руки.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-calf-raise',
    name: 'Подъёмы на носки',
    description:
        'Встаньте и медленно поднимитесь на носки, задержитесь на пару '
        'секунд и опуститесь. Повторите несколько раз.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-brows',
    name: 'Брови вверх',
    description:
        'Поднимите брови как можно выше и широко откройте глаза, задержитесь '
        'на пару секунд и расслабьтесь.',
    duration: Duration(seconds: 20),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-claw',
    name: 'Когти',
    description:
        'Согните пальцы внутрь, не сжимая их в кулак, задержитесь на пару '
        'секунд и расслабьте кисти.',
    duration: Duration(seconds: 20),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-hands-behind',
    name: 'Руки за спиной',
    description:
        'Встаньте и сцепите руки за спиной, мягко отводя плечи назад. '
        'Задержитесь и расслабьтесь.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-peripheral',
    name: 'Боковое зрение',
    description:
        'Смотрите прямо перед собой и замечайте предметы по краям поля '
        'зрения, не переводя взгляд. Подержите так несколько секунд.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-finger-walk',
    name: 'Пальцы шагают',
    description:
        'Поставьте пальцы на стол и «пошагайте» ими вперёд, переставляя по '
        'одному. Затем вернитесь назад.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-blades',
    name: 'Лопатки вместе',
    description:
        'Сведите лопатки к позвоночнику, задержитесь на пару секунд и '
        'отпустите. Плечи не поднимайте.',
    duration: Duration(seconds: 20),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-soft-focus',
    name: 'Мягкий взгляд',
    description:
        'Расслабьте глаза и смотрите на дальнюю точку мягким, '
        'расфокусированным взглядом. Дышите спокойно и не щурьтесь.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-forearm-rotate',
    name: 'Повороты предплечий',
    description:
        'Согните руки в локтях и вращайте предплечьями, будто закручиваете и '
        'откручиваете лампочки. Двигаются только предплечья.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-hip-circles',
    name: 'Круги бёдрами',
    description:
        'Поставьте руки на пояс и медленно описывайте бёдрами круги в одну '
        'сторону, затем в другую.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-room-scan',
    name: 'Осмотрите комнату',
    description:
        'Медленно переводите взгляд по комнате, задерживаясь на предметах '
        'разных цветов. Голова остаётся на месте.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-hooks',
    name: 'Крючки',
    description:
        'Согните пальцы крючком, сцепите их с пальцами другой руки и мягко '
        'потяните руки в разные стороны.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-leg-raise',
    name: 'Подъём ноги',
    description:
        'Сидя, выпрямите одну ногу вперёд и задержите её на весу. Опустите и '
        'повторите другой ногой.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-slow-blink',
    name: 'Медленное моргание',
    description:
        'Закрывайте глаза медленно, на два-три счёта, и так же медленно '
        'открывайте. Повторите несколько раз.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-wrist-side',
    name: 'Кисти в стороны',
    description:
        'Вытяните руки вперёд и наклоняйте кисти к мизинцам, задерживаясь в '
        'крайней точке. Затем повторите в другую сторону.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-ankle-circles',
    name: 'Круги стопами',
    description:
        'Приподнимите стопы над полом и вращайте ими по кругу в одну '
        'сторону, затем в другую.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-color-hunt',
    name: 'Найдите цвет',
    description:
        'Выберите любой цвет и, не поворачивая головы, найдите взглядом все '
        'предметы этого цвета вокруг.',
    duration: Duration(seconds: 30),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-finger-taps',
    name: 'Постучите пальцами',
    description:
        'Положите руки на стол и по очереди постучите каждым пальцем по '
        'столешнице, как по клавишам.',
    duration: Duration(seconds: 20),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-shoulder-stretch',
    name: 'Рука за плечо',
    description:
        'Заведите правую руку за левое плечо и мягко притяните её левой '
        'рукой к груди. Затем поменяйте руки.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.body,
  ),
  Exercise(
    id: 'eyes-closed-directions',
    name: 'Направления с закрытыми глазами',
    description:
        'Закройте глаза и по очереди направляйте взгляд вверх, вниз, влево и '
        'вправо. Веки остаются расслабленными.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.eyes,
  ),
  Exercise(
    id: 'hands-elbow-bend',
    name: 'Согните локти',
    description:
        'Вытяните руки вперёд и сгибайте локти, подводя кисти к плечам. '
        'Затем медленно разогните руки.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.hands,
  ),
  Exercise(
    id: 'body-arm-circles',
    name: 'Круги руками',
    description:
        'Вытяните руки в стороны и описывайте ими большие круги сначала '
        'вперёд, затем назад.',
    duration: Duration(seconds: 25),
    category: ExerciseCategory.body,
  ),
];
