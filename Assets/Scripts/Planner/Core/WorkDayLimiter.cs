using System;
using System.Collections.Generic;

namespace Planner
{
    /// <summary>Итог проверки задачи.</summary>
    public enum TaskCheckStatus
    {
        /// <summary>Задача помещается в день, ничего не менялось.</summary>
        Ok,
        /// <summary>Задача допустима, но объём/часы были урезаны до максимума (политика ClampToMax).</summary>
        Clamped,
        InvalidInput,
        StartOutsideWorkDay,
        ZeroSpeed,
        /// <summary>До 21:00 не успеть сделать ни одной штуки.</summary>
        NoTimeLeft,
        /// <summary>Задача заканчивается после 21:00.</summary>
        ExceedsWorkDay,
        /// <summary>За выделенные часы не будет сделано ни одной штуки.</summary>
        TooShort,
        ExceedsGoalRemaining,
        ExceedsPreviousOperation,
        /// <summary>У работника уже есть задача в это время.</summary>
        Overlap
    }

    /// <summary>Результат алгоритма 7 – всё, что нужно показать игроку в блокноте.</summary>
    public class TaskValidationResult
    {
        public bool IsAllowed;
        public TaskCheckStatus Status;
        public string Message;

        /// <summary>Начало после округления вниз до часа.</summary>
        public double StartHour;
        /// <summary>Скорость v', шт/ч.</summary>
        public double Speed;
        /// <summary>ОсталосьЧасов = 21:00 − Начало.</summary>
        public double RemainingHours;
        /// <summary>Qmax – сколько максимум успеть до 21:00 (формула 6).</summary>
        public int MaxQuantity;
        /// <summary>Qmax с учётом остатка цели и предыдущей операции – это значение подсказываем игроку.</summary>
        public int AllowedQuantity;

        /// <summary>Итоговый объём задачи Q.</summary>
        public int Quantity;
        /// <summary>Длительность задачи, ч (округлена для отображения).</summary>
        public double DurationHours;
        /// <summary>Время окончания, ч дня (не округлено).</summary>
        public double EndHour;
        /// <summary>Выделенные часы (в режиме «часы» – Твыд, в режиме «объём» – расчётное время).</summary>
        public double AllocatedHours;
        /// <summary>Был ли объём/часы урезан автоматически.</summary>
        public bool WasClamped;
        /// <summary>Задача, с которой есть пересечение (если Status = Overlap).</summary>
        public ScheduledTask ConflictTask;
    }

    /// <summary>Результат подсказки объёма при перетаскивании цели на график (формула 11).</summary>
    public class VolumeSuggestion
    {
        public int Quantity;
        public bool CanFit;
        public string Warning;
    }

    /// <summary>
    /// Алгоритм 7 «Ограничение работы до 21:00».
    /// Проверяет, что задача физически помещается в рабочий день 08:00–21:00,
    /// считает Qmax и время окончания, запрещает или урезает задачу, которая не помещается,
    /// и проверяет пересечение с другими задачами того же работника.
    /// </summary>
    public class WorkDayLimiter
    {
        private readonly WorkDaySettings _settings;
        private readonly TaskSpeedCalculator _speed;

        public WorkDayLimiter(WorkDaySettings settings = null)
        {
            _settings = settings ?? new WorkDaySettings();
            _speed = new TaskSpeedCalculator(_settings);
        }

        public WorkDaySettings Settings => _settings;

