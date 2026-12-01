using Planner;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using K = PlannerUiKit;

/// <summary>
/// График рабочего дня: шкала с 08:00 до 22:00, по строке на работника.
/// Задачи – блоки цвета культуры, зона после 21:00 закрашена красным, окно дождя – синей полосой.
/// Новая задача показывается «призраком» ещё до добавления: зелёной рамкой, если помещается,
/// красной – если нет (и видно, насколько она вылезает за 21:00).
/// После выполнения дня на блоках появляется полоса «сделано / вернуть в цель».
/// </summary>
public class PlannerTimeline
{
    private const float LabelWidth = 150f;
    private const float AxisHeight = 30f;
    private const float RightPad = 14f;

    private readonly RectTransform _root;

    /// <summary>Как показать ещё не добавленную задачу.</summary>
    public struct Ghost
    {
        public bool Show;
        public bool Allowed;
        public string WorkerId;
        public double Start;
        public double End;
        public string Caption;
    }

    public PlannerTimeline(RectTransform root)
    {
        _root = root;
    }

    public void Render(WorkDayPlanner planner, Ghost ghost, bool showRain, double rainFrom, double rainTo)
    {
        K.Clear(_root);

        WorkDaySettings s = planner.settings;
        double axisStart = s.DayStartHour;
        double axisEnd = s.DayEndHour + 1.0; // час после конца дня – «запретная зона»
        double span = axisEnd - axisStart;
        WorkerData[] workers = FarmCatalog.Workers;
        int n = workers.Length;

        RectTransform axis = K.Anchor(K.NewRect(_root, "Axis"), new Vector2(0, 1), new Vector2(1, 1),
                                      new Vector2(LabelWidth, -AxisHeight), new Vector2(-RightPad, 0));
        RectTransform labels = K.Anchor(K.NewRect(_root, "Workers"), Vector2.zero, new Vector2(0, 1),
                                        Vector2.zero, new Vector2(LabelWidth - 10, -AxisHeight));
        RectTransform plot = K.Anchor(K.NewRect(_root, "Plot"), Vector2.zero, Vector2.one,
                                      new Vector2(LabelWidth, 0), new Vector2(-RightPad, -AxisHeight));

        // ---- строки работников ----
        for (int i = 0; i < n; i++)
        {
            float yMin = 1f - (i + 1f) / n;
            float yMax = 1f - (float)i / n;

            Image rowBg = K.Panel(plot, "Row", i % 2 == 0 ? K.CardRaised : new Color(0.14f, 0.155f, 0.2f, 1f), false);
            K.Anchor(rowBg.rectTransform, new Vector2(0, yMin), new Vector2(1, yMax), new Vector2(0, 1), new Vector2(0, -1));

            RectTransform label = K.Anchor(K.NewRect(labels, "Worker"), new Vector2(0, yMin), new Vector2(1, yMax));
            Image dot = K.Panel(label, "Dot", K.WorkerColors[i % K.WorkerColors.Length]);
            K.Anchor(dot.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, -7), new Vector2(14, 7));
            TextMeshProUGUI name = K.Label(label, $"<b>{workers[i].Name}</b>\n<size=80%><color={K.Hex(K.TextMuted)}>КоэфР {workers[i].WorkerCoefficient:0.##}</color></size>",
                                           19, K.TextMain);
            K.Stretch(name.rectTransform, 22, 0, 0, 0);
        }

        // ---- зона после конца дня ----
        float endX = X(s.DayEndHour, axisStart, span);
        Image forbidden = K.Panel(plot, "AfterDayEnd", K.ForbiddenZone, false);
        K.Anchor(forbidden.rectTransform, new Vector2(endX, 0), new Vector2(1, 1));
        TextMeshProUGUI forbiddenText = K.Label(forbidden.transform, "после\n21:00\nнельзя", 14, new Color(1f, 0.6f, 0.6f, 0.9f),
                                                TextAlignmentOptions.Center);
        K.Stretch(forbiddenText.rectTransform, 2, 4, 2, 4);

