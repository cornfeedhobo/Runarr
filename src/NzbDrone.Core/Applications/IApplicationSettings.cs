using NzbDrone.Core.ThingiProvider;

namespace NzbDrone.Core.Applications
{
    public interface IApplicationSettings : IProviderConfig
    {
        string BaseUrl { get; }
        string ApiKey { get; }
        string AuthUsername { get; }
        string AuthPassword { get; }
    }
}
