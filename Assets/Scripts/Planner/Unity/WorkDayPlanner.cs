using System;
using System.Collections.Generic;
using System.Linq;
using Planner;
using UnityEngine;

/// <summary>
/// Этап «Планировщик» в сцене: связывает алгоритм 7 «Ограничение работы до 21:00» с игрой.
/// Хранит расписание, предметы-нейтрализаторы и условия поля, проверяет задачи через
/// <see cref="WorkDayLimiter"/> и выполняет день через <see cref="TaskExecutionSimulator"/>.
/// Коэффициенты дня (погода, состояние, событие дня) берутся из <see cref="TimeCalculator"/> –
/// те же, что действуют на карте.
/// </summary>
public class WorkDayPlanner : MonoBehaviour
{
    [Header("Связи")]
    public TimeCalculator timeCalculator;

    [Header("Рабочий день (алгоритм 7)")]
    public WorkDaySettings settings = new WorkDaySettings();
    [Min(1)] public int currentDay = 1;

    [Header("Предметы (нейтрализаторы рисков)")]
    [Tooltip("Сапоги: грязь на поле не замедляет работу")]
    public bool hasBoots;
    [Tooltip("Плащи: дождь не замедляет работу")]
    public bool hasCloak;
    [Tooltip("Укрытие: гроза не останавливает работу")]
    public bool hasShelter;

    [Header("Условия поля")]
    [Tooltip("Грязь на поле – постоянный риск, без сапог ×0.70")]
    public bool fieldIsMuddy;

    /// <summary>Погода, с которой выполняется день.</summary>
    public enum DayWeather
    {
        Clear,
        Rain,
        Storm
    }

    /// <summary>Задача в расписании вместе с параметрами, по которым её проверяли.</summary>
    public class PlannedTask
    {
        public ScheduledTask Task;
        public TaskRequest Request;
        /// <summary>false – после смены предметов или условий задача перестала помещаться в день.</summary>
        public bool IsValid = true;
        /// <summary>Пояснение, если задача стала недопустимой или была урезана при пересчёте.</summary>
        public string Issue;
    }

    /// <summary>Итог выполнения одной задачи дня.</summary>
    public class TaskExecution
    {
        public PlannedTask Planned;
        public ExecutionResult Result;
    }

    private readonly List<PlannedTask> _plan = new List<PlannedTask>();
    private readonly List<TaskExecution> _lastExecution = new List<TaskExecution>();
    private int _nextTaskNumber = 1;

    /// <summary>Расписание, предметы или условия изменились.</summary>
    public event Action ScheduleChanged;

    /// <summary>День выполнен – результаты в <see cref="LastExecution"/>.</summary>
    public event Action<IReadOnlyList<TaskExecution>> DayExecuted;

    public IReadOnlyList<PlannedTask> Plan => _plan;
    public IReadOnlyList<TaskExecution> LastExecution => _lastExecution;

    private WorkDayLimiter Limiter => new WorkDayLimiter(settings);

    // ------------------------------------------------------------------ данные для запроса

    /// <summary>Условия дня из TimeCalculator; без него – нейтральные (все коэффициенты 1.0).</summary>
    public DayConditions GetDayConditions()
    {
        return timeCalculator != null ? timeCalculator.GetDayConditions() : new DayConditions();
    }

    /// <summary>Сколько штук операции поставлено в расписание (только допустимые задачи).</summary>
    public int Planned(OperationData op)
    {
        return Planned(op, null);
    }

    private int Planned(OperationData op, PlannedTask exclude)
    {
        if (op == null) return 0;
        return _plan.Where(p => p != exclude && p.IsValid && p.Task.OperationId == op.Id)
                    .Sum(p => p.Task.Quantity);
    }

    /// <summary>Остаток цели для операции: цель культуры минус уже запланированное.</summary>
    public int GoalRemaining(OperationData op)
    {
        return GoalRemaining(op, null);
    }

    private int GoalRemaining(OperationData op, PlannedTask exclude)
    {
        return Math.Max(0, FarmCatalog.GoalOf(op) - Planned(op, exclude));
    }

