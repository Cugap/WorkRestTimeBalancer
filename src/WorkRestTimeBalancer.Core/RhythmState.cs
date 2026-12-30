namespace WorkRestTimeBalancer.Core;

/// <summary>
/// Состояние Ритма рабочего дня одним модулем: счётчики отдыха
/// (<see cref="RestCounters"/>), отметка о состоявшемся обеде и якорь текущего
/// предложения — момент, вид и число отложений. Движок хранит один экземпляр и
/// вызывает операции модуля вместо россыпи полей.
/// </summary>
/// <remarks>
/// Модуль знает только про ритм: фазы дня, журнал, напоминания и рабочее окно
/// остаются движку. Правила прогрессии по видам отдыха живут в
/// <see cref="RestCounters"/>, а здесь — сидинг, сдвиг после паузы, отложения,
/// перенос настроек и единственная выводная точка «обед ещё не состоялся».
/// </remarks>
internal sealed class RhythmState
{
    private RestCounters _counters;
    private bool _mealTaken;
    private DateTime? _nextRestAt;
    private RestKind? _offerKind;
    private int _postponesUsed;

    /// <summary>
    /// Счётчики для планирования ритма: состоявшийся обед из них исключён —
    /// единственное место, где это выводится.
    /// </summary>
    public RestCounters Counters => _mealTaken ? _counters with { MealAt = null } : _counters;

    /// <summary>Сырой момент следующего короткого отдыха — для отображения в документ.</summary>
    public DateTime? ShortAt => _counters.ShortAt;

    /// <summary>Сырой момент следующего длинного отдыха — для отображения в документ.</summary>
    public DateTime? LongAt => _counters.LongAt;

    /// <summary>Сырой момент обеда — для отображения в документ, в том числе когда обед уже состоялся.</summary>
    public DateTime? MealAt => _counters.MealAt;

    /// <summary>Обед в этом рабочем дне уже состоялся (начат или пропущен).</summary>
    public bool MealTaken => _mealTaken;

    /// <summary>
    /// Момент ближайшего предложения отдыха: минимум из счётчиков и обеда или
    /// отложенный момент.
    /// </summary>
    public DateTime? NextRestAt => _nextRestAt;

    /// <summary>
    /// Вид отдыха, который будет предложен в <see cref="NextRestAt"/>. Отложение
    /// его не меняет, поэтому отложенный длинный отдых остаётся длинным.
    /// </summary>
    public RestKind? OfferKind => _offerKind;

    /// <summary>Сколько отложений подряд израсходовано на текущее предложение.</summary>
    public int PostponesUsed => _postponesUsed;

    /// <summary>
    /// Посеять ритм стартом рабочего дня в <paramref name="now"/>: счётчики от
    /// начала дня, обед — по <paramref name="initialMealAt"/> (null — автоматического
    /// предложения обеда не будет), отложения обнулены.
    /// </summary>
    public void StartWork(DateTime now, RhythmSettings settings, DateTime? initialMealAt)
    {
        _counters = new RestCounters(
            now.Add(settings.ShortRestInterval),
            now.Add(settings.LongRestInterval),
            initialMealAt);
        _mealTaken = false;
        ClearOffer();
    }

    /// <summary>
    /// Запланировать ближайшее предложение отдыха по счётчикам и обеду:
    /// при совпадении моментов обед важнее повторяющегося отдыха, а длинный
    /// отдых — важнее короткого.
    /// </summary>
    public void ScheduleNextOffer()
    {
        var point = RestCounters.Nearest(Counters);
        _nextRestAt = point?.At;
        _offerKind = point?.Kind;
    }

    /// <summary>Отдых начался: якорь предложения больше не нужен, отложения обнулены.</summary>
    public void ClearOffer()
    {
        _nextRestAt = null;
        _offerKind = null;
        _postponesUsed = 0;
    }

    /// <summary>Обед состоялся: он больше не предлагается в этом рабочем дне.</summary>
    public void TakeMeal()
    {
        _mealTaken = true;
        _counters = _counters with { MealAt = null };
    }

    /// <summary>
    /// Пропустить отдых вида <paramref name="kind"/> в момент <paramref name="at"/>:
    /// пропуск не создаёт долга (правила — в <see cref="RestCounters.AfterSkip"/>),
    /// пропущенный обед считается состоявшимся.
    /// </summary>
    public void Skip(DateTime at, RestKind kind, RhythmSettings settings)
    {
        _counters = RestCounters.AfterSkip(
            counters: Counters,
            kind: kind,
            skippedAt: at,
            settings: settings);
        if (kind == RestKind.Meal)
        {
            TakeMeal();
        }
    }

    /// <summary>
    /// Ритм продолжается от конца отдыха вида <paramref name="kind"/> в момент
    /// <paramref name="endedAt"/> по общим правилам
    /// (<see cref="RestCounters.AfterRest"/>).
    /// </summary>
    public void AfterRest(
        RestKind kind,
        DateTime endedAt,
        RhythmSettings settings,
        TimeSpan shortRestDuration)
    {
        _counters = CountersAfterRest(kind, endedAt, settings, shortRestDuration);
    }

