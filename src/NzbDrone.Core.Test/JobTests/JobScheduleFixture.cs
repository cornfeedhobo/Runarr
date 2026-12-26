using System;
using FluentAssertions;
using FluentValidation;
using NUnit.Framework;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Test.JobTests
{
    [TestFixture]
    public class JobScheduleFixture
    {
        private static readonly DateTime Start = new(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);

        [Test]
        public void edits_preserve_the_cadence_until_changed_or_disabled()
        {
            var job = new Job();
            JobSchedule.Set(job, 10, Start);
            JobSchedule.Set(job, 10, Start.AddMinutes(5));
            job.NextDueUtc.Should().Be(Start.AddMinutes(10));
            JobSchedule.Set(job, 20, Start.AddMinutes(5));
            job.NextDueUtc.Should().Be(Start.AddMinutes(25));
            JobSchedule.Set(job, null, Start.AddMinutes(7));
            job.NextDueUtc.Should().BeNull();
            job.IntervalMinutes.Should().BeNull();
        }

        [TestCase(0)]
        [TestCase(-1)]
        [TestCase(2)]
        public void invalid_or_overflowing_intervals_cannot_change_the_job(int minutes)
        {
            var job = new Job();
            Assert.Throws<ValidationException>(() => JobSchedule.Set(job, minutes, DateTime.MaxValue.AddMinutes(-1)));
            job.IntervalMinutes.Should().BeNull();
            job.NextDueUtc.Should().BeNull();
        }

        [TestCase(9, 10)]
        [TestCase(10, 20)]
        [TestCase(11, 20)]
        [TestCase(42, 50)]
        public void skip_elapsed_slots_even_when_a_manual_run_crosses_one_between_ticks(int elapsed, int next)
        {
            var job = new Job();
            JobSchedule.Set(job, 10, Start);
            JobSchedule.Next(job, Start.AddMinutes(elapsed)).Should().Be(Start.AddMinutes(next));
        }
    }
}