        // ---- окно дождя ----
        if (showRain && rainTo > rainFrom)
        {
            float a = Mathf.Clamp01(X(rainFrom, axisStart, span));
            float b = Mathf.Clamp01(X(rainTo, axisStart, span));
            Image rain = K.Panel(plot, "Rain", K.RainBand, false);
            K.Anchor(rain.rectTransform, new Vector2(a, 0), new Vector2(b, 1));
            TextMeshProUGUI rainText = K.Label(rain.transform, "дождь", 14, new Color(0.65f, 0.8f, 1f, 1f),
                                               TextAlignmentOptions.Top);
            K.Stretch(rainText.rectTransform, 0, 2, 0, 0);
        }

        // ---- сетка и подписи часов ----
        for (int h = Mathf.CeilToInt((float)axisStart); h <= axisEnd; h++)
        {
            float x = X(h, axisStart, span);
            bool isDayEnd = Mathf.Approximately(h, (float)s.DayEndHour);
            float w = isDayEnd ? 3f : 1f;
            Image line = K.Panel(plot, "Hour", isDayEnd ? K.Bad : K.Grid, false);
            K.Anchor(line.rectTransform, new Vector2(x, 0), new Vector2(x, 1), new Vector2(-w / 2, 0), new Vector2(w / 2, 0));

            Color c = isDayEnd ? K.Bad : K.TextMuted;
            TextMeshProUGUI t = K.Label(axis, $"{h:00}:00", 14, c, TextAlignmentOptions.Center,
                                        isDayEnd ? FontStyles.Bold : FontStyles.Normal);
            t.enableWordWrapping = false;
            K.Anchor(t.rectTransform, new Vector2(x, 0), new Vector2(x, 1), new Vector2(-30, 0), new Vector2(30, 0));
        }

        // ---- задачи ----
        foreach (WorkDayPlanner.PlannedTask p in planner.Plan)
        {
            if (p.Task.Day != planner.currentDay) continue;
            int row = WorkerRow(p.Task.WorkerId);
            if (row < 0) continue;

            ExecutionResult result = planner.LastResultOf(p);
            DrawTask(plot, p, result, row, n, axisStart, span);
        }

