using System.Collections.Generic;
using NUnit.Framework;

namespace Planner.Tests
{
    /// <summary>
    /// Алгоритм 7, постановка задачи (Validate) и подсказка объёма (SuggestVolume):
    /// примеры из документа формул и пограничные случаи.
    /// </summary>
    public class WorkDayLimiterTests
    {
        private WorkDayLimiter _limiter;
        private WorkDayLimiter _clampLimiter;
        private List<ScheduledTask> _none;
        private List<ScheduledTask> _busy;

        [SetUp]
        public void SetUp()
        {
            _limiter = new WorkDayLimiter(new WorkDaySettings());
            _clampLimiter = new WorkDayLimiter(new WorkDaySettings { Overflow = OverflowPolicy.ClampToMax });
            _none = new List<ScheduledTask>();
            _busy = new List<ScheduledTask>
            {
                new ScheduledTask { Id = "t1", WorkerId = FarmCatalog.Worker.Id, Day = 1, StartHour = 9, EndHour = 11, Quantity = 100 }
            };
        }

        private static string H(double hour) => WorkDayLimiter.FormatHour(hour);

        [Test]
        public void At19_NoTool_150_IsRejected_QmaxIs100()
        {
            var r = _limiter.Validate(FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, null, 19, 150), _none);
            Assert.IsFalse(r.IsAllowed);
            Assert.AreEqual(TaskCheckStatus.ExceedsWorkDay, r.Status);
            Assert.AreEqual(100, r.MaxQuantity);
        }

