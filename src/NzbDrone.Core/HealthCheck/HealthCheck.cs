using System;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.HealthCheck
{
    public class HealthCheck : ModelBase
    {
        public Type Source { get; set; }
        public HealthCheckResult Type { get; set; }
        public HealthCheckReason Reason { get; set; }
        public string Message { get; set; }

        public HealthCheck()
        {
        }

        public HealthCheck(Type source)
        {
            Source = source;
            Type = HealthCheckResult.Ok;
        }

        public HealthCheck(Type source, HealthCheckResult type, HealthCheckReason reason, string message)
        {
            Source = source;
            Type = type;
            Reason = reason;
            Message = message;
        }
    }

    public enum HealthCheckResult
    {
        Ok = 0,
        Notice = 1,
        Warning = 2,
        Error = 3
    }

    public enum HealthCheckReason
    {
        AllowedHostsNotConfigured,
        AppDataLocation,
        ApplicationLongTermStatusAllUnavailable,
        ApplicationLongTermStatusUnavailable,
        ApplicationStatusAllClients,
        ApplicationStatusSingleClient,
        MinimumApiKeyLength,
        NotificationStatusAll,
        NotificationStatusSingle,
        ProxyBadRequest,
        ProxyFailed,
        ProxyResolveIp,
        ReleaseBranch,
        ServerNotification,
        SystemTime,
        UpdateAvailable,
        UpdateStartupNotWritable,
        UpdateStartupTranslocation,
        UpdateUiNotWritable
    }
}