    /// <summary>
    /// Чистый вывод счётчиков после отдыха: идущий отдых доигрывает до
    /// планового конца, и напоминания планируются уже от него — сама запись
    /// состояния при этом не меняется.
    /// </summary>
    public RestCounters CountersAfterRest(
        RestKind kind,
        DateTime endedAt,
        RhythmSettings settings,
        TimeSpan shortRestDuration) =>
        RestCounters.AfterRest(
            counters: Counters,
            kind: kind,
            endedAt: endedAt,
            settings: settings,
            shortRestDuration: shortRestDuration);

    /// <summary>
    /// Отложить предложение вида <paramref name="kind"/> в момент
    /// <paramref name="at"/>: оно вернётся через <paramref name="duration"/>,
    /// отложенный обед переносит и свою точку.
    /// </summary>
    public void Postpone(DateTime at, TimeSpan duration, RestKind kind)
    {
        _postponesUsed++;
        _nextRestAt = at.Add(duration);
        if (kind == RestKind.Meal)
        {
            _counters = _counters with { MealAt = _nextRestAt };
        }
    }

    /// <summary>
    /// Сдвиг ритма после паузы длительностью <paramref name="pausedFor"/> —
    /// правило звучит здесь один раз: счётчики работы и якорь предложения
    /// уезжают на длительность паузы, но момент обеда — настенное время и
    /// паузой не сдвигается (обед, наступивший на паузе, ждёт возобновления и
    /// предлагается сразу). Ожидающее предложение (<paramref name="offerPending"/>)
    /// стоит в своём моменте и не уезжает.
    /// </summary>
    public void Resume(TimeSpan pausedFor, bool offerPending)
    {
        _counters = _counters with
        {
            ShortAt = _counters.ShortAt?.Add(pausedFor),
            LongAt = _counters.LongAt?.Add(pausedFor),
        };
        if (!offerPending && _offerKind != RestKind.Meal)
        {
            _nextRestAt = _nextRestAt?.Add(pausedFor);
        }
    }

    /// <summary>
    /// Перенести ритм на новые настройки: счётчики пересчитываются от своей
    /// точки отсчёта (достаточно заменить слагаемое), а базовое время обеда
    /// берётся заново — только если обед не состоялся и не отложен (отложение —
    /// часть текущего предложения).
    /// </summary>
    public void Rebase(RhythmSettings previous, RhythmSettings updated, DateTime? initialMealAt)
    {
        _counters = _counters with
        {
            ShortAt = RebaseInterval(_counters.ShortAt, previous.ShortRestInterval, updated.ShortRestInterval),
            LongAt = RebaseInterval(_counters.LongAt, previous.LongRestInterval, updated.LongRestInterval),
        };
        if (!_mealTaken && _postponesUsed == 0)
        {
            _counters = _counters with { MealAt = initialMealAt };
        }
    }

    /// <summary>Сдвинуть момент, построенный как «отсчёт + previous», на updated.</summary>
    private static DateTime? RebaseInterval(DateTime? moment, TimeSpan previous, TimeSpan updated) =>
        moment is null ? null : moment.Value - previous + updated;

    /// <summary>Новый интервал работы начался: отложения обнулены.</summary>
    public void ResetPostpones() => _postponesUsed = 0;

    /// <summary>
    /// Убрать все запланированные отдыхи: день завершён. Отметка о состоявшемся
    /// обеде остаётся — она относится к дню, а не к расписанию.
    /// </summary>
    public void Clear()
    {
        _counters = new RestCounters();
        _nextRestAt = null;
        _offerKind = null;
    }

    /// <summary>
    /// Восстановить состояние из документа как есть: сырые значения ложатся
    /// без пересчёта, маппинг делает движок ровно один раз.
    /// </summary>
    public void Restore(
        DateTime? shortAt,
        DateTime? longAt,
        DateTime? mealAt,
        bool mealTaken,
        DateTime? nextRestAt,
        RestKind? offerKind,
        int postponesUsed)
    {
        _counters = new RestCounters(shortAt, longAt, mealAt);
        _mealTaken = mealTaken;
        _nextRestAt = nextRestAt;
        _offerKind = offerKind;
        _postponesUsed = postponesUsed;
    }

    /// <summary>
    /// Счётчики для напоминаний идущего дня: отложенное предложение вернётся в
    /// свой момент, а счётчик его вида ещё показывает старую точку — берём
    /// момент возврата.
    /// </summary>
    public RestCounters CountersWithPostponedOffer()
    {
        if (_postponesUsed == 0 || _nextRestAt is null || _offerKind is null)
        {
            return Counters;
        }

        var postponedAt = _nextRestAt;
        return _offerKind.Value switch
        {
            RestKind.Short => Counters with { ShortAt = postponedAt },
            RestKind.Long => Counters with { LongAt = postponedAt },
            RestKind.Meal => Counters with { MealAt = postponedAt },
            _ => Counters,
        };
    }
}
