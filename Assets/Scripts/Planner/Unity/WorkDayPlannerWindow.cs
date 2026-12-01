using System.Collections.Generic;
using System.Linq;
using Planner;
using UnityEngine;

/// <summary>
/// Окно планировщика рабочего дня (алгоритм 7) поверх демо-сцены.
/// Открывается кнопкой «Планировщик» в левом нижнем углу или клавишей F2.
/// Позволяет поставить задачу (работник, операция, инструмент, время, объём или часы, грязь),
/// увидеть подсказку объёма и Qmax, расписание дня на шкале 08:00–21:00
/// и выполнить день с погодой: ясно, дождь в окне R1–R2, гроза.
/// </summary>
public class WorkDayPlannerWindow : MonoBehaviour
{
    public WorkDayPlanner planner;
    public KeyCode toggleKey = KeyCode.F2;
    public bool openOnStart = false;

    private const int WindowId = 0x7A1;
    private const float BaseWidth = 760f;
    private const float BaseHeight = 860f;

    private static WorkDayPlannerWindow s_Active;

    private bool _open;
    private Rect _windowRect = new Rect(20, 20, BaseWidth, BaseHeight);
    private Vector2 _scroll;
    private float _scale = 1f;

    // ---- новая задача ----
    private int _workerIndex;
    private int _operationIndex;
    private int _toolIndex = 1; // 0 – без инструмента
    private float _startHour = 9f;
    private int _mud;           // 0 – нет, 1 – без сапог, 2 – в сапогах
    private int _mode;          // 0 – объём, 1 – часы
    private string _quantityText = "100";
    private string _hoursText = "2";

    // ---- выполнение дня ----
    private int _weather;       // 0 – ясно, 1 – дождь, 2 – гроза
    private float _rainFrom = 19f;
    private float _rainTo = 20f;
    private bool _cloak;
    private bool _shelter;

    private string _message = "";
    private bool _messageOk = true;

    private GUIStyle _text;
    private GUIStyle _header;
    private GUIStyle _box;
    private Rect _toggleRect;

    private static readonly Color[] WorkerColors =
    {
        new Color(0.30f, 0.62f, 0.95f),
        new Color(0.95f, 0.62f, 0.25f)
    };

    /// <summary>
    /// Находится ли курсор над окном планировщика. Нужен, чтобы клик по окну
    /// не уходил в карту (выбор узла в DemoController).
    /// </summary>
    public static bool IsPointerOverWindow(Vector3 mousePosition)
    {
        if (s_Active == null || !s_Active._open) return false;
        var guiPoint = new Vector2(mousePosition.x, Screen.height - mousePosition.y);
        float s = s_Active._scale;
        return Scaled(s_Active._windowRect, s).Contains(guiPoint) || Scaled(s_Active._toggleRect, s).Contains(guiPoint);
    }

    private static Rect Scaled(Rect r, float s)
    {
        return new Rect(r.x * s, r.y * s, r.width * s, r.height * s);
    }

    private void OnEnable()
    {
        s_Active = this;
    }

    private void OnDisable()
    {
        if (s_Active == this) s_Active = null;
    }

    private void Start()
    {
        if (planner == null) planner = GetComponent<WorkDayPlanner>();
        _open = openOnStart;
    }

    private void Update()
    {
        if (Input.GetKeyDown(toggleKey)) _open = !_open;
    }

    private void OnGUI()
    {
        if (planner == null) return;
        EnsureStyles();

        _scale = Mathf.Clamp(Screen.height / 1000f, 1f, 2f);
        Matrix4x4 old = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(_scale, _scale, 1f));

        float screenH = Screen.height / _scale;
        _toggleRect = new Rect(20, screenH - 56, 250, 36);
        if (GUI.Button(_toggleRect, _open ? "Закрыть планировщик (F2)" : "Планировщик (F2)"))
            _open = !_open;

        if (_open)
        {
            float height = Mathf.Min(BaseHeight, screenH - 90);
            _windowRect = GUILayout.Window(WindowId, _windowRect, DrawWindow,
                "Планировщик рабочего дня — алгоритм 7 «Ограничение работы до 21:00»",
                GUILayout.Width(BaseWidth), GUILayout.Height(height));
        }