        /// <summary>
        /// Главный метод. Вызывать при создании задачи, при перетаскивании на график,
        /// при ручном изменении объёма или часов, при смене работника или инструмента
        /// и при редактировании уже поставленной задачи.
        /// </summary>
        public TaskValidationResult Validate(TaskRequest request, IEnumerable<ScheduledTask> existingTasks)
        {
            var r = new TaskValidationResult();
            const double eps = WorkDaySettings.Epsilon;

            if (request == null || request.Worker == null || request.Operation == null)
                return Fail(r, TaskCheckStatus.InvalidInput, "Не выбраны работник или операция.");

            // Шаг 1. Начало = НачалоЧаса(выбранное время).
            double start = _settings.RoundStartDownToHour
                ? Math.Floor(request.StartHour + eps)
                : request.StartHour;
            r.StartHour = start;

            if (start < _settings.DayStartHour - eps || start >= _settings.DayEndHour - eps)
                return Fail(r, TaskCheckStatus.StartOutsideWorkDay,
                    $"Начать задачу можно только с {FormatHour(_settings.DayStartHour)} до {FormatHour(_settings.DayEndHour)}.");

            // Шаг 2. Скорость v' = Произв × КоэфР × КоэфИ × Работоспособность × КоэфРиска.
            double v = _speed.PlanSpeed(request);
            r.Speed = v;
            if (v <= eps)
                return Fail(r, TaskCheckStatus.ZeroSpeed, "Скорость работы равна нулю – проверьте операцию и коэффициенты.");

            // Шаг 3. ОсталосьЧасов и Qmax (формула 6).
            double remaining = _settings.DayEndHour - start;
            r.RemainingHours = remaining;
            r.MaxQuantity = FloorSafe(remaining * v);

            int allowed = r.MaxQuantity;
            if (request.GoalRemaining.HasValue) allowed = Math.Min(allowed, request.GoalRemaining.Value);
            if (request.AvailableFromPreviousOperation.HasValue) allowed = Math.Min(allowed, request.AvailableFromPreviousOperation.Value);
            r.AllowedQuantity = Math.Max(0, allowed);

            if (r.MaxQuantity <= 0)
                return Fail(r, TaskCheckStatus.NoTimeLeft,
                    $"До {FormatHour(_settings.DayEndHour)} не успеть: за {remaining:0.##} ч не будет сделано ни одной штуки.");

            // Шаг 4. Объём и выделенные часы в зависимости от режима ввода.
            int q;
            double allocated;

            if (request.Mode == TaskInputMode.Hours)
            {
                double hours = request.Hours;
                if (hours <= eps)
                    return Fail(r, TaskCheckStatus.InvalidInput, "Укажите, сколько часов выделить на задачу.");

                if (hours > remaining + eps)
                {
                    if (_settings.Overflow == OverflowPolicy.ClampToMax)
                    {
                        hours = remaining;
                        r.WasClamped = true;
                    }
                    else
                    {
                        return Fail(r, TaskCheckStatus.ExceedsWorkDay,
                            $"До {FormatHour(_settings.DayEndHour)} осталось {remaining:0.##} ч, а выделено {request.Hours:0.##} ч.");
                    }
                }

                allocated = hours;
                q = FloorSafe(hours * v);
                if (q <= 0)
                    return Fail(r, TaskCheckStatus.TooShort, "За выделенное время не будет сделано ни одной штуки.");
            }
            else
            {
                q = request.Quantity;
                if (q <= 0)
                    return Fail(r, TaskCheckStatus.InvalidInput, "Объём задачи должен быть больше нуля.");
                allocated = 0; // посчитаем ниже
            }

            // Шаг 5. Ограничения по цели и по предыдущей операции.
            if (request.GoalRemaining.HasValue && q > request.GoalRemaining.Value)
            {
                if (!TryClamp(ref q, request.GoalRemaining.Value, r))
                    return Fail(r, TaskCheckStatus.ExceedsGoalRemaining,
                        $"По цели осталось {request.GoalRemaining.Value} шт., а в задаче {q} шт.");
            }

            if (request.AvailableFromPreviousOperation.HasValue && q > request.AvailableFromPreviousOperation.Value)
            {
                if (!TryClamp(ref q, request.AvailableFromPreviousOperation.Value, r))
                    return Fail(r, TaskCheckStatus.ExceedsPreviousOperation,
                        $"Предыдущая операция подготовила только {request.AvailableFromPreviousOperation.Value} шт.");
            }

            // Шаг 6. Главная проверка: Q ≤ Qmax, т.е. Окончание ≤ 21:00 (формула 7).
            if (request.Mode == TaskInputMode.Volume && q > r.MaxQuantity)
            {
                if (!TryClamp(ref q, r.MaxQuantity, r))
                    return Fail(r, TaskCheckStatus.ExceedsWorkDay,
                        $"До {FormatHour(_settings.DayEndHour)} можно сделать не больше {r.MaxQuantity} шт. " +
                        $"(нужно {q / v:0.##} ч, осталось {remaining:0.##} ч).");
            }

            if (q <= 0)
                return Fail(r, TaskCheckStatus.NoTimeLeft, "После ограничений объём задачи стал равен нулю.");

            // Шаг 7. Длительность и окончание (формулы 4 и 5).
            double duration = request.Mode == TaskInputMode.Hours ? allocated : q / v;
            if (request.Mode == TaskInputMode.Volume) allocated = duration;
            double end = start + duration;

            if (end > _settings.DayEndHour + eps) // страховка от ошибок округления
                return Fail(r, TaskCheckStatus.ExceedsWorkDay,
                    $"Задача закончится в {FormatHour(end)}, позже {FormatHour(_settings.DayEndHour)}.");

            // Шаг 8. Пересечение с задачами того же работника в тот же день (формула 8).
            if (existingTasks != null)
            {
                foreach (var t in existingTasks)
                {
                    if (t == null || t.WorkerId != request.Worker.Id || t.Day != request.Day) continue;
                    if (request.EditingTaskId != null && t.Id == request.EditingTaskId) continue;

                    if (start < t.EndHour - eps && end > t.StartHour + eps)
                    {
                        r.ConflictTask = t;
                        return Fail(r, TaskCheckStatus.Overlap,
                            $"У работника «{request.Worker.Name}» уже есть задача {FormatHour(t.StartHour)}–{FormatHour(t.EndHour)}.");
                    }
                }
            }

            // Задача допустима.
            r.IsAllowed = true;
            r.Quantity = q;
            r.AllocatedHours = allocated;
            r.DurationHours = Math.Round(duration, _settings.DurationDecimals);
            r.EndHour = end;
            r.Status = r.WasClamped ? TaskCheckStatus.Clamped : TaskCheckStatus.Ok;
            r.Message = r.WasClamped
                ? $"Объём уменьшен до {q} шт., чтобы успеть до {FormatHour(_settings.DayEndHour)}. Окончание в {FormatHour(end)}."
                : $"Задача {FormatHour(start)}–{FormatHour(end)}, {q} шт., {r.DurationHours:0.##} ч.";
            return r;
        }

