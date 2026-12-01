using System.Collections.Generic;
using System.Linq;
using Planner;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using K = PlannerUiKit;

/// <summary>
/// Отдельный экран «Планировщик» (алгоритм 7 «Ограничение работы до 21:00»).
/// На карте его открывает кнопка «Планировщик фермы» (или F2), в шапке экрана – вкладки «Карта / Планировщик».
/// Слева – постановка задачи, в центре – график дня и список задач, справа – предметы,
/// условия поля и выполнение дня с погодой.
/// </summary>
public class PlannerScreen : MonoBehaviour
{
    public WorkDayPlanner planner;
    public KeyCode toggleKey = KeyCode.F2;

    private static PlannerScreen s_Instance;

    // ---- состояние формы ----
    private int _workerIndex;
    private int _operationIndex;
    private int _toolIndex = 1;   // 0 – руками
    private int _startHour = 9;
    private TaskInputMode _mode = TaskInputMode.Volume;
    private int _quantity = 100;
    private float _hours = 2f;
    private string _notice;        // результат последнего «Добавить»
    private bool _noticeOk;

    // ---- выполнение дня ----
    private WorkDayPlanner.DayWeather _weather = WorkDayPlanner.DayWeather.Clear;
    private int _rainFrom = 19;
    private int _rainTo = 20;

    // ---- UI ----
    private bool _open;
    private GameObject _screen;
    private RectTransform _openButton;
    private RectTransform _chips;
    private RectTransform _goals;
    private RectTransform _form;
    private RectTransform _listContent;
    private TextMeshProUGUI _listTitle;
    private RectTransform _side;
    private PlannerTimeline _timeline;

    public static bool IsOpen => s_Instance != null && s_Instance._open;

    /// <summary>
    /// Нужно ли карте игнорировать клик: экран планировщика открыт или курсор над кнопкой его открытия.
    /// </summary>
    public static bool BlocksMapInput(Vector3 mousePosition)
    {
        if (s_Instance == null) return false;
        if (s_Instance._open) return true;
        return s_Instance._openButton != null &&
               s_Instance._openButton.gameObject.activeInHierarchy &&
               RectTransformUtility.RectangleContainsScreenPoint(s_Instance._openButton, mousePosition, null);
    }

    private void OnEnable()
    {
        s_Instance = this;
    }

    private void OnDisable()
    {
        if (s_Instance == this) s_Instance = null;
    }

    private void Start()
    {
        if (planner == null) planner = GetComponent<WorkDayPlanner>();
        if (planner == null)
        {
            Debug.LogWarning("[PlannerScreen] Не найден WorkDayPlanner – экран планировщика отключён.");
            enabled = false;
            return;
        }

        BuildUi();
        planner.ScheduleChanged += Refresh;
        planner.DayExecuted += OnDayExecuted;
        SetOpen(false);
    }

    private void OnDestroy()
    {
        if (planner == null) return;
        planner.ScheduleChanged -= Refresh;
        planner.DayExecuted -= OnDayExecuted;
    }

    private void Update()
    {
        if (Input.GetKeyDown(toggleKey)) SetOpen(!_open);
        else if (_open && Input.GetKeyDown(KeyCode.Escape)) SetOpen(false);
    }

    public void SetOpen(bool open)
    {
        _open = open;
        if (_screen != null) _screen.SetActive(open);
        if (_openButton != null) _openButton.gameObject.SetActive(!open);
        if (open) Refresh();
    }

    private void OnDayExecuted(IReadOnlyList<WorkDayPlanner.TaskExecution> _)
    {
        Refresh();
    }

    // ================================================================== каркас

    private void BuildUi()
    {
        var canvasGo = new GameObject("PlannerCanvas", typeof(RectTransform));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        // Кнопка на карте
        Button open = K.MakeButton(canvasGo.transform, "Планировщик фермы  ·  F2", K.Accent, () => SetOpen(true), 24);
        _openButton = (RectTransform)open.transform;
        _openButton.anchorMin = _openButton.anchorMax = Vector2.zero;
        _openButton.pivot = Vector2.zero;
        _openButton.anchoredPosition = new Vector2(24, 24);
        _openButton.sizeDelta = new Vector2(320, 62);

        // Экран
        Image bg = K.Panel(canvasGo.transform, "PlannerScreen", K.Background, false);
        bg.raycastTarget = true; // клики не проходят на карту и её интерфейс
        K.Stretch(bg.rectTransform);
        _screen = bg.gameObject;
        Transform root = bg.transform;

        BuildHeader(root);
        BuildGoalsStrip(root);

        const float top = 196f, pad = 24f, gap = 20f, leftW = 500f, rightW = 410f;
        RectTransform left = K.Anchor(K.NewRect(root, "Left"), Vector2.zero, new Vector2(0, 1),
                                      new Vector2(pad, pad), new Vector2(pad + leftW, -top));
        RectTransform right = K.Anchor(K.NewRect(root, "Right"), new Vector2(1, 0), Vector2.one,
                                       new Vector2(-pad - rightW, pad), new Vector2(-pad, -top));
        RectTransform center = K.Anchor(K.NewRect(root, "Center"), Vector2.zero, Vector2.one,
                                        new Vector2(pad + leftW + gap, pad), new Vector2(-pad - rightW - gap, -top));

        _form = Card(left, "Новая задача", "Алгоритм проверяет, успеет ли работник до 21:00");
        _side = Card(right, "Предметы и условия", "Нейтрализаторы рисков – отдельно от задач");
        BuildCenter(center);
    }

