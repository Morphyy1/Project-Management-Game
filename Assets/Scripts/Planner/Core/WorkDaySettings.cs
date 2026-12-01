using System;

namespace Planner
{
    /// <summary>
    /// Что делать, если задача не помещается в рабочий день.
    /// Reject     – задача не создаётся, игроку показывается Qmax (формула 7 документа).
    /// ClampToMax – объём (или часы) автоматически уменьшается до максимально допустимого.
    /// </summary>
    public enum OverflowPolicy
    {
        Reject,
        ClampToMax
    }

    /// <summary>
    /// Настройки рабочего дня для алгоритма 7 «Ограничение работы до 21:00».
    /// Время везде хранится в часах от начала игрового дня: 8.0 = 08:00, 19.5 = 19:30.
    /// </summary>
    [Serializable]
    public class WorkDaySettings
    {
        /// <summary>Начало рабочего дня (08:00).</summary>
        public double DayStartHour = 8.0;

        /// <summary>Конец рабочего дня (21:00). После него работать нельзя.</summary>
        public double DayEndHour = 21.0;

        /// <summary>Округлять ли выбранное время начала вниз до целого часа (Начало = НачалоЧаса).</summary>
        public bool RoundStartDownToHour = true;

        /// <summary>Поведение при выходе за 21:00. По умолчанию – ошибка, как в формуле 7.</summary>
        public OverflowPolicy Overflow = OverflowPolicy.Reject;

        /// <summary>
        /// Учитывать ли временные риски (например, дождь в окне R1–R2) при планировании так,
        /// будто они действуют весь день. false – план считается только с постоянными рисками,
        /// а временные проявляются при выполнении (TaskExecutionSimulator).
        /// </summary>
        public bool PlanWithTemporaryRisks = false;

        /// <summary>Сколько знаков после запятой оставлять в длительности задачи для отображения.</summary>
        public int DurationDecimals = 2;

        /// <summary>Погрешность для сравнения дробных часов (защита от 69.9999999 вместо 70).</summary>
        public const double Epsilon = 1e-9;

        /// <summary>Длина рабочего дня в часах (13 ч для 08:00–21:00).</summary>
        public double WorkDayLength => DayEndHour - DayStartHour;
    }
}
