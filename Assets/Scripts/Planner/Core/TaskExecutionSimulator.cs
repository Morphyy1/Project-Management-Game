using System;
using System.Collections.Generic;

namespace Planner
{
    /// <summary>Итог выполнения задачи в конце дня.</summary>
    public enum ExecutionOutcome
    {
        /// <summary>Весь объём сделан до конца выделенного времени.</summary>
        Completed,
        /// <summary>Не успели за выделенные часы (Тфакт > Твыд), сделана часть.</summary>
        OutOfAllocatedTime,
        /// <summary>Работа остановлена в 21:00, сделана часть.</summary>
        StoppedAtDayEnd,
        /// <summary>Сработал останавливающий риск без нейтрализатора: Q выполнено = 0, слот потрачен.</summary>
        StoppedByRisk
    }

    /// <summary>Результат выполнения задачи.</summary>
    public class ExecutionResult
    {
        public ExecutionOutcome Outcome;
        /// <summary>Qвыполнено – сколько штук реально сделано.</summary>
        public int CompletedQuantity;
        /// <summary>Сколько штук вернуть в остаток цели.</summary>
        public int ReturnedToGoal;
        /// <summary>Фактическое время окончания работы, ч дня.</summary>
        public double ActualEndHour;
        /// <summary>Тфакт – сколько часов реально длилась работа.</summary>
        public double ActualHours;
        /// <summary>Запас = Твыд − Тфакт (если задача выполнена).</summary>
        public double SpareHours;
        public string Message;
    }

    /// <summary>
    /// Вторая часть алгоритма 7: выполнение задачи с учётом временных рисков.
    /// План мог помещаться в день, но дождь в окне [R1; R2] замедлил работу.
    /// Работа никогда не продолжается после 21:00: в 21:00 она останавливается,
    /// засчитывается сделанное, остаток возвращается в цель.
    /// Задача считается по участкам времени (до окна, в окне, после окна).
    /// </summary>
    public class TaskExecutionSimulator
    {
        private readonly WorkDaySettings _settings;
        private readonly TaskSpeedCalculator _speed;

        public TaskExecutionSimulator(WorkDaySettings settings = null)
        {
            _settings = settings ?? new WorkDaySettings();
            _speed = new TaskSpeedCalculator(_settings);
        }

        /// <param name="task">Задача из расписания.</param>
        /// <param name="request">Параметры задачи (работник, операция, инструмент, условия, риски).</param>
        /// <param name="triggeredRisks">
        /// Риски, которые реально сработали в этот день (результат броска кубика),
        /// с уже выбранными окнами R1–R2 для временных рисков.
        /// </param>
        public ExecutionResult Execute(ScheduledTask task, TaskRequest request, IList<RiskFactor> triggeredRisks)
        {
            var res = new ExecutionResult();
            const double eps = WorkDaySettings.Epsilon;
            if (task == null || request == null) return res;

            double start = task.StartHour;
            double dayEnd = _settings.DayEndHour;

            // Предел работы: в режиме «часы» – до конца выделенного времени, в режиме «объём» – до 21:00.
            double limit = task.Mode == TaskInputMode.Hours
                ? Math.Min(start + task.AllocatedHours, dayEnd)
                : dayEnd;

            // Останавливающий риск без нейтрализатора.
            if (triggeredRisks != null)
            {
                foreach (var risk in triggeredRisks)
                {
                    if (risk != null && risk.Kind == RiskKind.Stopping && !risk.IsNeutralized)
                    {
                        double slotEnd = task.Mode == TaskInputMode.Hours ? limit : Math.Min(task.EndHour, dayEnd);
                        res.Outcome = ExecutionOutcome.StoppedByRisk;
                        res.CompletedQuantity = 0;
                        res.ReturnedToGoal = task.Quantity;
                        res.ActualEndHour = slotEnd;
                        res.ActualHours = slotEnd - start;
                        res.Message = $"Риск «{risk.Name}» остановил задачу. Ничего не сделано, слот потрачен.";
                        return res;
                    }
                }
            }

            // v' – скорость с постоянными рисками (временные считаем по окнам ниже).
            var permanentOnly = new TaskRequest
            {
                Worker = request.Worker,
                Operation = request.Operation,
                Tool = request.Tool,
                Conditions = request.Conditions,
                Risks = new List<RiskFactor>()
            };
            var temporary = new List<RiskFactor>();
            if (triggeredRisks != null)
            {
                foreach (var risk in triggeredRisks)
                {
                    if (risk == null) continue;
                    if (risk.Kind == RiskKind.Permanent) permanentOnly.Risks.Add(risk);
                    else if (risk.Kind == RiskKind.Temporary) temporary.Add(risk);
                }
            }
            // В permanentOnly только постоянные риски, поэтому настройка PlanWithTemporaryRisks здесь ни на что не влияет.
            double baseSpeed = _speed.PlanSpeed(permanentOnly);

            // Точки разбиения: начало, конец, границы окон временных рисков внутри [start; limit].
            var points = new List<double> { start, limit };
            foreach (var risk in temporary)
            {
                if (risk.WindowStartHour > start && risk.WindowStartHour < limit) points.Add(risk.WindowStartHour);
                if (risk.WindowEndHour > start && risk.WindowEndHour < limit) points.Add(risk.WindowEndHour);
            }
            points.Sort();

            double target = task.Quantity;
            double done = 0;
            double finishedAt = -1;

            for (int i = 0; i < points.Count - 1; i++)
            {
                double a = points[i];
                double b = points[i + 1];
                if (b - a <= eps) continue;

                // Скорость на участке: v' × Π К_врем активных в середине участка рисков.
                double mid = (a + b) / 2.0;
                double speed = baseSpeed;
                foreach (var risk in temporary)
                    if (risk.IsActiveAt(mid)) speed *= risk.Multiplier;

                double canDo = speed * (b - a);
                if (done + canDo >= target - 1e-6)
                {
                    finishedAt = speed > 0 ? a + (target - done) / speed : b;
                    done = target;
                    break;
                }
                done += canDo;
            }

            if (finishedAt >= 0)
            {
                res.Outcome = ExecutionOutcome.Completed;
                res.CompletedQuantity = task.Quantity;
                res.ReturnedToGoal = 0;
                res.ActualEndHour = finishedAt;
                res.ActualHours = finishedAt - start;
                res.SpareHours = task.Mode == TaskInputMode.Hours ? Math.Max(0, task.AllocatedHours - res.ActualHours) : 0;
                res.Message = $"Задача выполнена в {WorkDayLimiter.FormatHour(finishedAt)}.";
                return res;
            }

            res.CompletedQuantity = Math.Min(task.Quantity, WorkDayLimiter.FloorSafe(done));
            res.ReturnedToGoal = task.Quantity - res.CompletedQuantity;
            res.ActualEndHour = limit;
            res.ActualHours = limit - start;

            bool stoppedByDayEnd = limit >= dayEnd - eps;
            res.Outcome = stoppedByDayEnd ? ExecutionOutcome.StoppedAtDayEnd : ExecutionOutcome.OutOfAllocatedTime;
            res.Message = stoppedByDayEnd
                ? $"Рабочий день закончился в {WorkDayLimiter.FormatHour(dayEnd)}: сделано {res.CompletedQuantity} из {task.Quantity} шт., {res.ReturnedToGoal} шт. возвращено в цель."
                : $"Не хватило выделенного времени: сделано {res.CompletedQuantity} из {task.Quantity} шт., {res.ReturnedToGoal} шт. возвращено в цель.";
            return res;
        }
    }
}