    /// <summary>Карточка с заголовком и прокручиваемым содержимым; возвращает контейнер содержимого.</summary>
    private static RectTransform Card(RectTransform parent, string title, string subtitle)
    {
        Image card = K.Panel(parent, "Card " + title, K.Card);
        K.Stretch(card.rectTransform);
        TextMeshProUGUI t = K.Label(card.transform, $"<b>{title}</b>\n<size=70%><color={K.Hex(K.TextMuted)}>{subtitle}</color></size>",
                                    26, K.TextMain, TextAlignmentOptions.TopLeft);
        K.Anchor(t.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -70), new Vector2(-20, -14));

        RectTransform scrollHost = K.Stretch(K.NewRect(card.transform, "Body"), 16, 78, 16, 16);
        return K.ScrollList(scrollHost, 12);
    }

    private void BuildHeader(Transform root)
    {
        Image header = K.Panel(root, "Header", K.Card);
        K.Anchor(header.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -92), new Vector2(-24, -16));
        K.Row(header, 14, 10);

        // Вкладки
        Button mapTab = K.MakeButton(header.transform, "Карта", K.CardRaised, () => SetOpen(false), 22, K.TextMuted);
        K.Size(mapTab, 150);
        Button planTab = K.MakeButton(header.transform, "Планировщик", K.Accent, null, 22);
        K.Size(planTab, 190);

        TextMeshProUGUI title = K.Label(header.transform,
            "<b>Рабочий день фермы</b>  <size=70%><color=" + K.Hex(K.TextMuted) + ">алгоритм 7 · работа только с 08:00 до 21:00</color></size>",
            28, K.TextMain);
        K.Size(title, -1, -1, 1);

        _chips = K.NewRect(header.transform, "Chips");
        K.Row(_chips, 8);
        K.Size(_chips, 640);
    }

    private void BuildGoalsStrip(Transform root)
    {
        _goals = K.Anchor(K.NewRect(root, "Goals"), new Vector2(0, 1), new Vector2(1, 1),
                          new Vector2(24, -182), new Vector2(-24, -104));
        HorizontalLayoutGroup row = K.Row(_goals, 20);
        row.childForceExpandWidth = true;
    }

    private void BuildCenter(RectTransform center)
    {
        // График
        Image chartCard = K.Panel(center, "Chart", K.Card);
        K.Anchor(chartCard.rectTransform, new Vector2(0, 0.42f), Vector2.one, new Vector2(0, 10), Vector2.zero);
        TextMeshProUGUI chartTitle = K.Label(chartCard.transform, "<b>График дня</b>", 26, K.TextMain, TextAlignmentOptions.TopLeft);
        K.Anchor(chartTitle.rectTransform, new Vector2(0, 1), new Vector2(0.4f, 1), new Vector2(20, -50), new Vector2(0, -14));

        RectTransform legend = K.Anchor(K.NewRect(chartCard.transform, "Legend"), new Vector2(0.3f, 1), Vector2.one,
                                        new Vector2(0, -48), new Vector2(-16, -14));
        HorizontalLayoutGroup lg = K.Row(legend, 14);
        lg.childAlignment = TextAnchor.MiddleRight;
        LegendItem(legend, K.Wheat, "пшеница");
        LegendItem(legend, K.Pumpkin, "тыквы");
        LegendItem(legend, K.Good, "новая задача");
        LegendItem(legend, new Color(0.45f, 0.65f, 1f), "дождь");
        LegendItem(legend, K.Bad, "после 21:00");

        RectTransform chartArea = K.Stretch(K.NewRect(chartCard.transform, "Timeline"), 16, 60, 16, 16);
        _timeline = new PlannerTimeline(chartArea);

        // Список задач
        Image listCard = K.Panel(center, "Tasks", K.Card);
        K.Anchor(listCard.rectTransform, Vector2.zero, new Vector2(1, 0.42f), Vector2.zero, new Vector2(0, -10));
        _listTitle = K.Label(listCard.transform, "", 26, K.TextMain, TextAlignmentOptions.TopLeft);
        K.Anchor(_listTitle.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(20, -50), new Vector2(-180, -14));
        Button clear = K.MakeButton(listCard.transform, "Очистить", K.CardRaised, () => { _notice = null; planner.ClearPlan(); }, 18, K.TextMuted);
        K.Anchor((RectTransform)clear.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-150, -50), new Vector2(-16, -14));

        RectTransform listHost = K.Stretch(K.NewRect(listCard.transform, "Body"), 16, 60, 16, 16);
        _listContent = K.ScrollList(listHost, 6);
    }

    private static void LegendItem(Transform parent, Color color, string text)
    {
        RectTransform item = K.NewRect(parent, "Legend");
        K.Row(item, 6);
        Image sw = K.Panel(item, "Swatch", color);
        K.Size(sw, 16, 16);
        HorizontalLayoutGroup h = item.GetComponent<HorizontalLayoutGroup>();
        h.childForceExpandHeight = false;
        h.childAlignment = TextAnchor.MiddleLeft;
        TextMeshProUGUI t = K.Label(item, text, 16, K.TextMuted);
        t.enableWordWrapping = false;
        K.Size(t, t.GetPreferredValues(text).x + 4, 24);
    }

    // ================================================================== обновление

    private void Refresh()
    {
        if (!_open || _screen == null) return;

        TaskRequest request = BuildRequest();
        TaskValidationResult check = planner.Check(request);

        RefreshChips();
        RefreshGoals();
        RefreshForm(request, check);
        RefreshTimeline(request, check);
        RefreshList();
        RefreshSide();
    }

    private TaskRequest BuildRequest()
    {
        WorkerData worker = FarmCatalog.Workers[_workerIndex];
        OperationData op = FarmCatalog.Operations[_operationIndex];
        ToolData[] tools = FarmCatalog.ToolsFor(op);
        ToolData tool = _toolIndex > 0 && _toolIndex <= tools.Length ? tools[_toolIndex - 1] : null;

        TaskRequest r = planner.CreateRequest(worker, op, tool, _startHour);
        r.Mode = _mode;
        r.Quantity = _quantity;
        r.Hours = _hours;
        return r;
    }

    // ---- шапка ----

    private void RefreshChips()
    {
        K.Clear(_chips);
        DayConditions c = planner.GetDayConditions();
        Chip("Погода", c.WeatherCoefficient);
        Chip("Состояние", c.StateCoefficient);
        Chip("Событие дня", c.DayEventCoefficient);
        Chip("Работоспособность", c.Workability, true);
    }

    private void Chip(string name, double value, bool strong = false)
    {
        Color accent = value < 0.999 ? K.Warn : K.Good;
        Image chip = K.Panel(_chips, "Chip", strong ? new Color(accent.r, accent.g, accent.b, 0.18f) : K.CardRaised);
        TextMeshProUGUI t = K.Label(chip.transform,
            $"<size=75%><color={K.Hex(K.TextMuted)}>{name}</color></size>\n<b><color={K.Hex(accent)}>×{value:0.00}</color></b>",
            20, K.TextMain, TextAlignmentOptions.Center);
        t.enableWordWrapping = false;
        K.Stretch(t.rectTransform, 6, 2, 6, 2);
        K.Size(chip, strong ? 190 : 140);
    }

    // ---- цели ----

    private void RefreshGoals()
    {
        K.Clear(_goals);
        GoalCard("Пшеница", K.Wheat, FarmCatalog.WheatGoal,
                 new[] { FarmCatalog.WheatCut, FarmCatalog.WheatCollect, FarmCatalog.WheatHaul });
        GoalCard("Тыквы", K.Pumpkin, FarmCatalog.PumpkinGoal,
                 new[] { FarmCatalog.PumpkinCut, FarmCatalog.PumpkinCollect, FarmCatalog.PumpkinHaul });
        DayCard();
    }

    private void GoalCard(string crop, Color color, int goal, OperationData[] chain)
    {
        Image card = K.Panel(_goals, "Goal " + crop, K.Card);
        K.Row(card, 14, 12);
        K.Size(card, -1, -1, 1);

        Image stripe = K.Panel(card.transform, "Stripe", color);
        K.Size(stripe, 6);
        TextMeshProUGUI name = K.Label(card.transform, $"<b>{crop}</b>\n<size=70%><color={K.Hex(K.TextMuted)}>цель {goal} шт</color></size>", 22, K.TextMain);
        K.Size(name, 120);

        foreach (OperationData op in chain)
        {
            int planned = planner.Planned(op);
            RectTransform cell = K.NewRect(card.transform, "Stage");
            K.Size(cell, -1, -1, 1);
            TextMeshProUGUI label = K.Label(cell, $"{PlannerTimeline.ShortOperation(op)}  <b>{planned}</b>/{goal}", 16, K.TextMuted,
                                            TextAlignmentOptions.TopLeft);
            K.Anchor(label.rectTransform, new Vector2(0, 0.45f), Vector2.one);
            Image track = K.Panel(cell, "Track", K.CardRaised);
            K.Anchor(track.rectTransform, Vector2.zero, new Vector2(1, 0.4f));
            float f = goal > 0 ? Mathf.Clamp01((float)planned / goal) : 0f;
            if (f > 0)
            {
                Image fill = K.Panel(track.transform, "Fill", color);
                K.Anchor(fill.rectTransform, Vector2.zero, new Vector2(f, 1));
            }
        }
    }

    private void DayCard()
    {
        Image card = K.Panel(_goals, "Day", K.Card);
        K.Size(card, 380);
        int valid = planner.Plan.Count(p => p.IsValid);
        int broken = planner.Plan.Count - valid;
        double busy = planner.Plan.Where(p => p.IsValid).Sum(p => p.Task.EndHour - p.Task.StartHour);
        double capacity = planner.settings.WorkDayLength * FarmCatalog.Workers.Length;
        string brokenText = broken > 0 ? $"  <color={K.Hex(K.Bad)}>· не помещаются: {broken}</color>" : "";
        TextMeshProUGUI t = K.Label(card.transform,
            $"<b>День {planner.currentDay}</b>  <size=75%><color={K.Hex(K.TextMuted)}>задач: {valid}{brokenText}</color></size>\n" +
            $"<size=80%>занято {busy:0.#} ч из {capacity:0} ч рабочего времени</size>",
            21, K.TextMain);
        K.Stretch(t.rectTransform, 16, 6, 12, 6);
    }

    // ---- форма новой задачи ----

    private void RefreshForm(TaskRequest request, TaskValidationResult check)
    {
        K.Clear(_form);
        OperationData op = request.Operation;

        Section(_form, "Работник");
        RectTransform workers = K.RowBox(_form, 50);
        for (int i = 0; i < FarmCatalog.Workers.Length; i++)
        {
            int index = i;
            WorkerData w = FarmCatalog.Workers[i];
            bool selected = i == _workerIndex;
            Button b = K.MakeButton(workers, $"{w.Name}  <size=75%>×{w.WorkerCoefficient:0.#}</size>",
                                    selected ? K.WorkerColors[i % K.WorkerColors.Length] : K.CardRaised,
                                    () => { _workerIndex = index; ChangedForm(); }, 19,
                                    selected ? Color.white : K.TextMuted);
            K.Size(b, -1, -1, 1);
        }

        Section(_form, "Операция");
        RectTransform cropsHeader = K.RowBox(_form, 22);
        HeaderCell(cropsHeader, "Пшеница", K.Wheat);
        HeaderCell(cropsHeader, "Тыквы", K.Pumpkin);
        OperationData[] wheat = { FarmCatalog.WheatCut, FarmCatalog.WheatCollect, FarmCatalog.WheatHaul };
        OperationData[] pumpkin = { FarmCatalog.PumpkinCut, FarmCatalog.PumpkinCollect, FarmCatalog.PumpkinHaul };
        for (int r = 0; r < 3; r++)
        {
            RectTransform row = K.RowBox(_form, 46);
            OperationButton(row, wheat[r]);
            OperationButton(row, pumpkin[r]);
        }

        Section(_form, "Инструмент");
        RectTransform toolsRow = K.RowBox(_form, 44);
        ToolData[] tools = FarmCatalog.ToolsFor(op);
        Segment(toolsRow, "Руками", _toolIndex == 0, () => { _toolIndex = 0; ChangedForm(); });
        for (int i = 0; i < tools.Length; i++)
        {
            int index = i + 1;
            Segment(toolsRow, $"{tools[i].Name}  ×{tools[i].ToolCoefficient:0.#}", _toolIndex == index,
                    () => { _toolIndex = index; ChangedForm(); });
        }

        Section(_form, "Начало работы");
        RectTransform startRow = K.RowBox(_form, 48);
        Stepper(startRow, $"{_startHour:00}:00",
                () => { _startHour = Mathf.Max(8, _startHour - 1); ChangedForm(); },
                () => { _startHour = Mathf.Min(20, _startHour + 1); ChangedForm(); });
        TextMeshProUGUI left = K.Label(startRow, $"до 21:00 осталось <b>{21 - _startHour} ч</b>", 17, K.TextMuted);
        K.Size(left, -1, -1, 1);

        Section(_form, "Сколько работать");
        RectTransform modeRow = K.RowBox(_form, 40);
        Segment(modeRow, "Объём, шт", _mode == TaskInputMode.Volume, () => { _mode = TaskInputMode.Volume; ChangedForm(); });
        Segment(modeRow, "Выделить часы", _mode == TaskInputMode.Hours, () => { _mode = TaskInputMode.Hours; ChangedForm(); });

        RectTransform amountRow = K.RowBox(_form, 48);
        if (_mode == TaskInputMode.Volume)
        {
            SmallButton(amountRow, "−10", () => { _quantity = Mathf.Max(1, _quantity - 10); ChangedForm(); });
            SmallButton(amountRow, "−1", () => { _quantity = Mathf.Max(1, _quantity - 1); ChangedForm(); });
            ValueBox(amountRow, $"{_quantity} шт");
            SmallButton(amountRow, "+1", () => { _quantity += 1; ChangedForm(); });
            SmallButton(amountRow, "+10", () => { _quantity += 10; ChangedForm(); });
        }
        else
        {
            SmallButton(amountRow, "−½ ч", () => { _hours = Mathf.Max(0.5f, _hours - 0.5f); ChangedForm(); });
            ValueBox(amountRow, $"{_hours:0.#} ч");
            SmallButton(amountRow, "+½ ч", () => { _hours = Mathf.Min(13f, _hours + 0.5f); ChangedForm(); });
        }

        // Подсказка (формула 11) и ограничения
        VolumeSuggestion hint = planner.Suggest(request);
        string prev = request.AvailableFromPreviousOperation.HasValue
            ? $" · от прошлой операции: <b>{request.AvailableFromPreviousOperation.Value}</b>"
            : "";
        Image info = K.Panel(_form, "Info", K.CardRaised);
        K.Size(info, -1, 70);
        TextMeshProUGUI infoText = K.Label(info.transform,
            $"<color={K.Hex(K.TextMuted)}>Скорость</color> <b>{check.Speed:0.#} шт/ч</b> · <color={K.Hex(K.TextMuted)}>успеть до 21:00</color> <b>{check.MaxQuantity} шт</b>\n" +
            $"<size=85%><color={K.Hex(K.TextMuted)}>Остаток цели: <b>{request.GoalRemaining}</b>{prev}</color></size>",
            17, K.TextMain);
        K.Stretch(infoText.rectTransform, 12, 6, 12, 6);

        if (_mode == TaskInputMode.Volume && hint.Quantity > 0)
        {
            Button useHint = K.MakeButton(_form, $"Подставить подсказку: {hint.Quantity} шт", K.CardRaised,
                                          () => { _quantity = hint.Quantity; ChangedForm(); }, 18, K.AccentBright);
            K.Size(useHint, -1, 40);
        }

        Section(_form, "Если не помещается до 21:00");
        RectTransform policyRow = K.RowBox(_form, 40);
        Segment(policyRow, "Запретить", planner.settings.Overflow == OverflowPolicy.Reject,
                () => { planner.settings.Overflow = OverflowPolicy.Reject; ChangedForm(); });
        Segment(policyRow, "Урезать объём", planner.settings.Overflow == OverflowPolicy.ClampToMax,
                () => { planner.settings.Overflow = OverflowPolicy.ClampToMax; ChangedForm(); });

        // Живая проверка
        ResultBox(_form, check, false);

        Button add = K.MakeButton(_form, "Добавить в график", check.IsAllowed ? K.Good : K.CardRaised, AddTask, 24,
                                  check.IsAllowed ? Color.white : K.TextMuted);
        add.interactable = check.IsAllowed;
        K.Size(add, -1, 58);

        if (!string.IsNullOrEmpty(_notice))
        {
            TextMeshProUGUI n = K.Label(_form, _notice, 17, _noticeOk ? K.Good : K.Bad);
            K.Size(n, -1, 28);
        }
    }

    private void AddTask()
    {
        TaskRequest request = BuildRequest();
        bool added = planner.TryAdd(request, out TaskValidationResult result);
        _noticeOk = added;
        _notice = added
            ? $"✓ Добавлено: {PlannerTimeline.ShortOperation(request.Operation).ToLower()} {result.Quantity} шт, " +
              $"{WorkDayLimiter.FormatHour(result.StartHour)}–{WorkDayLimiter.FormatHour(result.EndHour)}"
            : result.Message;
        if (added)
        {
            // Следующая задача этого работника – сразу после добавленной.
            _startHour = Mathf.Clamp(Mathf.CeilToInt((float)result.EndHour - 0.001f), 8, 20);
        }
        Refresh();
    }

    private void ChangedForm()
    {
        _notice = null;
        Refresh();
    }

    private void OperationButton(Transform row, OperationData op)
    {
        int index = System.Array.IndexOf(FarmCatalog.Operations, op);
        bool selected = index == _operationIndex;
        Color crop = K.CropColor(op);
        Button b = K.MakeButton(row, $"{PlannerTimeline.ShortOperation(op)}  <size=75%>{op.Productivity:0} шт/ч</size>",
                                selected ? crop : K.CardRaised,
                                () =>
                                {
                                    if (_operationIndex != index)
                                    {
                                        _operationIndex = index;
                                        _toolIndex = FarmCatalog.ToolsFor(FarmCatalog.Operations[index]).Length > 0 ? 1 : 0;
                                    }
                                    ChangedForm();
                                }, 18, selected ? new Color(0.1f, 0.08f, 0.05f) : K.TextMain);
        K.Size(b, -1, -1, 1);
    }

    private void ResultBox(Transform parent, TaskValidationResult r, bool compact)
    {
        Color c = r.IsAllowed ? (r.WasClamped ? K.Warn : K.Good) : K.Bad;
        Image box = K.Panel(parent, "Result", new Color(c.r, c.g, c.b, 0.14f));
        K.Row(box, 10, 0);
        K.Size(box, -1, compact ? 60 : 84);
        Image stripe = K.Panel(box.transform, "Stripe", c);
        K.Size(stripe, 6);
        string verdict = r.IsAllowed ? (r.WasClamped ? "Поместится с урезанием" : "Помещается в день") : "Не помещается";
        TextMeshProUGUI t = K.Label(box.transform, $"<b><color={K.Hex(c)}>{verdict}</color></b>\n<size=85%>{r.Message}</size>",
                                    18, K.TextMain);
        t.margin = new Vector4(0, 6, 10, 6);
        K.Size(t, -1, -1, 1);
    }

    // ---- график ----

    private void RefreshTimeline(TaskRequest request, TaskValidationResult check)
    {
        var ghost = new PlannerTimeline.Ghost();
        bool inDay = check.Status != TaskCheckStatus.StartOutsideWorkDay && check.Status != TaskCheckStatus.InvalidInput;
        if (inDay && check.Speed > 0)
        {
            double start = check.StartHour;
            double end;
            if (check.IsAllowed) end = check.EndHour;
            else if (request.Mode == TaskInputMode.Hours) end = start + request.Hours;
            else end = start + request.Quantity / check.Speed;

            ghost.Show = true;
            ghost.Allowed = check.IsAllowed;
            ghost.WorkerId = request.Worker.Id;
            ghost.Start = start;
            ghost.End = end;
            ghost.Caption = check.IsAllowed ? "новая" : $"до {WorkDayLimiter.FormatHour(end)}";
        }
        _timeline.Render(planner, ghost, _weather == WorkDayPlanner.DayWeather.Rain, _rainFrom, _rainTo);
    }

    // ---- список задач ----

    private void RefreshList()
    {
        K.Clear(_listContent);
        int count = planner.Plan.Count;
        _listTitle.text = $"<b>Задачи</b>  <size=70%><color={K.Hex(K.TextMuted)}>{count}</color></size>";

        if (count == 0)
        {
            TextMeshProUGUI empty = K.Label(_listContent, "Пока пусто. Соберите задачу слева и нажмите «Добавить в график».", 18, K.TextMuted);
            K.Size(empty, -1, 40);
            return;
        }

        foreach (WorkDayPlanner.PlannedTask p in planner.Plan.OrderBy(x => x.Task.StartHour))
        {
            ScheduledTask t = p.Task;
            ExecutionResult result = planner.LastResultOf(p);
            Image row = K.Panel(_listContent, "Task", p.IsValid ? K.CardRaised : new Color(K.Bad.r, K.Bad.g, K.Bad.b, 0.16f));
            K.Row(row, 12, 0);
            K.Size(row, -1, 52);

            Image stripe = K.Panel(row.transform, "Stripe", K.CropColor(p.Request.Operation));
            K.Size(stripe, 6);

            TextMeshProUGUI time = K.Label(row.transform, $"<b>{WorkDayLimiter.FormatHour(t.StartHour)}–{WorkDayLimiter.FormatHour(t.EndHour)}</b>", 18, K.TextMain);
            K.Size(time, 120);
            TextMeshProUGUI who = K.Label(row.transform, p.Request.Worker.Name, 17,
                                          K.WorkerColors[System.Array.IndexOf(FarmCatalog.Workers, p.Request.Worker) % K.WorkerColors.Length]);
            K.Size(who, 120);

            string tool = p.Request.Tool != null ? p.Request.Tool.Name.ToLower() : "руками";
            string risks = p.Request.Risks != null && p.Request.Risks.Count > 0
                ? " · " + string.Join(", ", p.Request.Risks.Select(r => r.IsNeutralized ? r.Name.ToLower() + " (защита)" : r.Name.ToLower()))
                : "";
            TextMeshProUGUI what = K.Label(row.transform,
                $"{p.Request.Operation.Name} · <b>{t.Quantity} шт</b>\n<size=80%><color={K.Hex(K.TextMuted)}>{tool}{risks}</color></size>",
                17, K.TextMain);
            K.Size(what, -1, -1, 1);

            string status;
            Color statusColor;
            if (!p.IsValid) { status = p.Issue; statusColor = K.Bad; }
            else if (result != null)
            {
                status = PlannerTimeline.OutcomeShort(result) +
                         (result.ReturnedToGoal > 0 ? $", в цель {result.ReturnedToGoal}" : "");
                statusColor = result.Outcome == ExecutionOutcome.Completed ? K.Good : K.Warn;
            }
            else if (!string.IsNullOrEmpty(p.Issue)) { status = p.Issue; statusColor = K.Warn; }
            else { status = "в плане"; statusColor = K.TextMuted; }
            TextMeshProUGUI st = K.Label(row.transform, status, 15, statusColor);
            K.Size(st, 210);

            string id = t.Id;
            Button del = K.MakeButton(row.transform, "✕", new Color(1, 1, 1, 0.06f), () => { _notice = null; planner.Remove(id); }, 18, K.TextMuted);
            K.Size(del, 40);
        }
    }

    // ---- правая колонка ----

    private void RefreshSide()
    {
        K.Clear(_side);

        Section(_side, "Предметы");
        ItemRow(_side, "С", "Сапоги", "Грязь не замедляет работу (иначе ×0.70)", planner.hasBoots, K.Wheat,
                () => planner.SetItems(!planner.hasBoots, planner.hasCloak, planner.hasShelter, planner.fieldIsMuddy));
        ItemRow(_side, "П", "Плащи", "Дождь не замедляет работу (иначе ×0.70)", planner.hasCloak, K.AccentBright,
                () => planner.SetItems(planner.hasBoots, !planner.hasCloak, planner.hasShelter, planner.fieldIsMuddy));
        ItemRow(_side, "У", "Укрытие", "Гроза не останавливает работу", planner.hasShelter, new Color(0.68f, 0.48f, 0.93f),
                () => planner.SetItems(planner.hasBoots, planner.hasCloak, !planner.hasShelter, planner.fieldIsMuddy));

        Section(_side, "Условия поля");
        ItemRow(_side, "Г", "Грязь на поле", "Постоянный риск для всех задач", planner.fieldIsMuddy, new Color(0.55f, 0.4f, 0.28f),
                () => planner.SetItems(planner.hasBoots, planner.hasCloak, planner.hasShelter, !planner.fieldIsMuddy));
        if (planner.fieldIsMuddy && !planner.hasBoots)
        {
            TextMeshProUGUI warn = K.Label(_side, "Без сапог все задачи идут медленнее – график пересчитан.", 15, K.Warn);
            K.Size(warn, -1, 40);
        }

        Section(_side, "Погода на день");
        RectTransform weather = K.RowBox(_side, 44);
        Segment(weather, "Ясно", _weather == WorkDayPlanner.DayWeather.Clear, () => SetWeather(WorkDayPlanner.DayWeather.Clear));
        Segment(weather, "Дождь", _weather == WorkDayPlanner.DayWeather.Rain, () => SetWeather(WorkDayPlanner.DayWeather.Rain));
        Segment(weather, "Гроза", _weather == WorkDayPlanner.DayWeather.Storm, () => SetWeather(WorkDayPlanner.DayWeather.Storm));

        if (_weather == WorkDayPlanner.DayWeather.Rain)
        {
            RectTransform from = K.RowBox(_side, 44);
            TextMeshProUGUI l1 = K.Label(from, "Дождь с", 17, K.TextMuted);
            K.Size(l1, 90);
            Stepper(from, $"{_rainFrom:00}:00",
                    () => { _rainFrom = Mathf.Max(8, _rainFrom - 1); Refresh(); },
                    () => { _rainFrom = Mathf.Min(20, _rainFrom + 1); _rainTo = Mathf.Max(_rainTo, _rainFrom + 1); Refresh(); });
            RectTransform to = K.RowBox(_side, 44);
            TextMeshProUGUI l2 = K.Label(to, "до", 17, K.TextMuted);
            K.Size(l2, 90);
            Stepper(to, $"{_rainTo:00}:00",
                    () => { _rainTo = Mathf.Max(_rainFrom + 1, _rainTo - 1); Refresh(); },
                    () => { _rainTo = Mathf.Min(21, _rainTo + 1); Refresh(); });
        }

        string protection = _weather == WorkDayPlanner.DayWeather.Rain
            ? (planner.hasCloak ? "Плащи есть – дождь не помешает." : "Без плащей в окне дождя скорость ×0.70.")
            : _weather == WorkDayPlanner.DayWeather.Storm
                ? (planner.hasShelter ? "Есть укрытие – гроза не остановит работу." : "Без укрытия гроза остановит все задачи.")
                : "Риски погоды не действуют.";
        TextMeshProUGUI p = K.Label(_side, protection, 15, K.TextMuted);
        K.Size(p, -1, 26);

        int valid = planner.Plan.Count(x => x.IsValid);
        Button run = K.MakeButton(_side, "▶  Выполнить день", valid > 0 ? K.Accent : K.CardRaised,
                                  () => planner.ExecuteDay(_weather, _rainFrom, _rainTo), 26,
                                  valid > 0 ? Color.white : K.TextMuted);
        run.interactable = valid > 0;
        K.Size(run, -1, 62);

        IReadOnlyList<WorkDayPlanner.TaskExecution> results = planner.LastExecution;
        if (results.Count > 0)
        {
            int planned = results.Sum(e => e.Planned.Task.Quantity);
            int done = results.Sum(e => e.Result.CompletedQuantity);
            int back = results.Sum(e => e.Result.ReturnedToGoal);
            Image box = K.Panel(_side, "DayResult", K.CardRaised);
            K.Size(box, -1, 96);
            TextMeshProUGUI t = K.Label(box.transform,
                $"<b>Итог дня</b>\n<color={K.Hex(K.Good)}>сделано {done}</color> из {planned} шт" +
                (back > 0 ? $"\n<color={K.Hex(K.Bad)}>вернуть в цели {back} шт</color>" : "\nвсё выполнено"),
                18, K.TextMain);
            K.Stretch(t.rectTransform, 14, 8, 14, 8);
        }
    }

    private void SetWeather(WorkDayPlanner.DayWeather weather)
    {
        _weather = weather;
        Refresh();
    }

    private static void ItemRow(Transform parent, string badge, string name, string description, bool on, Color color,
                                System.Action toggle)
    {
        Button row = K.MakeButton(parent, "", on ? new Color(color.r, color.g, color.b, 0.16f) : K.CardRaised, toggle);
        K.Size(row, -1, 66);
        // MakeButton создаёт пустую подпись – убираем её и раскладываем строку сами
        GameObject emptyLabel = row.transform.GetChild(0).gameObject;
        emptyLabel.SetActive(false);
        Object.Destroy(emptyLabel);
        K.Row(row, 12, 10);

        Image b = K.Panel(row.transform, "Badge", on ? color : new Color(1, 1, 1, 0.08f));
        K.Size(b, 44);
        TextMeshProUGUI bt = K.Label(b.transform, $"<b>{badge}</b>", 22, on ? new Color(0.08f, 0.08f, 0.1f) : K.TextMuted,
                                     TextAlignmentOptions.Center);
        K.Stretch(bt.rectTransform);

        TextMeshProUGUI text = K.Label(row.transform, $"<b>{name}</b>\n<size=80%><color={K.Hex(K.TextMuted)}>{description}</color></size>",
                                       18, K.TextMain);
        K.Size(text, -1, -1, 1);

        // Переключатель
        RectTransform switchBox = K.NewRect(row.transform, "Switch");
        K.Size(switchBox, 58);
        Image track = K.Panel(switchBox, "Track", on ? K.Good : new Color(1, 1, 1, 0.14f));
        K.Anchor(track.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, -14), new Vector2(0, 14));
        Image knob = K.Panel(track.transform, "Knob", Color.white);
        float x = on ? 1f : 0f;
        K.Anchor(knob.rectTransform, new Vector2(x, 0.5f), new Vector2(x, 0.5f),
                 new Vector2(on ? -26 : 2, -12), new Vector2(on ? -2 : 26, 12));
    }

    // ---- мелкие элементы формы ----

    private static void Section(Transform parent, string title)
    {
        TextMeshProUGUI t = K.Label(parent, title.ToUpper(), 14, K.TextMuted, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
        t.characterSpacing = 4;
        K.Size(t, -1, 24);
    }

    private static void HeaderCell(Transform row, string text, Color color)
    {
        TextMeshProUGUI t = K.Label(row, $"<color={K.Hex(color)}>●</color> {text}", 16, K.TextMuted);
        K.Size(t, -1, -1, 1);
    }

    private static void Segment(Transform row, string label, bool selected, System.Action onClick)
    {
        Button b = K.MakeButton(row, label, selected ? K.Accent : K.CardRaised, onClick, 17,
                                selected ? Color.white : K.TextMuted);
        K.Size(b, -1, -1, 1);
    }

    private static void SmallButton(Transform row, string label, System.Action onClick)
    {
        Button b = K.MakeButton(row, label, K.CardRaised, onClick, 18);
        K.Size(b, 64);
    }

    private static void ValueBox(Transform row, string text)
    {
        Image box = K.Panel(row, "Value", new Color(0, 0, 0, 0.25f));
        K.Size(box, -1, -1, 1);
        TextMeshProUGUI t = K.Label(box.transform, $"<b>{text}</b>", 24, K.TextMain, TextAlignmentOptions.Center);
        K.Stretch(t.rectTransform);
    }

    private static void Stepper(Transform row, string value, System.Action minus, System.Action plus)
    {
        SmallButton(row, "−", minus);
        Image box = K.Panel(row, "Value", new Color(0, 0, 0, 0.25f));
        K.Size(box, 110);
        TextMeshProUGUI t = K.Label(box.transform, $"<b>{value}</b>", 24, K.TextMain, TextAlignmentOptions.Center);
        K.Stretch(t.rectTransform);
        SmallButton(row, "+", plus);
    }
}