        GUI.matrix = old;
    }

    private void EnsureStyles()
    {
        if (_text != null) return;
        _text = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true };
        _header = new GUIStyle(GUI.skin.label) { richText = true, fontStyle = FontStyle.Bold };
        _box = new GUIStyle(GUI.skin.box) { richText = true, wordWrap = true, alignment = TextAnchor.UpperLeft };
    }

    // ================================================================== окно

    private void DrawWindow(int id)
    {
        _scroll = GUILayout.BeginScrollView(_scroll);

        DrawDayInfo();
        GUILayout.Space(6);
        DrawTaskEditor();
        GUILayout.Space(6);
        DrawSchedule();
        GUILayout.Space(6);
        DrawExecution();

        GUILayout.EndScrollView();
        GUI.DragWindow(new Rect(0, 0, 10000, 22));
    }

    private void DrawDayInfo()
    {
        DayConditions c = planner.GetDayConditions();
        WorkDaySettings s = planner.settings;
        GUILayout.Label(
            $"День {planner.currentDay}, рабочее время {WorkDayLimiter.FormatHour(s.DayStartHour)}–{WorkDayLimiter.FormatHour(s.DayEndHour)}. " +
            $"Работоспособность = {c.WeatherCoefficient:0.##} × {c.StateCoefficient:0.##} × {c.DayEventCoefficient:0.##} = <b>{c.Workability:0.##}</b>",
            _text);
        GUILayout.Label(
            $"Цели: пшеница — срезано по плану {planner.Planned(FarmCatalog.WheatCut)} из {FarmCatalog.WheatGoal} шт., " +
            $"тыквы — {planner.Planned(FarmCatalog.PumpkinCut)} из {FarmCatalog.PumpkinGoal} шт.",
            _text);

        GUILayout.BeginHorizontal();
        GUILayout.Label("Если задача не помещается до 21:00:", GUILayout.Width(260));
        int policy = GUILayout.Toolbar((int)s.Overflow, new[] { "Отказать (Reject)", "Урезать (ClampToMax)" });
        s.Overflow = (OverflowPolicy)policy;
        GUILayout.EndHorizontal();
    }

    // ------------------------------------------------------------------ новая задача

    private void DrawTaskEditor()
    {
        GUILayout.Label("Новая задача", _header);

        WorkerData[] workers = FarmCatalog.Workers;
        _workerIndex = GUILayout.Toolbar(_workerIndex,
            workers.Select(w => $"{w.Name} (КоэфР {w.WorkerCoefficient:0.##})").ToArray());

        OperationData[] ops = FarmCatalog.Operations;
        int newOp = GUILayout.SelectionGrid(_operationIndex,
            ops.Select(o => $"{o.Name} — {o.Productivity:0.##} шт/ч").ToArray(), 2);
        if (newOp != _operationIndex)
        {
            _operationIndex = newOp;
            _toolIndex = FarmCatalog.ToolsFor(ops[newOp]).Length > 0 ? 1 : 0;
        }
        OperationData op = ops[_operationIndex];

        ToolData[] tools = FarmCatalog.ToolsFor(op);
        var toolNames = new List<string> { "Без инструмента" };
        toolNames.AddRange(tools.Select(t => $"{t.Name} (×{t.ToolCoefficient:0.##})"));
        _toolIndex = Mathf.Clamp(GUILayout.Toolbar(_toolIndex, toolNames.ToArray()), 0, tools.Length);
        ToolData tool = _toolIndex == 0 ? null : tools[_toolIndex - 1];

        GUILayout.BeginHorizontal();
        GUILayout.Label($"Начало: <b>{WorkDayLimiter.FormatHour(_startHour)}</b>", _text, GUILayout.Width(130));
        _startHour = Mathf.Round(GUILayout.HorizontalSlider(_startHour, 0f, 23.75f) * 4f) / 4f;
        GUILayout.EndHorizontal();
        if (planner.settings.RoundStartDownToHour && Mathf.Abs(_startHour - Mathf.Floor(_startHour)) > 0.01f)
            GUILayout.Label($"<i>Начало округлится вниз до {WorkDayLimiter.FormatHour(Mathf.Floor(_startHour))}.</i>", _text);

        GUILayout.BeginHorizontal();
        GUILayout.Label("Грязь на поле:", GUILayout.Width(130));
        _mud = GUILayout.Toolbar(_mud, new[] { "Нет", "Есть, без сапог (×0.70)", "Есть, в сапогах" });
        GUILayout.EndHorizontal();

        TaskRequest request = BuildRequest(workers[_workerIndex], op, tool);

        VolumeSuggestion hint = planner.Suggest(request);
        string prev = request.AvailableFromPreviousOperation.HasValue
            ? $"; подготовлено предыдущей операцией: {request.AvailableFromPreviousOperation.Value} шт."
            : "";
        GUILayout.Label(
            $"Подсказка (формула 11, без инструмента): <b>{hint.Quantity} шт.</b>" +
            (hint.CanFit ? "" : $" — {hint.Warning}") +
            $"  Остаток цели: {request.GoalRemaining} шт.{prev}",
            _text);

        GUILayout.BeginHorizontal();
        _mode = GUILayout.Toolbar(_mode, new[] { "Объём, шт.", "Выделить часы" }, GUILayout.Width(260));
        if (_mode == 0) _quantityText = GUILayout.TextField(_quantityText, 7, GUILayout.Width(90));
        else _hoursText = GUILayout.TextField(_hoursText, 5, GUILayout.Width(90));
        if (_mode == 0 && GUILayout.Button("Взять подсказку", GUILayout.Width(150)))
            _quantityText = hint.Quantity.ToString();
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Проверить"))
        {
            if (ApplyAmount(request))
                ShowValidation(planner.Check(request), false);
        }
        if (GUILayout.Button("Добавить в расписание"))
        {
            if (ApplyAmount(request))
            {
                bool added = planner.TryAdd(request, out TaskValidationResult result);
                ShowValidation(result, added);
            }
        }
        GUILayout.EndHorizontal();

        if (!string.IsNullOrEmpty(_message))
        {
            Color oldColor = GUI.color;
            GUI.color = _messageOk ? new Color(0.75f, 1f, 0.75f) : new Color(1f, 0.75f, 0.75f);
            GUILayout.Box(_message, _box);
            GUI.color = oldColor;
        }
    }

    private TaskRequest BuildRequest(WorkerData worker, OperationData op, ToolData tool)
    {
        var risks = new List<RiskFactor>();
        if (_mud == 1) risks.Add(FarmCatalog.Mud(false));
        if (_mud == 2) risks.Add(FarmCatalog.Mud(true));
        return planner.CreateRequest(worker, op, tool, _startHour, risks);
    }

    private bool ApplyAmount(TaskRequest request)
    {
        if (_mode == 0)
        {
            if (!int.TryParse(_quantityText.Trim(), out int q))
            {
                SetMessage("Объём должен быть целым числом штук.", false);
                return false;
            }
            request.Mode = TaskInputMode.Volume;
            request.Quantity = q;
        }
        else
        {
            string text = _hoursText.Trim().Replace(',', '.');
            if (!double.TryParse(text, System.Globalization.NumberStyles.Float,
                                 System.Globalization.CultureInfo.InvariantCulture, out double h))
            {
                SetMessage("Часы должны быть числом, например 2 или 1.5.", false);
                return false;
            }
            request.Mode = TaskInputMode.Hours;
            request.Hours = h;
        }
        return true;
    }

    private void ShowValidation(TaskValidationResult r, bool added)
    {
        string verdict = r.IsAllowed ? "РАЗРЕШЕНО" : "ЗАПРЕЩЕНО";
        string details = $"v' = {r.Speed:0.##} шт/ч, до {WorkDayLimiter.FormatHour(planner.settings.DayEndHour)} " +
                         $"осталось {r.RemainingHours:0.##} ч, Qmax = {r.MaxQuantity} шт. (с учётом цели — {r.AllowedQuantity}).";
        string tail = added ? " Задача добавлена в расписание." : "";
        SetMessage($"{verdict} [{r.Status}] {r.Message}\n{details}{tail}", r.IsAllowed);
    }

    private void SetMessage(string text, bool ok)
    {
        _message = text;
        _messageOk = ok;
    }

    // ------------------------------------------------------------------ расписание

    private void DrawSchedule()
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Расписание дня {planner.currentDay}", _header);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Очистить", GUILayout.Width(110)))
        {
            planner.ClearPlan();
            SetMessage("", true);
        }
        GUILayout.EndHorizontal();

        DrawTimeline();

        if (planner.Plan.Count == 0)
        {
            GUILayout.Label("<i>Задач нет. Поставьте задачу выше.</i>", _text);
            return;
        }

        string toRemove = null;
        foreach (WorkDayPlanner.PlannedTask p in planner.Plan.OrderBy(x => x.Task.StartHour))
        {
            ScheduledTask t = p.Task;
            GUILayout.BeginHorizontal();
            string tool = p.Request.Tool != null ? p.Request.Tool.Name : "руками";
            GUILayout.Label(
                $"{WorkDayLimiter.FormatHour(t.StartHour)}–{WorkDayLimiter.FormatHour(t.EndHour)}  " +
                $"<b>{p.Request.Worker.Name}</b>: {p.Request.Operation.Name}, {t.Quantity} шт., {tool}",
                _text);
            if (GUILayout.Button("✕", GUILayout.Width(32))) toRemove = t.Id;
            GUILayout.EndHorizontal();
        }
        if (toRemove != null) planner.Remove(toRemove);
    }

    /// <summary>Шкала 08:00–21:00: по строке на работника, задачи – цветными блоками.</summary>
    private void DrawTimeline()
    {
        WorkDaySettings s = planner.settings;
        double dayLength = s.DayEndHour - s.DayStartHour;
        if (dayLength <= 0) return;

        const float labelWidth = 120f;
        const float rowHeight = 24f;
        WorkerData[] workers = FarmCatalog.Workers;

        Rect area = GUILayoutUtility.GetRect(10, rowHeight * (workers.Length + 1), GUILayout.ExpandWidth(true));
        float x0 = area.x + labelWidth;
        float width = area.width - labelWidth;

        // Часовые отметки
        for (int h = Mathf.CeilToInt((float)s.DayStartHour); h <= s.DayEndHour; h++)
        {
            float x = x0 + (float)((h - s.DayStartHour) / dayLength) * width;
            GUI.Label(new Rect(x - 12, area.y, 40, rowHeight), h.ToString("00"));
        }

        for (int i = 0; i < workers.Length; i++)
        {
            float y = area.y + rowHeight * (i + 1);
            GUI.Label(new Rect(area.x, y, labelWidth, rowHeight), workers[i].Name);
            GUI.Box(new Rect(x0, y + 2, width, rowHeight - 4), GUIContent.none);

            Color old = GUI.color;
            GUI.color = WorkerColors[i % WorkerColors.Length];
            foreach (WorkDayPlanner.PlannedTask p in planner.Plan)
            {
                if (p.Task.WorkerId != workers[i].Id || p.Task.Day != planner.currentDay) continue;
                float a = x0 + (float)((p.Task.StartHour - s.DayStartHour) / dayLength) * width;
                float b = x0 + (float)((p.Task.EndHour - s.DayStartHour) / dayLength) * width;
                GUI.Box(new Rect(a, y + 2, Mathf.Max(3f, b - a), rowHeight - 4), $"{p.Task.Quantity}");
            }
            GUI.color = old;
        }
    }

    // ------------------------------------------------------------------ выполнение дня

    private void DrawExecution()
    {
        GUILayout.Label("Выполнить день", _header);
        _weather = GUILayout.Toolbar(_weather, new[] { "Ясно", "Дождь в окне R1–R2 (×0.70)", "Гроза (пример)" });

        if (_weather == 1)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Дождь с <b>{WorkDayLimiter.FormatHour(_rainFrom)}</b>", _text, GUILayout.Width(130));
            _rainFrom = Mathf.Round(GUILayout.HorizontalSlider(_rainFrom, 8f, 21f) * 4f) / 4f;
            GUILayout.Label($"до <b>{WorkDayLimiter.FormatHour(_rainTo)}</b>", _text, GUILayout.Width(90));
            _rainTo = Mathf.Round(GUILayout.HorizontalSlider(_rainTo, 8f, 21f) * 4f) / 4f;
            GUILayout.EndHorizontal();
            if (_rainTo < _rainFrom) _rainTo = _rainFrom;
            _cloak = GUILayout.Toggle(_cloak, "У работников есть плащи");
        }
        else if (_weather == 2)
        {
            _shelter = GUILayout.Toggle(_shelter, "Есть укрытие");
        }

        GUI.enabled = planner.Plan.Count > 0;
        if (GUILayout.Button("Выполнить день"))
        {
            var dayRisks = new List<RiskFactor>();
            if (_weather == 1) dayRisks.Add(FarmCatalog.Rain(_rainFrom, _rainTo, _cloak));
            if (_weather == 2) dayRisks.Add(FarmCatalog.Storm(_shelter));
            planner.ExecuteDay(dayRisks);
        }
        GUI.enabled = true;

        IReadOnlyList<WorkDayPlanner.TaskExecution> results = planner.LastExecution;
        if (results.Count == 0) return;

        int planned = 0, done = 0, returned = 0;
        foreach (WorkDayPlanner.TaskExecution e in results)
        {
            ScheduledTask t = e.Planned.Task;
            ExecutionResult r = e.Result;
            string color = r.Outcome == ExecutionOutcome.Completed ? "#8f8" : "#f99";
            GUILayout.Label(
                $"{WorkDayLimiter.FormatHour(t.StartHour)}–{WorkDayLimiter.FormatHour(t.EndHour)} " +
                $"{e.Planned.Request.Worker.Name}: {e.Planned.Request.Operation.Name} — " +
                $"<color={color}>{r.Outcome}</color>. {r.Message}",
                _text);
            planned += t.Quantity;
            done += r.CompletedQuantity;
            returned += r.ReturnedToGoal;
        }
        GUILayout.Label(
            $"<b>Итого:</b> запланировано {planned} шт., сделано {done} шт., вернуть в цели {returned} шт. " +
            "<i>Расписание не меняется — день можно прогнать ещё раз с другой погодой.</i>",
            _text);
    }
}
