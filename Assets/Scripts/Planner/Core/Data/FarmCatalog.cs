using System.Collections.Generic;

namespace Planner
{
    /// <summary>
    /// Игровые данные этапа «Планировщик» из документа формул:
    /// таблица 2.1 (операции), таблица инструментов, КоэфР работников, таблица «Риски по типам», цели квеста.
    /// Используется планировщиком в сцене и тестами алгоритма 7.
    /// </summary>
    public static class FarmCatalog
    {
        // ---- работники (КоэфР = 0.8 у «Сына фермера», у остальных 1.0) ----
        public static readonly WorkerData Worker = new WorkerData { Id = "w1", Name = "Работник", WorkerCoefficient = 1.0 };
        public static readonly WorkerData Son = new WorkerData { Id = "w2", Name = "Сын фермера", WorkerCoefficient = 0.8 };
        public static readonly WorkerData[] Workers = { Worker, Son };

        // ---- операции, таблица 2.1: Qбаз, Tбаз ----
        public static readonly OperationData WheatCut = MakeOp("wheat_cut", "Пшеница: срезать", 50, 1);
        public static readonly OperationData WheatCollect = MakeOp("wheat_collect", "Пшеница: собрать в корзины", 50, 0.5);
        public static readonly OperationData WheatHaul = MakeOp("wheat_haul", "Пшеница: перевезти в амбар", 100, 1);
        public static readonly OperationData PumpkinCut = MakeOp("pumpkin_cut", "Тыквы: срезать", 30, 0.5);
        public static readonly OperationData PumpkinCollect = MakeOp("pumpkin_collect", "Тыквы: собрать в мешки", 30, 0.5);
        public static readonly OperationData PumpkinHaul = MakeOp("pumpkin_haul", "Тыквы: перевезти в амбар", 60, 0.5);
        public static readonly OperationData[] Operations =
            { WheatCut, WheatCollect, WheatHaul, PumpkinCut, PumpkinCollect, PumpkinHaul };

        // ---- инструменты: во сколько раз ускоряют свою операцию ----
        public static readonly ToolData Sickle = MakeTool("sickle", "Серп / коса", 1.5);
        public static readonly ToolData Knife = MakeTool("knife", "Нож / серп", 1.2);
        public static readonly ToolData Baskets = MakeTool("baskets", "Корзины", 1.5);
        public static readonly ToolData Sacks = MakeTool("sacks", "Мешки", 1.6);
        public static readonly ToolData Cart = MakeTool("cart", "Телега", 2.0);

        // ---- цели квеста ----
        public const int WheatGoal = 200;
        public const int PumpkinGoal = 150;

        private static OperationData MakeOp(string id, string name, double baseQuantity, double baseHours)
        {
            return new OperationData { Id = id, Name = name, BaseQuantity = baseQuantity, BaseHours = baseHours };
        }

        private static ToolData MakeTool(string id, string name, double coefficient)
        {
            return new ToolData { Id = id, Name = name, ToolCoefficient = coefficient };
        }

        public static bool IsWheat(OperationData op)
        {
            return op != null && op.Id.StartsWith("wheat");
        }

        /// <summary>Культура (она же Id цели), к которой относится операция.</summary>
        public static string CropOf(OperationData op)
        {
            return IsWheat(op) ? "Пшеница" : "Тыквы";
        }

        public static int GoalOf(OperationData op)
        {
            return IsWheat(op) ? WheatGoal : PumpkinGoal;
        }

        /// <summary>Предыдущая операция цепочки: срезать → собрать → перевезти. null – операция первая.</summary>
        public static OperationData PreviousOf(OperationData op)
        {
            if (op == WheatCollect) return WheatCut;
            if (op == WheatHaul) return WheatCollect;
            if (op == PumpkinCollect) return PumpkinCut;
            if (op == PumpkinHaul) return PumpkinCollect;
            return null;
        }

        /// <summary>Инструменты, которые подходят к операции.</summary>
        public static ToolData[] ToolsFor(OperationData op)
        {
            if (op == WheatCut) return new[] { Sickle };
            if (op == PumpkinCut) return new[] { Knife };
            if (op == WheatCollect) return new[] { Baskets };
            if (op == PumpkinCollect) return new[] { Sacks };
            if (op == WheatHaul || op == PumpkinHaul) return new[] { Cart };
            return new ToolData[0];
        }

        // ---- риски, таблица «Риски по типам» ----

        /// <summary>Грязь: постоянный риск, без сапог ×0.70.</summary>
        public static RiskFactor Mud(bool boots)
        {
            return new RiskFactor
            {
                Name = "Грязь", Kind = RiskKind.Permanent,
                MultiplierWithout = 0.70, MultiplierWith = 1.0, IsNeutralized = boots
            };
        }

        /// <summary>Дождь: временный риск в окне [from; to), без плаща ×0.70.</summary>
        public static RiskFactor Rain(double from, double to, bool cloak)
        {
            return new RiskFactor
            {
                Name = "Дождь", Kind = RiskKind.Temporary,
                MultiplierWithout = 0.70, MultiplierWith = 1.0, IsNeutralized = cloak,
                WindowStartHour = from, WindowEndHour = to
            };
        }

        /// <summary>
        /// Пример останавливающего риска. В документе тип «Останавливающий» описан,
        /// но конкретный риск ещё не задан – здесь он взят только для демонстрации.
        /// </summary>
        public static RiskFactor Storm(bool shelter)
        {
            return new RiskFactor { Name = "Гроза (пример)", Kind = RiskKind.Stopping, IsNeutralized = shelter };
        }

        /// <summary>Запрос «объём в штуках».</summary>
        public static TaskRequest Request(WorkerData worker, OperationData op, ToolData tool, double start, int quantity,
                                          params RiskFactor[] risks)
        {
            return new TaskRequest
            {
                Worker = worker,
                Operation = op,
                Tool = tool,
                Day = 1,
                StartHour = start,
                Mode = TaskInputMode.Volume,
                Quantity = quantity,
                Conditions = new DayConditions(),
                Risks = new List<RiskFactor>(risks ?? new RiskFactor[0]),
                GoalId = CropOf(op)
            };
        }

        /// <summary>Запрос «выделенные часы».</summary>
        public static TaskRequest HoursRequest(WorkerData worker, OperationData op, ToolData tool, double start, double hours,
                                               params RiskFactor[] risks)
        {
            TaskRequest r = Request(worker, op, tool, start, 0, risks);
            r.Mode = TaskInputMode.Hours;
            r.Hours = hours;
            return r;
        }
    }
}
