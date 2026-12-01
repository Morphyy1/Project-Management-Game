using System;
using System.Collections.Generic;

namespace Planner
{
    /// <summary>Как игрок задаёт задачу: объёмом в штуках или количеством часов.</summary>
    public enum TaskInputMode
    {
        Volume,
        Hours
    }

    /// <summary>Тип риска из таблицы «Типы рисков».</summary>
    public enum RiskKind
    {
        /// <summary>Действует всё время задачи (грязь).</summary>
        Permanent,
        /// <summary>Действует только в окне [R1; R2] (дождь).</summary>
        Temporary,
        /// <summary>Без нейтрализатора задача не выполняется (Q выполнено = 0, слот потрачен).</summary>
        Stopping
    }

    /// <summary>Операция культуры из таблицы 2.1: «Срезать пшеницу», «Собрать тыквы» и т.д.</summary>
    [Serializable]
    public class OperationData
    {
        public string Id;
        public string Name;
        /// <summary>Qбаз – эталонный объём, шт.</summary>
        public double BaseQuantity;
        /// <summary>Tбаз – время на эталонный объём без инструментов и рисков, ч.</summary>
        public double BaseHours;

        /// <summary>Произв = Qбаз / Tбаз (формула 1), шт/ч.</summary>
        public double Productivity => BaseHours > 0 ? BaseQuantity / BaseHours : 0;
    }

    /// <summary>Работник. Коэффициент хранится у самого работника, а не определяется по имени.</summary>
    [Serializable]
    public class WorkerData
    {
        public string Id;
        public string Name;
        /// <summary>КоэфР – коэффициент работника, по умолчанию 1.0.</summary>
        public double WorkerCoefficient = 1.0;
    }

    /// <summary>Инструмент из таблицы 2.2. Отсутствие инструмента = null или коэффициент 1.0.</summary>
    [Serializable]
    public class ToolData
    {
        public string Id;
        public string Name;
        /// <summary>КоэфИ – во сколько раз инструмент ускоряет операцию.</summary>
        public double ToolCoefficient = 1.0;
    }

    /// <summary>Условия игрового дня (таблицы 2.4–2.6).</summary>
    [Serializable]
    public class DayConditions
    {
        public double WeatherCoefficient = 1.0;
        public double StateCoefficient = 1.0;
        public double DayEventCoefficient = 1.0;

        /// <summary>Работоспособность = КоэфПогоды × КоэфСостояния × КоэфСобытияДня (формула 2).</summary>
        public double Workability => WeatherCoefficient * StateCoefficient * DayEventCoefficient;
    }

    /// <summary>Риск, действующий на задачу (таблица «Риски по типам»).</summary>
    [Serializable]
    public class RiskFactor
    {
        public string Name;
        public RiskKind Kind;
        /// <summary>К_без – множитель скорости, если нейтрализатора нет (дождь – 0.70).</summary>
        public double MultiplierWithout = 1.0;
        /// <summary>К_с – множитель скорости, если нейтрализатор есть (обычно 1.0).</summary>
        public double MultiplierWith = 1.0;
        /// <summary>Есть ли у работника нужный нейтрализатор (плащ, сапоги...).</summary>
        public bool IsNeutralized;
        /// <summary>R1 – начало окна временного риска (часы дня).</summary>
        public double WindowStartHour;
        /// <summary>R2 – конец окна временного риска (часы дня).</summary>
        public double WindowEndHour;

        /// <summary>К_j: К_с, если есть защита, иначе К_без.</summary>
        public double Multiplier => IsNeutralized ? MultiplierWith : MultiplierWithout;

        /// <summary>Действует ли временный риск в момент времени hour.</summary>
        public bool IsActiveAt(double hour) => hour >= WindowStartHour && hour < WindowEndHour;
    }

    /// <summary>Задача, уже стоящая в расписании (табличная часть «Расписание»).</summary>
    [Serializable]
    public class ScheduledTask
    {
        public string Id;
        public string WorkerId;
        public string OperationId;
        public string GoalId;
        /// <summary>День квеста (1, 2, 3...).</summary>
        public int Day;
        public double StartHour;
        public double EndHour;
        /// <summary>Q – запланированный объём, шт.</summary>
        public int Quantity;
        /// <summary>Выделенное время в часах (для режима «часы» и для расчёта запаса).</summary>
        public double AllocatedHours;
        public TaskInputMode Mode;
    }

    /// <summary>Запрос на создание или изменение задачи – всё, что игрок выбрал в блокноте.</summary>
    public class TaskRequest
    {
        public WorkerData Worker;
        public OperationData Operation;
        /// <summary>Инструмент; null – работа руками (КоэфИ = 1.0).</summary>
        public ToolData Tool;
        public int Day = 1;
        /// <summary>Выбранное время начала в часах дня (например, 19.0 или 9.75).</summary>
        public double StartHour;
        public TaskInputMode Mode = TaskInputMode.Volume;
        /// <summary>Q – объём в штуках (режим Volume).</summary>
        public int Quantity;
        /// <summary>Твыд – выделенные часы (режим Hours).</summary>
        public double Hours;
        public DayConditions Conditions = new DayConditions();
        public List<RiskFactor> Risks = new List<RiskFactor>();

        public string GoalId;
        /// <summary>Остаток цели в списке целей; null – не проверять.</summary>
        public int? GoalRemaining;
        /// <summary>Сколько сделала предыдущая операция минус сколько уже сделала эта (формула 13); null – не проверять.</summary>
        public int? AvailableFromPreviousOperation;
        /// <summary>Id редактируемой задачи, чтобы она не пересекалась сама с собой; null – новая задача.</summary>
        public string EditingTaskId;
    }
}