        // ---- «призрак» новой задачи ----
        if (ghost.Show)
        {
            int row = WorkerRow(ghost.WorkerId);
            if (row >= 0) DrawGhost(plot, ghost, row, n, axisStart, axisEnd, span);
        }
    }

    private static void DrawTask(RectTransform plot, WorkDayPlanner.PlannedTask p, ExecutionResult result,
                                 int row, int rows, double axisStart, double span)
    {
        ScheduledTask t = p.Task;
        float x0 = Mathf.Clamp01(X(t.StartHour, axisStart, span));
        float x1 = Mathf.Clamp01(X(t.EndHour, axisStart, span));

        Color crop = K.CropColor(p.Request.Operation);
        Color fill = p.IsValid ? crop : new Color(K.Bad.r, K.Bad.g, K.Bad.b, 0.35f);

        Image block = K.Panel(plot, "Task " + t.Id, fill);
        RowAnchor(block.rectTransform, x0, x1, row, rows, 10f);
        var outline = block.gameObject.AddComponent<Outline>();
        outline.effectColor = p.IsValid ? new Color(0, 0, 0, 0.45f) : K.Bad;
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        string op = ShortOperation(p.Request.Operation);
        string time = $"{WorkDayLimiter.FormatHour(t.StartHour)}–{WorkDayLimiter.FormatHour(t.EndHour)}";
        string line3 = "";
        if (!p.IsValid) line3 = "\n<b>не помещается</b>";
        else if (result != null) line3 = $"\n<b>{OutcomeShort(result)}</b>";

        Color textColor = p.IsValid ? new Color(0.1f, 0.08f, 0.05f, 1f) : K.TextMain;
        TextMeshProUGUI label = K.Label(block.transform, $"<b>{op}</b> · {t.Quantity} шт\n<size=85%>{time}</size>{line3}",
                                        15, textColor, TextAlignmentOptions.TopLeft);
        K.Stretch(label.rectTransform, 7, 4, 4, result != null ? 12 : 4);

        if (result != null && t.Quantity > 0)
        {
            // Полоса выполнения: зелёное – сделано, красное – вернётся в цель.
            Image track = K.Panel(block.transform, "Returned", K.Bad, false);
            K.Anchor(track.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(3, 3), new Vector2(-3, 10));
            float done = Mathf.Clamp01((float)result.CompletedQuantity / t.Quantity);
            Image doneBar = K.Panel(track.transform, "Done", K.Good, false);
            K.Anchor(doneBar.rectTransform, Vector2.zero, new Vector2(done, 1));
        }
    }

    private static void DrawGhost(RectTransform plot, Ghost ghost, int row, int rows,
                                  double axisStart, double axisEnd, double span)
    {
        double end = System.Math.Min(ghost.End, axisEnd);
        float x0 = Mathf.Clamp01(X(ghost.Start, axisStart, span));
        float x1 = Mathf.Clamp01(X(end, axisStart, span));
        if (x1 - x0 < 0.004f) x1 = Mathf.Min(1f, x0 + 0.004f);

        Color edge = ghost.Allowed ? K.Good : K.Bad;
        Image block = K.Panel(plot, "Ghost", new Color(edge.r, edge.g, edge.b, 0.16f));
        RowAnchor(block.rectTransform, x0, x1, row, rows, 4f);
        var outline = block.gameObject.AddComponent<Outline>();
        outline.effectColor = edge;
        outline.effectDistance = new Vector2(2f, -2f);

        string overflow = ghost.End > axisEnd ? " →" : "";
        TextMeshProUGUI t = K.Label(block.transform, $"<b>{ghost.Caption}</b>{overflow}", 14, edge,
                                    TextAlignmentOptions.BottomRight);
        K.Stretch(t.rectTransform, 4, 2, 6, 3);
    }

    private static void RowAnchor(RectTransform rt, float x0, float x1, int row, int rows, float pad)
    {
        float yMin = 1f - (row + 1f) / rows;
        float yMax = 1f - (float)row / rows;
        K.Anchor(rt, new Vector2(x0, yMin), new Vector2(x1, yMax), new Vector2(1, pad), new Vector2(-1, -pad));
    }

    private static float X(double hour, double axisStart, double span)
    {
        return (float)((hour - axisStart) / span);
    }

    private static int WorkerRow(string workerId)
    {
        WorkerData[] workers = FarmCatalog.Workers;
        for (int i = 0; i < workers.Length; i++)
            if (workers[i].Id == workerId) return i;
        return -1;
    }

    /// <summary>«Пшеница: срезать» → «Срезать».</summary>
    public static string ShortOperation(OperationData op)
    {
        if (op == null) return "";
        int i = op.Name.IndexOf(':');
        string verb = i >= 0 ? op.Name.Substring(i + 1).Trim() : op.Name;
        return verb.Length > 0 ? char.ToUpper(verb[0]) + verb.Substring(1) : verb;
    }

    public static string OutcomeShort(ExecutionResult r)
    {
        switch (r.Outcome)
        {
            case ExecutionOutcome.Completed: return $"✓ готово в {WorkDayLimiter.FormatHour(r.ActualEndHour)}";
            case ExecutionOutcome.StoppedAtDayEnd: return $"стоп в 21:00: {r.CompletedQuantity} шт";
            case ExecutionOutcome.OutOfAllocatedTime: return $"не хватило часов: {r.CompletedQuantity} шт";
            case ExecutionOutcome.StoppedByRisk: return "остановлено риском";
            default: return r.Outcome.ToString();
        }
    }
}
