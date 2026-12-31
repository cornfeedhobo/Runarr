using System;
using System.Linq;
using System.Net;
using NetTools;
using NzbDrone.Common.Http.Proxy;
using NzbDrone.Core.Configuration;

namespace NzbDrone.Core.Http
{
    public class HttpProxySettingsProvider : IHttpProxySettingsProvider
    {
        private readonly IConfigService _configService;

        public HttpProxySettingsProvider(IConfigService configService)
        {
            _configService = configService;
        }

        public (HttpProxySettings Proxy, bool Bypassed) GetProxySettings(Uri destination)
        {
            if (!_configService.ProxyEnabled)
            {
                return (null, false);
            }

            var proxy = new HttpProxySettings(_configService.ProxyType,
                                              _configService.ProxyHostname,
                                              _configService.ProxyPort,
                                              _configService.ProxyBypassFilter,
                                              _configService.ProxyBypassLocalAddresses,
                                              _configService.ProxyUsername,
                                              _configService.ProxyPassword);

            return ShouldProxyBeBypassed(proxy, destination) ? (null, true) : (proxy, false);
        }

        public bool ShouldProxyBeBypassed(HttpProxySettings proxy, Uri destination)
        {
            // WebProxy always bypasses loopback, even with BypassProxyOnLocal turned off.
            if (proxy.BypassLocalAddress && new WebProxy("http://localhost", true).IsBypassed(destination))
            {
                return true;
            }

            var host = destination.IdnHost;
            return proxy.BypassFilter.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(filter => host.Equals(filter, StringComparison.OrdinalIgnoreCase) ||
                               destination.Authority.Equals(filter, StringComparison.OrdinalIgnoreCase) ||
                               (filter.StartsWith("*.") && host.EndsWith(filter[1..], StringComparison.OrdinalIgnoreCase)) ||
                               (IPAddress.TryParse(host, out var address) && IPAddressRange.TryParse(filter, out var range) && range.Contains(address)));
        }
    }
}
