using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Syslog;
using NLog.Targets.Syslog.Settings;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http.Proxy;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Common.Instrumentation.Sentry;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Instrumentation
{
    public class ReconfigureLogging : IHandle<ConfigFileSavedEvent>, IHandle<ApplicationStartedEvent>, IHandle<ConfigSavedEvent>
    {
        private readonly IConfigFileProvider _configFileProvider;
        private readonly Lazy<IHttpProxySettingsProvider> _proxies;

        public ReconfigureLogging(IConfigFileProvider configFileProvider, Lazy<IHttpProxySettingsProvider> proxies)
        {
            _configFileProvider = configFileProvider;
            _proxies = proxies;
        }

        public void Reconfigure()
        {
            var minimumLogLevel = LogLevel.FromString(_configFileProvider.LogLevel);
            LogLevel minimumConsoleLogLevel;

            if (_configFileProvider.ConsoleLogLevel.IsNotNullOrWhiteSpace())
            {
                minimumConsoleLogLevel = LogLevel.FromString(_configFileProvider.ConsoleLogLevel);
            }
            else if (minimumLogLevel > LogLevel.Info)
            {
                minimumConsoleLogLevel = minimumLogLevel;
            }
            else
            {
                minimumConsoleLogLevel = LogLevel.Info;
            }

            var rules = LogManager.Configuration.LoggingRules;

            // Console
            ReconfigureConsole();
            SetMinimumLogLevel(rules, "consoleLogger", minimumConsoleLogLevel);

            //Log Files
            SetMinimumLogLevel(rules, "appFileInfo", minimumLogLevel <= LogLevel.Info ? LogLevel.Info : LogLevel.Off);
            SetMinimumLogLevel(rules, "appFileDebug", minimumLogLevel <= LogLevel.Debug ? LogLevel.Debug : LogLevel.Off);
            SetMinimumLogLevel(rules, "appFileTrace", minimumLogLevel <= LogLevel.Trace ? LogLevel.Trace : LogLevel.Off);
            ReconfigureFile();

            //Log Sql
            SqlBuilderExtensions.LogSql = _configFileProvider.LogSql;

            //Sentry
            ReconfigureSentry();

            LogManager.ReconfigExistingLoggers();
        }

        private void SetMinimumLogLevel(IList<LoggingRule> rules, string target, LogLevel minimumLogLevel)
        {
            foreach (var rule in rules.Where(v => v.Targets.Any(t => t.Name == target)))
            {
                SetMinimumLogLevel(rule, minimumLogLevel);
            }
        }

        private void SetMinimumLogLevel(LoggingRule rule, LogLevel minimumLogLevel)
        {
            foreach (var logLevel in GetLogLevels())
            {
                if (logLevel < minimumLogLevel)
                {
                    rule.DisableLoggingForLevel(logLevel);
                }
                else
                {
                    rule.EnableLoggingForLevel(logLevel);
                }
            }
        }

        private void ReconfigureFile()
        {
            foreach (var target in LogManager.Configuration.AllTargets.OfType<CleansingFileTarget>())
            {
                target.MaxArchiveFiles = _configFileProvider.LogRotate;
                target.ArchiveAboveSize = _configFileProvider.LogSizeLimit.Megabytes();
            }
        }

        private void ReconfigureSentry()
        {
            var sentryTarget = LogManager.Configuration.AllTargets.OfType<SentryTarget>().FirstOrDefault();
            if (sentryTarget != null)
            {
                sentryTarget.SentryEnabled = (RuntimeInfo.IsProduction && _configFileProvider.AnalyticsEnabled) || RuntimeInfo.IsDevelopment;
                sentryTarget.FilterEvents = _configFileProvider.FilterSentryEvents;
            }
        }

        private void ReconfigureConsole()
        {
            var consoleTarget = LogManager.Configuration.AllTargets.OfType<ColoredConsoleTarget>().FirstOrDefault();

            if (consoleTarget != null)
            {
                var format = _configFileProvider.ConsoleLogFormat;

                NzbDroneLogger.ConfigureConsoleLayout(consoleTarget, format);
            }
        }

        public void Handle(ApplicationStartedEvent message)
        {
            var sentry = LogManager.Configuration.AllTargets.OfType<SentryTarget>().FirstOrDefault();
            if (sentry != null)
            {
                sentry.ProxySettings = _proxies.Value;
            }

            ReconfigureSyslog();
        }

        public void Handle(ConfigSavedEvent message) => ReconfigureSyslog();

        private void ReconfigureSyslog()
        {
            LogManager.Configuration.RemoveRuleByName("syslog");
            LogManager.Configuration.RemoveTarget("syslogTarget");
            var server = _configFileProvider.SyslogServer;
            var port = _configFileProvider.SyslogPort;
            if (server.IsNotNullOrWhiteSpace())
            {
                // The syslog target sends UDP and cannot use an HTTP or SOCKS tunnel.
                if (_proxies.Value.GetProxySettings(new UriBuilder("udp", server, port).Uri).Proxy == null)
                {
                    SetSyslogParameters(server, port, LogLevel.FromString(_configFileProvider.SyslogLevel));
                }
                else
                {
                    LogManager.GetCurrentClassLogger().Warn("UDP syslog is disabled because the server requires a proxy");
                }
            }

            LogManager.ReconfigExistingLoggers();
        }

        private void SetSyslogParameters(string syslogServer, int syslogPort, LogLevel minimumLogLevel)
        {
            var syslogTarget = new SyslogTarget();

            syslogTarget.Name = "syslogTarget";
            syslogTarget.MessageSend.Protocol = ProtocolType.Udp;
            syslogTarget.MessageSend.Udp.Port = syslogPort;
            syslogTarget.MessageSend.Udp.Server = syslogServer;
            syslogTarget.MessageSend.Retry.ConstantBackoff.BaseDelay = 500;
            syslogTarget.MessageCreation.Rfc = RfcNumber.Rfc5424;
            syslogTarget.MessageCreation.Rfc5424.AppName = _configFileProvider.InstanceName;

            var loggingRule = new LoggingRule("*", minimumLogLevel, syslogTarget) { RuleName = "syslog" };

            LogManager.Configuration.AddTarget("syslogTarget", syslogTarget);
            LogManager.Configuration.LoggingRules.Add(loggingRule);
        }

        private List<LogLevel> GetLogLevels()
        {
            return new List<LogLevel>
                       {
                           LogLevel.Trace,
                           LogLevel.Debug,
                           LogLevel.Info,
                           LogLevel.Warn,
                           LogLevel.Error,
                           LogLevel.Fatal
                       };
        }

        public void Handle(ConfigFileSavedEvent message)
        {
            Reconfigure();
            ReconfigureSyslog();
        }
    }
}
