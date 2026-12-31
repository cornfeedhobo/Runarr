using System;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.JobTests
{
    [TestFixture]
    public class JobWriteFixture : DbTest<JobRepository, Job>
    {
        [Test]
        public void settings_survive_claim_and_checkpoints()
        {
            var job = Subject.Insert(new Job { Name = "Search", JobType = "searchMissing", ApplicationIds = [1], SearchScope = "combined", ConcurrentSearches = true });
            Subject.Get(job.Id).SearchScope.Should().Be("combined");
            job.SearchScope = "randomProvider";
            job.ConcurrentSearches = false;
            Subject.TrySave(job).Should().BeTrue();
            job = Subject.Get(job.Id);
            job.State = JobState.Waiting;
            var run = new JobRun { JobId = job.Id, JobName = job.Name, JobType = job.JobType, Trigger = "manual", State = job.State };
            var app = new JobRunApp { ApplicationId = 1, State = job.State };
            Subject.Claim(job, run, [app], null).Should().BeTrue();
            job.State = run.State = app.State = JobState.Running;
            Subject.Checkpoint(job, run, app).Should().BeTrue();
            job.State = app.State = JobState.Succeeded;
            run.Finish(job.State, DateTime.UtcNow);
            Subject.Checkpoint(job, run, app).Should().BeTrue();
            var saved = Subject.Get(job.Id);
            saved.SearchScope.Should().Be("randomProvider");
            saved.ConcurrentSearches.Should().BeFalse();
        }

        [Test]
        public void checkpoints_keep_edits_and_skip_elapsed_slots_on_the_new_schedule()
        {
            var job = Subject.Insert(new Job { Name = "Original", ApplicationIds = [1], JobType = RemoveLocalizedReleases.TypeId, CleanupOptions = new CleanupOptions(ConfirmEnabled: true, KeepTitleLanguages: [3]) });
            job.State = JobState.Waiting;
            var run = new JobRun { JobId = job.Id, JobName = job.Name, JobType = job.JobType, Trigger = "manual", State = job.State };
            var app = new JobRunApp { ApplicationId = 1, State = job.State };
            Subject.Claim(job, run, [app], null).Should().BeTrue();

            var edit = Subject.Get(job.Id);
            edit.Name = "Edited";
            edit.CleanupOptions = edit.CleanupOptions with { ConfirmEnabled = false };
            edit.ApplicationIds = [2];
            Subject.TrySave(edit).Should().BeTrue();
            job.State = run.State = app.State = JobState.Running;
            Subject.Checkpoint(job, run, app).Should().BeTrue();
            Subject.ActiveRun(job.Id).JobName.Should().Be("Original");

            var now = DateTime.UtcNow.Date;
            edit = Subject.Get(job.Id);
            JobSchedule.Set(edit, 5, now);
            Subject.TrySave(edit).Should().BeTrue();
            job.State = app.State = JobState.Succeeded;
            run.Finish(job.State, now.AddMinutes(7));
            Subject.Checkpoint(job, run, app).Should().BeTrue();

            var saved = Subject.Get(job.Id);
            saved.Name.Should().Be("Edited");
            saved.CleanupOptions.ConfirmEnabled.Should().BeFalse();
            Subject.TrySave(edit).Should().BeFalse();
            saved.ApplicationIds.Should().Equal(2);
            saved.State.Should().Be(JobState.Succeeded);
            saved.NextDueUtc.Should().Be(now.AddMinutes(10));
        }

        [Test]
        public void a_due_claim_must_still_match_the_observed_slot_and_revision()
        {
            var now = DateTime.UtcNow;
            var job = Subject.Insert(new Job { Name = "Scheduled", IntervalMinutes = 1, NextDueUtc = now.AddMinutes(-1) });
            Subject.Due(now.AddMinutes(-2)).Should().BeEmpty();
            var claim = Subject.Due(now).Should().ContainSingle().Which;
            var due = claim.NextDueUtc.Value;
            claim.State = JobState.Waiting;
            claim.NextDueUtc = due.AddMinutes(2);
            Subject.TrySave(claim, now).Should().BeFalse();
            Subject.TrySave(claim, due).Should().BeTrue();
            Subject.TrySave(job).Should().BeFalse();
            Subject.Due(now.AddMinutes(2)).Should().BeEmpty();
            Subject.Get(job.Id).NextDueUtc.Should().Be(claim.NextDueUtc);
        }

        [Test]
        public void only_the_current_revision_can_change_or_delete_a_job()
        {
            var job = Subject.Insert(new Job { Name = "Scan", ApplicationIds = [7, 9] });
            var stale = Subject.Get(job.Id);
            stale.ApplicationIds.Should().Equal(7, 9);

            job.State = JobState.Waiting;
            var run = new JobRun { JobId = job.Id, JobType = job.JobType, Trigger = "manual", AcceptedAt = DateTime.UtcNow, State = JobState.Waiting };
            var app = new JobRunApp { ApplicationId = 7, ApplicationName = "Home", State = JobState.Waiting };
            Assert.Catch(() => Subject.Claim(job, run, [app, app], null));
            Subject.Get(job.Id).State.Should().Be(JobState.NeverRun);
            Subject.Claim(job, run, [app], null).Should().BeTrue();
            Subject.TrySave(stale).Should().BeFalse();
            Subject.TryDelete(stale).Should().BeFalse();

            var running = Subject.Get(job.Id);
            running.State.Should().Be(JobState.Waiting);
            Subject.ActiveRun(job.Id).Id.Should().Be(run.Id);
            running.State = JobState.Running;
            Subject.TrySave(running).Should().BeTrue();
            var recovered = Subject.Get(job.Id);
            recovered.State = JobState.Interrupted;
            Subject.TrySave(recovered).Should().BeTrue();
            running.State = JobState.Succeeded;
            Subject.TrySave(running).Should().BeFalse();
            Subject.Get(job.Id).State.Should().Be(JobState.Interrupted);
            Subject.TryDelete(recovered).Should().BeTrue();
        }
    }
}