    /// <summary>Формула 13: сколько подготовила предыдущая операция и ещё не забрала эта; null – предыдущей нет.</summary>
    public int? AvailableFromPrevious(OperationData op)
    {
        return AvailableFromPrevious(op, null);
    }

    private int? AvailableFromPrevious(OperationData op, PlannedTask exclude)
    {
        OperationData prev = FarmCatalog.PreviousOf(op);
        if (prev == null) return null;
        return Math.Max(0, Planned(prev, exclude) - Planned(op, exclude));
    }

    /// <summary>Постоянные риски задачи по текущим условиям поля и предметам (грязь – сапоги).</summary>
    public List<RiskFactor> BuildTaskRisks()
    {
        var risks = new List<RiskFactor>();
        if (fieldIsMuddy) risks.Add(FarmCatalog.Mud(hasBoots));
        return risks;
    }

    /// <summary>Риски дня по выбранной погоде и предметам (дождь – плащи, гроза – укрытие).</summary>
    public List<RiskFactor> BuildDayRisks(DayWeather weather, double rainFrom, double rainTo)
    {
        var risks = new List<RiskFactor>();
        if (weather == DayWeather.Rain) risks.Add(FarmCatalog.Rain(rainFrom, rainTo, hasCloak));
        if (weather == DayWeather.Storm) risks.Add(FarmCatalog.Storm(hasShelter));
        return risks;
    }

    /// <summary>
    /// Собирает запрос на текущий день: условия дня, риски поля, остаток цели и ограничение
    /// по предыдущей операции заполняются автоматически. Объём или часы задаёт вызывающий код.
    /// </summary>
    public TaskRequest CreateRequest(WorkerData worker, OperationData op, ToolData tool, double startHour,
                                     IEnumerable<RiskFactor> risks = null)
    {
        return new TaskRequest
        {
            Worker = worker,
            Operation = op,
            Tool = tool,
            Day = currentDay,
            StartHour = startHour,
            Conditions = GetDayConditions(),
            Risks = risks != null ? risks.Where(r => r != null).ToList() : BuildTaskRisks(),
            GoalId = op != null ? FarmCatalog.CropOf(op) : null,
            GoalRemaining = op != null ? GoalRemaining(op) : (int?)null,
            AvailableFromPreviousOperation = op != null ? AvailableFromPrevious(op) : null
        };
    }

    // ------------------------------------------------------------------ алгоритм 7

    /// <summary>Формула 11: подсказка объёма при перетаскивании цели на график.</summary>
    public VolumeSuggestion Suggest(TaskRequest request)
    {
        return Limiter.SuggestVolume(request);
    }

    /// <summary>Проверка задачи без добавления в расписание.</summary>
    public TaskValidationResult Check(TaskRequest request)
    {
        return Limiter.Validate(request, ValidTasks());
    }

    /// <summary>Проверяет задачу и, если она помещается в рабочий день, ставит её в расписание.</summary>
    public bool TryAdd(TaskRequest request, out TaskValidationResult result)
    {
        WorkDayLimiter limiter = Limiter;
        result = limiter.Validate(request, ValidTasks());
        if (!result.IsAllowed) return false;

        ScheduledTask task = limiter.ToScheduledTask(request, result, "t" + _nextTaskNumber++);
        if (task == null) return false;

        _plan.Add(new PlannedTask { Task = task, Request = request });
        _lastExecution.Clear();
        ScheduleChanged?.Invoke();
        return true;
    }

    public bool Remove(string taskId)
    {
        int removed = _plan.RemoveAll(p => p.Task.Id == taskId);
        if (removed > 0)
        {
            _lastExecution.Clear();
            ScheduleChanged?.Invoke();
        }
        return removed > 0;
    }

    public void ClearPlan()
    {
        _plan.Clear();
        _lastExecution.Clear();
        _nextTaskNumber = 1;
        ScheduleChanged?.Invoke();
    }

