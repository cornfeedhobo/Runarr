using System;

namespace NzbDrone.Common.Http.Proxy
{
    public interface IHttpProxySettingsProvider
    {
        (HttpProxySettings Proxy, bool Bypassed) GetProxySettings(Uri destination);
    }
}
