using System;

namespace NzbDrone.Common.Exceptions
{
    public class RunarrStartupException : NzbDroneException
    {
        public RunarrStartupException(string message, params object[] args)
            : base("Runarr failed to start: " + string.Format(message, args))
        {
        }

        public RunarrStartupException(string message)
            : base("Runarr failed to start: " + message)
        {
        }

        public RunarrStartupException()
            : base("Runarr failed to start")
        {
        }

        public RunarrStartupException(Exception innerException, string message, params object[] args)
            : base("Runarr failed to start: " + string.Format(message, args), innerException)
        {
        }

        public RunarrStartupException(Exception innerException, string message)
            : base("Runarr failed to start: " + message, innerException)
        {
        }

        public RunarrStartupException(Exception innerException)
            : base("Runarr failed to start: " + innerException.Message)
        {
        }
    }
}
