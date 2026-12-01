using System.Collections.Generic;

namespace Planner
{
    /// <summary>
    /// Расчёт скорости работы по формулам 1–4 документа:
    /// v = Произв × КоэфР × КоэфИ × Работоспособность × КоэфРиска.
    /// </summary>
    public class TaskSpeedCalculator
    {
        private readonly WorkDaySettings _settings;

        public TaskSpeedCalculator(WorkDaySettings settings)
        {
            _settings = settings ?? new WorkDaySettings();
        }

        /// <summary>
        /// КоэфРиска для планирования: произведение К_j постоянных рисков.
        /// Временные риски входят только если включено PlanWithTemporaryRisks.
        /// Останавливающие риски на скорость не влияют – они обрабатываются при выполнении.
        /// </summary>
        public double PlanRiskCoefficient(IEnumerable<RiskFactor> risks)
        {
            double k = 1.0;
            if (risks == null) return k;

            foreach (var risk in risks)
            {
                if (risk == null) continue;
                if (risk.Kind == RiskKind.Permanent ||
                    (risk.Kind == RiskKind.Temporary && _settings.PlanWithTemporaryRisks))
                {
                    k *= risk.Multiplier;
                }
            }
            return k;
        }

        /// <summary>
        /// Скорость v' (шт/ч), по которой считается план задачи и Qmax.
        /// useTool = false – инструмент ещё не выбран (формула 11), КоэфИ = 1.0.
        /// </summary>
        public double PlanSpeed(TaskRequest request, bool useTool = true)
        {
            if (request == null || request.Operation == null || request.Worker == null) return 0;

            double productivity = request.Operation.Productivity;
            double workerK = request.Worker.WorkerCoefficient;
            double toolK = (useTool && request.Tool != null) ? request.Tool.ToolCoefficient : 1.0;
            double workability = request.Conditions != null ? request.Conditions.Workability : 1.0;
            double riskK = PlanRiskCoefficient(request.Risks);

            return productivity * workerK * toolK * workability * riskK;
        }
    }
}
