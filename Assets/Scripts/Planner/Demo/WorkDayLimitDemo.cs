using System.Collections.Generic;
using UnityEngine;

namespace Planner
{
    /// <summary>
    /// Демонстрация алгоритма 7 в Unity. Повесьте компонент на любой объект сцены и нажмите Play –
    /// в консоль выведутся примеры из документа формул и результат проверки каждого.
    /// </summary>
    public class WorkDayLimitDemo : MonoBehaviour
    {
        [SerializeField] private OverflowPolicy overflowPolicy = OverflowPolicy.Reject;

        private void Start()
        {
            var settings = new WorkDaySettings { Overflow = overflowPolicy };
            var limiter = new WorkDayLimiter(settings);
            var simulator = new TaskExecutionSimulator(settings);

            var cutWheat = new OperationData { Id = "wheat_cut", Name = "Срезать пшеницу", BaseQuantity = 50, BaseHours = 1 };
            var worker = new WorkerData { Id = "w1", Name = "Работник", WorkerCoefficient = 1.0 };
            var sickle = new ToolData { Id = "sickle", Name = "Серп", ToolCoefficient = 1.5 };
            var mudNoBoots = new RiskFactor { Name = "Грязь", Kind = RiskKind.Permanent, MultiplierWithout = 0.70, IsNeutralized = false };

            // 1. Начало 19:00, без инструмента, Q = 150 → Qmax = 2 × 50 = 100, ошибка.
            Log("1. 19:00, без инструмента, 150 шт.", limiter.Validate(new TaskRequest
            {
                Worker = worker, Operation = cutWheat, StartHour = 19, Quantity = 150
            }, null));

            // 2. То же, но грязь без сапог → Qmax = 2 × 50 × 0.7 = 70.
            Log("2. 19:00, грязь без сапог, 70 шт.", limiter.Validate(new TaskRequest
            {
                Worker = worker, Operation = cutWheat, StartHour = 19, Quantity = 70,
                Risks = new List<RiskFactor> { mudNoBoots }
            }, null));

            // 3. 09:00, серп, 100 шт. → 100 / 75 = 1.33 ч, окончание 10:20.
            Log("3. 09:00, серп, 100 шт.", limiter.Validate(new TaskRequest
            {
                Worker = worker, Operation = cutWheat, Tool = sickle, StartHour = 9, Quantity = 100
            }, null));

            // 4. Пересечение: у работника уже есть задача 09:00–11:00.
            var existing = new List<ScheduledTask>
            {
                new ScheduledTask { Id = "t1", WorkerId = "w1", Day = 1, StartHour = 9, EndHour = 11, Quantity = 100 }
            };
            Log("4a. 10:00, 50 шт. при задаче 09:00–11:00", limiter.Validate(new TaskRequest
            {
                Worker = worker, Operation = cutWheat, StartHour = 10, Quantity = 50
            }, existing));
            Log("4b. 11:00, 50 шт. при задаче 09:00–11:00", limiter.Validate(new TaskRequest
            {
                Worker = worker, Operation = cutWheat, StartHour = 11, Quantity = 50
            }, existing));

            // 5. Режим «часы»: 19:00, выделено 3 ч, а до 21:00 осталось 2 ч.
            Log("5. 19:00, выделено 3 ч", limiter.Validate(new TaskRequest
            {
                Worker = worker, Operation = cutWheat, StartHour = 19, Mode = TaskInputMode.Hours, Hours = 3
            }, null));

            // 6. Подсказка при перетаскивании цели на график (формула 11), остаток цели 60.
            var suggestion = limiter.SuggestVolume(new TaskRequest
            {
                Worker = worker, Operation = cutWheat, StartHour = 19, GoalRemaining = 60
            });
            Debug.Log($"6. Подсказка объёма в 19:00 при остатке цели 60: {suggestion.Quantity} шт.");

            // 7. Выполнение: 18:00, серп, 225 шт. (по плану ровно до 21:00), дождь без плаща 19:00–20:00.
            var request7 = new TaskRequest { Worker = worker, Operation = cutWheat, Tool = sickle, StartHour = 18, Quantity = 225 };
            var check7 = limiter.Validate(request7, null);
            Log("7. План: 18:00, серп, 225 шт.", check7);
            if (check7.IsAllowed)
            {
                var task7 = limiter.ToScheduledTask(request7, check7, "t7");
                var rain = new RiskFactor
                {
                    Name = "Дождь", Kind = RiskKind.Temporary, MultiplierWithout = 0.70,
                    IsNeutralized = false, WindowStartHour = 19, WindowEndHour = 20
                };
                var exec = simulator.Execute(task7, request7, new List<RiskFactor> { rain });
                Debug.Log($"   Выполнение с дождём 19–20: {exec.Outcome}. {exec.Message}");
            }
        }

        private static void Log(string title, TaskValidationResult r)
        {
            Debug.Log($"{title} → {(r.IsAllowed ? "РАЗРЕШЕНО" : "ЗАПРЕЩЕНО")} [{r.Status}] Qmax = {r.MaxQuantity}. {r.Message}");
        }
    }
}