    /// <summary>Меняет предметы и условия поля и пересчитывает уже поставленные задачи.</summary>
    public void SetItems(bool boots, bool cloak, bool shelter, bool muddy)
    {
        hasBoots = boots;
        hasCloak = cloak;
        hasShelter = shelter;
        fieldIsMuddy = muddy;
        Revalidate();
    }

    /// <summary>
    /// Повторно проверяет все задачи с текущими условиями дня и рисками поля (как при редактировании
    /// уже поставленной задачи). Задача, которая перестала помещаться до 21:00 или пересеклась
    /// с соседней, остаётся в списке, но помечается недопустимой и не выполняется.
    /// </summary>
    public void Revalidate()
    {
        WorkDayLimiter limiter = Limiter;
        foreach (PlannedTask p in _plan.OrderBy(x => x.Task.StartHour).ToList())
        {
            TaskRequest old = p.Request;
            p.IsValid = false; // на время проверки не учитываем задачу в целях и пересечениях

            var request = new TaskRequest
            {
                Worker = old.Worker,
                Operation = old.Operation,
                Tool = old.Tool,
                Day = old.Day,
                StartHour = old.StartHour,
                Mode = old.Mode,
                Quantity = old.Mode == TaskInputMode.Volume ? p.Task.Quantity : old.Quantity,
                Hours = old.Hours,
                Conditions = GetDayConditions(),
                Risks = BuildTaskRisks(),
                GoalId = old.GoalId,
                GoalRemaining = GoalRemaining(old.Operation, p),
                AvailableFromPreviousOperation = AvailableFromPrevious(old.Operation, p),
                EditingTaskId = p.Task.Id
            };

            TaskValidationResult r = limiter.Validate(request, ValidTasks());
            p.Request = request;
            if (r.IsAllowed)
            {
                p.Task = limiter.ToScheduledTask(request, r, p.Task.Id);
                p.IsValid = true;
                p.Issue = r.WasClamped ? r.Message : null;
            }
            else
            {
                p.Issue = r.Message;
            }
        }

        _lastExecution.Clear();
        ScheduleChanged?.Invoke();
    }

    /// <summary>
    /// Выполняет допустимые задачи текущего дня по порядку начала.
    /// К рискам каждой задачи добавляются риски дня (дождь в окне R1–R2, гроза и т.д.).
    /// Расписание не меняется – день можно прогнать ещё раз с другой погодой.
    /// </summary>
    public IReadOnlyList<TaskExecution> ExecuteDay(IList<RiskFactor> dayRisks)
    {
        var simulator = new TaskExecutionSimulator(settings);
        _lastExecution.Clear();

        foreach (PlannedTask p in _plan.Where(x => x.IsValid && x.Task.Day == currentDay)
                                        .OrderBy(x => x.Task.StartHour))
        {
            var triggered = new List<RiskFactor>();
            if (p.Request.Risks != null) triggered.AddRange(p.Request.Risks);
            if (dayRisks != null) triggered.AddRange(dayRisks.Where(r => r != null));

            _lastExecution.Add(new TaskExecution
            {
                Planned = p,
                Result = simulator.Execute(p.Task, p.Request, triggered)
            });
        }

        DayExecuted?.Invoke(_lastExecution);
        return _lastExecution;
    }

    /// <summary>Выполнить день с выбранной погодой; предметы берутся из инвентаря.</summary>
    public IReadOnlyList<TaskExecution> ExecuteDay(DayWeather weather, double rainFrom, double rainTo)
    {
        return ExecuteDay(BuildDayRisks(weather, rainFrom, rainTo));
    }

    /// <summary>Результат выполнения задачи в последнем прогоне дня; null – не выполнялась.</summary>
    public ExecutionResult LastResultOf(PlannedTask task)
    {
        TaskExecution e = _lastExecution.FirstOrDefault(x => x.Planned == task);
        return e != null ? e.Result : null;
    }

    private IEnumerable<ScheduledTask> ValidTasks()
    {
        return _plan.Where(p => p.IsValid).Select(p => p.Task);
    }
}
