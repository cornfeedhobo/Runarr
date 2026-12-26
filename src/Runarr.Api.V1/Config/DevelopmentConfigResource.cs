using NzbDrone.Core.Configuration;
using Runarr.Http.REST;

namespace Runarr.Api.V1.Config
{
    public class DevelopmentConfigResource : RestResource
    {
        //Loggings
        public string ConsoleLogLevel { get; set; }
        public bool LogSql { get; set; }
        public int LogRotate { get; set; }
        public bool FilterSentryEvents { get; set; }
    }

    public static class DevelopmentConfigResourceMapper
    {
        public static DevelopmentConfigResource ToResource(this IConfigFileProvider model)
        {
            return new DevelopmentConfigResource
            {
                ConsoleLogLevel = model.ConsoleLogLevel,
                LogSql = model.LogSql,
                LogRotate = model.LogRotate,
                FilterSentryEvents = model.FilterSentryEvents
            };
        }
    }
}
