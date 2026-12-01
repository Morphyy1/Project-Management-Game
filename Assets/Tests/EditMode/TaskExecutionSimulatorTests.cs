using System.Collections.Generic;
using NUnit.Framework;

namespace Planner.Tests
{
    /// <summary>
    /// Алгоритм 7, выполнение задачи (Execute): временные и останавливающие риски,
    /// остановка работы в 21:00 и возврат остатка в цель.
    /// </summary>
    public class TaskExecutionSimulatorTests
    {
        private WorkDayLimiter _limiter;
        private TaskExecutionSimulator _simulator;
        private TaskRequest _dayRequest;
        private ScheduledTask _dayTask;

        [SetUp]
        public void SetUp()
        {
            var settings = new WorkDaySettings();
            _limiter = new WorkDayLimiter(settings);
            _simulator = new TaskExecutionSimulator(settings);

            // 18:00, серп, 225 шт. – по плану ровно до 21:00.
            _dayRequest = FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, FarmCatalog.Sickle, 18, 225);
            TaskValidationResult plan = _limiter.Validate(_dayRequest, new List<ScheduledTask>());
            Assert.AreEqual(TaskCheckStatus.Ok, plan.Status);
            Assert.AreEqual("21:00", WorkDayLimiter.FormatHour(plan.EndHour));
            _dayTask = _limiter.ToScheduledTask(_dayRequest, plan, "t225");
        }

        [Test]
        public void RainWithoutCloak_StopsAt21_ReturnsRestToGoal()
        {
            ExecutionResult e = _simulator.Execute(_dayTask, _dayRequest,
                new List<RiskFactor> { FarmCatalog.Rain(19, 20, false) });
            Assert.AreEqual(ExecutionOutcome.StoppedAtDayEnd, e.Outcome);
            Assert.AreEqual(202, e.CompletedQuantity);
            Assert.AreEqual(23, e.ReturnedToGoal);
        }

        [Test]
        public void RainWithCloak_IsCompletedAt21()
        {
            ExecutionResult e = _simulator.Execute(_dayTask, _dayRequest,
                new List<RiskFactor> { FarmCatalog.Rain(19, 20, true) });
            Assert.AreEqual(ExecutionOutcome.Completed, e.Outcome);
            Assert.AreEqual(225, e.CompletedQuantity);
            Assert.AreEqual("21:00", WorkDayLimiter.FormatHour(e.ActualEndHour));
        }

        [Test]
        public void StormWithoutShelter_StopsTask_NothingDone()
        {
            ExecutionResult e = _simulator.Execute(_dayTask, _dayRequest,
                new List<RiskFactor> { FarmCatalog.Storm(false) });
            Assert.AreEqual(ExecutionOutcome.StoppedByRisk, e.Outcome);
            Assert.AreEqual(0, e.CompletedQuantity);
            Assert.AreEqual(225, e.ReturnedToGoal);
        }

        [Test]
        public void HoursMode_RainForWholeSlot_OutOfAllocatedTime()
        {
            TaskRequest hours = FarmCatalog.HoursRequest(FarmCatalog.Worker, FarmCatalog.WheatCut, null, 18, 2);
            TaskValidationResult plan = _limiter.Validate(hours, new List<ScheduledTask>());
            Assert.AreEqual(TaskCheckStatus.Ok, plan.Status);
            Assert.AreEqual(100, plan.Quantity);

            ScheduledTask task = _limiter.ToScheduledTask(hours, plan, "t2h");
            ExecutionResult e = _simulator.Execute(task, hours, new List<RiskFactor> { FarmCatalog.Rain(18, 20, false) });
            Assert.AreEqual(ExecutionOutcome.OutOfAllocatedTime, e.Outcome);
            Assert.AreEqual(70, e.CompletedQuantity);
            Assert.AreEqual(30, e.ReturnedToGoal);
        }
    }
}
