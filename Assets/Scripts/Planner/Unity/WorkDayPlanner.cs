using System;
using System.Collections.Generic;
using System.Linq;
using Planner;
using UnityEngine;

/// <summary>
/// Этап «Планировщик» в сцене: связывает алгоритм 7 «Ограничение работы до 21:00» с игрой.
/// Хранит расписание, проверяет задачи через <see cref="WorkDayLimiter"/>
/// и выполняет день через <see cref="TaskExecutionSimulator"/>.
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

    /// <summary>Задача в расписании вместе с параметрами, по которым её проверяли.</summary>
    public class PlannedTask
    {
        public ScheduledTask Task;
        public TaskRequest Request;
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

    /// <summary>Расписание изменилось (добавили, удалили, очистили).</summary>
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

    /// <summary>Сколько штук операции уже поставлено в расписание.</summary>
    public int Planned(OperationData op)
    {
        if (op == null) return 0;
        return _plan.Where(p => p.Task.OperationId == op.Id).Sum(p => p.Task.Quantity);
    }

    /// <summary>Остаток цели для операции: цель культуры минус уже запланированное.</summary>
    public int GoalRemaining(OperationData op)
    {
        return Math.Max(0, FarmCatalog.GoalOf(op) - Planned(op));
    }

    /// <summary>Формула 13: сколько подготовила предыдущая операция и ещё не забрала эта; null – предыдущей нет.</summary>
    public int? AvailableFromPrevious(OperationData op)
    {
        OperationData prev = FarmCatalog.PreviousOf(op);
        if (prev == null) return null;
        return Math.Max(0, Planned(prev) - Planned(op));
    }

    /// <summary>
    /// Собирает запрос на текущий день: условия дня, остаток цели и ограничение по предыдущей операции
    /// заполняются автоматически. Объём или часы задаёт вызывающий код.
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
            Risks = risks != null ? risks.Where(r => r != null).ToList() : new List<RiskFactor>(),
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
        return Limiter.Validate(request, _plan.Select(p => p.Task));
    }

    /// <summary>Проверяет задачу и, если она помещается в рабочий день, ставит её в расписание.</summary>
    public bool TryAdd(TaskRequest request, out TaskValidationResult result)
    {
        WorkDayLimiter limiter = Limiter;
        result = limiter.Validate(request, _plan.Select(p => p.Task));
        if (!result.IsAllowed) return false;

        ScheduledTask task = limiter.ToScheduledTask(request, result, "t" + _nextTaskNumber++);
        if (task == null) return false;

        _plan.Add(new PlannedTask { Task = task, Request = request });
        ScheduleChanged?.Invoke();
        return true;
    }

    public bool Remove(string taskId)
    {
        int removed = _plan.RemoveAll(p => p.Task.Id == taskId);
        if (removed > 0) ScheduleChanged?.Invoke();
        return removed > 0;
    }

    public void ClearPlan()
    {
        _plan.Clear();
        _lastExecution.Clear();
        _nextTaskNumber = 1;
        ScheduleChanged?.Invoke();
    }

    /// <summary>
    /// Выполняет задачи текущего дня по порядку начала.
    /// К рискам каждой задачи добавляются риски дня (дождь в окне R1–R2, гроза и т.д.).
    /// Расписание не меняется – день можно прогнать ещё раз с другой погодой.
    /// </summary>
    public IReadOnlyList<TaskExecution> ExecuteDay(IList<RiskFactor> dayRisks)
    {
        var simulator = new TaskExecutionSimulator(settings);
        _lastExecution.Clear();

        foreach (PlannedTask p in _plan.Where(x => x.Task.Day == currentDay).OrderBy(x => x.Task.StartHour))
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
}
