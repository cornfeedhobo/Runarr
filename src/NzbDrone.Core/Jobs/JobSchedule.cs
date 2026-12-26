using System;
using FluentValidation;
using FluentValidation.Results;

namespace NzbDrone.Core.Jobs
{
    public static class JobSchedule
    {
        public static void Set(Job job, int? minutes, DateTime now)
        {
            if (minutes == job.IntervalMinutes)
            {
                return;
            }

            if (minutes is <= 0 || minutes > (DateTime.MaxValue - now).Ticks / TimeSpan.TicksPerMinute)
            {
                throw new ValidationException(new[] { new ValidationFailure("IntervalMinutes", "Enter a positive whole number of minutes") });
            }

            job.IntervalMinutes = minutes;
            job.NextDueUtc = minutes.HasValue ? now.AddMinutes(minutes.Value) : null;
        }

        public static DateTime? Next(Job job, DateTime now)
        {
            if (job.NextDueUtc is not DateTime due || due > now)
            {
                return job.NextDueUtc;
            }

            var period = checked(job.IntervalMinutes.Value * TimeSpan.TicksPerMinute);
            return now.AddTicks(period - ((now - due).Ticks % period));
        }
    }
}