        [Test]
        public void At19_MudWithoutBoots_70_IsAllowed_EndsAt21()
        {
            var r = _limiter.Validate(FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, null, 19, 70,
                                                          FarmCatalog.Mud(false)), _none);
            Assert.AreEqual(TaskCheckStatus.Ok, r.Status);
            Assert.AreEqual(70, r.MaxQuantity);
            Assert.AreEqual("21:00", H(r.EndHour));
        }

        [Test]
        public void At19_MudWithoutBoots_71_IsRejected()
        {
            var r = _limiter.Validate(FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, null, 19, 71,
                                                          FarmCatalog.Mud(false)), _none);
            Assert.AreEqual(TaskCheckStatus.ExceedsWorkDay, r.Status);
        }

        [Test]
        public void At9_Sickle_100_Takes133Hours_EndsAt1020()
        {
            var r = _limiter.Validate(FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, FarmCatalog.Sickle, 9, 100), _none);
            Assert.AreEqual(TaskCheckStatus.Ok, r.Status);
            Assert.AreEqual(1.33, r.DurationHours, 1e-9);
            Assert.AreEqual("10:20", H(r.EndHour));
        }

        [Test]
        public void SameWorker_OverlappingTask_IsRejected()
        {
            var r = _limiter.Validate(FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, null, 10, 50), _busy);
            Assert.AreEqual(TaskCheckStatus.Overlap, r.Status);
            Assert.IsNotNull(r.ConflictTask);
            Assert.AreEqual("t1", r.ConflictTask.Id);
        }

        [Test]
        public void SameWorker_AdjacentTask_IsAllowed()
        {
            var r = _limiter.Validate(FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, null, 11, 50), _busy);
            Assert.AreEqual(TaskCheckStatus.Ok, r.Status);
        }

        [Test]
        public void OtherWorker_SameTime_IsAllowed()
        {
            var r = _limiter.Validate(FarmCatalog.Request(FarmCatalog.Son, FarmCatalog.WheatCut, null, 10, 50), _busy);
            Assert.AreEqual(TaskCheckStatus.Ok, r.Status);
        }

        [Test]
        public void HoursMode_3HoursAt19_IsRejected()
        {
            var r = _limiter.Validate(FarmCatalog.HoursRequest(FarmCatalog.Worker, FarmCatalog.WheatCut, null, 19, 3), _none);
            Assert.AreEqual(TaskCheckStatus.ExceedsWorkDay, r.Status);
        }

        [Test]
        public void ClampToMax_HoursMode_3HoursAt19_IsClampedTo2Hours()
        {
            var r = _clampLimiter.Validate(FarmCatalog.HoursRequest(FarmCatalog.Worker, FarmCatalog.WheatCut, null, 19, 3), _none);
            Assert.AreEqual(TaskCheckStatus.Clamped, r.Status);
            Assert.AreEqual(100, r.Quantity);
            Assert.AreEqual(2.0, r.AllocatedHours, 1e-9);
        }

        [Test]
        public void ClampToMax_150At19_IsClampedTo100()
        {
            var r = _clampLimiter.Validate(FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, null, 19, 150), _none);
            Assert.AreEqual(TaskCheckStatus.Clamped, r.Status);
            Assert.AreEqual(100, r.Quantity);
            Assert.AreEqual("21:00", H(r.EndHour));
        }

        [TestCase(21.5)]
        [TestCase(7.0)]
        public void StartOutsideWorkDay_IsRejected(double start)
        {
            var r = _limiter.Validate(FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, null, start, 10), _none);
            Assert.AreEqual(TaskCheckStatus.StartOutsideWorkDay, r.Status);
        }

        [Test]
        public void Start2059_IsRoundedDownTo20()
        {
            var r = _limiter.Validate(FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, null, 20.99, 50), _none);
            Assert.AreEqual(TaskCheckStatus.Ok, r.Status);
            Assert.AreEqual("20:00", H(r.StartHour));
            Assert.AreEqual("21:00", H(r.EndHour));
        }

        [Test]
        public void FarmersSon_At19_QmaxIs80()
        {
            var r = _limiter.Validate(FarmCatalog.Request(FarmCatalog.Son, FarmCatalog.WheatCut, null, 19, 150), _none);
            Assert.AreEqual(TaskCheckStatus.ExceedsWorkDay, r.Status);
            Assert.AreEqual(80, r.MaxQuantity);
        }

        [Test]
        public void MoreThanGoalRemaining_IsRejected()
        {
            TaskRequest goal = FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, null, 8, 250);
            goal.GoalRemaining = 200;
            Assert.AreEqual(TaskCheckStatus.ExceedsGoalRemaining, _limiter.Validate(goal, _none).Status);
        }

        [Test]
        public void MoreThanPreviousOperationPrepared_IsRejected()
        {
            TaskRequest chain = FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCollect, null, 9, 60);
            chain.AvailableFromPreviousOperation = 0;
            Assert.AreEqual(TaskCheckStatus.ExceedsPreviousOperation, _limiter.Validate(chain, _none).Status);
        }

        [Test]
        public void ZeroWorkerCoefficient_IsZeroSpeed()
        {
            var lazy = new WorkerData { Id = "w0", Name = "Тест", WorkerCoefficient = 0 };
            var r = _limiter.Validate(FarmCatalog.Request(lazy, FarmCatalog.WheatCut, null, 9, 10), _none);
            Assert.AreEqual(TaskCheckStatus.ZeroSpeed, r.Status);
        }

        [Test]
        public void NullRequest_IsInvalidInput()
        {
            Assert.AreEqual(TaskCheckStatus.InvalidInput, _limiter.Validate(null, _none).Status);
        }

        [Test]
        public void Suggestion_At19_IgnoresTool_Is100()
        {
            TaskRequest drag = FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, FarmCatalog.Sickle, 19, 0);
            VolumeSuggestion s = _limiter.SuggestVolume(drag);
            Assert.AreEqual(100, s.Quantity);
            Assert.IsTrue(s.CanFit);
        }

        [Test]
        public void Suggestion_At19_IsLimitedByGoalRemaining()
        {
            TaskRequest drag = FarmCatalog.Request(FarmCatalog.Worker, FarmCatalog.WheatCut, FarmCatalog.Sickle, 19, 0);
            drag.GoalRemaining = 60;
            Assert.AreEqual(60, _limiter.SuggestVolume(drag).Quantity);
        }
    }
}