        /// <summary>
        /// Формула 11: сколько предложить при перетаскивании цели на график.
        /// Инструмент ещё не выбран, поэтому КоэфИ = 1.0.
        /// Предлагается = Мин(Остаток цели, Цел(ОсталосьЧасов × v без инструмента)).
        /// </summary>
        public VolumeSuggestion SuggestVolume(TaskRequest request)
        {
            var s = new VolumeSuggestion();
            if (request == null) return s;

            double start = _settings.RoundStartDownToHour
                ? Math.Floor(request.StartHour + WorkDaySettings.Epsilon)
                : request.StartHour;

            double remaining = Math.Max(0, _settings.DayEndHour - Math.Max(start, _settings.DayStartHour));
            int fit = FloorSafe(remaining * _speed.PlanSpeed(request, useTool: false));

            int q = fit;
            if (request.GoalRemaining.HasValue) q = Math.Min(q, request.GoalRemaining.Value);
            if (request.AvailableFromPreviousOperation.HasValue) q = Math.Min(q, request.AvailableFromPreviousOperation.Value);

            s.Quantity = Math.Max(0, q);
            s.CanFit = s.Quantity > 0;
            if (!s.CanFit) s.Warning = $"До {FormatHour(_settings.DayEndHour)} не успеть.";
            return s;
        }

        /// <summary>Превращает успешный результат проверки в строку расписания.</summary>
        public ScheduledTask ToScheduledTask(TaskRequest request, TaskValidationResult result, string newId = null)
        {
            if (request == null || result == null || !result.IsAllowed) return null;
            return new ScheduledTask
            {
                Id = newId ?? request.EditingTaskId ?? Guid.NewGuid().ToString(),
                WorkerId = request.Worker.Id,
                OperationId = request.Operation.Id,
                GoalId = request.GoalId,
                Day = request.Day,
                StartHour = result.StartHour,
                EndHour = result.EndHour,
                Quantity = result.Quantity,
                AllocatedHours = result.AllocatedHours,
                Mode = request.Mode
            };
        }

        /// <summary>Часы дня → строка «ЧЧ:ММ».</summary>
        public static string FormatHour(double hour)
        {
            int totalMinutes = (int)Math.Round(hour * 60.0);
            return $"{totalMinutes / 60:00}:{totalMinutes % 60:00}";
        }

        /// <summary>Цел(x) с защитой от погрешности: 69.99999999 → 70.</summary>
        public static int FloorSafe(double value)
        {
            if (value <= 0) return 0;
            return (int)Math.Floor(value + 1e-6);
        }

        private bool TryClamp(ref int q, int max, TaskValidationResult r)
        {
            if (_settings.Overflow != OverflowPolicy.ClampToMax) return false;
            q = Math.Max(0, max);
            r.WasClamped = true;
            return true;
        }

        private static TaskValidationResult Fail(TaskValidationResult r, TaskCheckStatus status, string message)
        {
            r.IsAllowed = false;
            r.Status = status;
            r.Message = message;
            return r;
        }
    }
}
