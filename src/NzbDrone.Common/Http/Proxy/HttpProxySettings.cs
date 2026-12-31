using System;
using System.Net;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Common.Http.Proxy
{
    public class HttpProxySettings
    {
        public HttpProxySettings(ProxyType type, string host, int port, string bypassFilter, bool bypassLocalAddress, string username = null, string password = null)
        {
            Type = type;
            Host = host.IsNullOrWhiteSpace() ? "127.0.0.1" : host;
            Port = port;
            Username = username ?? string.Empty;
            Password = password ?? string.Empty;
            BypassFilter = bypassFilter ?? string.Empty;
            BypassLocalAddress = bypassLocalAddress;
        }

        public ProxyType Type { get; private set; }
        public string Host { get; private set; }
        public int Port { get; private set; }
        public string Username { get; private set; }
        public string Password { get; private set; }
        public string BypassFilter { get; private set; }
        public bool BypassLocalAddress { get; private set; }

        public NetworkCredential GetCredentials() => Username.IsNullOrWhiteSpace() ? null : new NetworkCredential(Username, Password);

        public IWebProxy CreateWebProxy() => new FixedProxy(GetAddress(), GetCredentials());

        public Uri GetAddress()
        {
            var scheme = Type switch
            {
                ProxyType.Http => "http",
                ProxyType.Socks4 => "socks4a",
                ProxyType.Socks5 => "socks5",
                _ => throw new InvalidOperationException("Unsupported proxy type")
            };

            if (Uri.CheckHostName(Host) == UriHostNameType.Unknown || Port is < 1 or > 65535)
            {
                throw new InvalidOperationException("Invalid proxy address");
            }

            return new UriBuilder(scheme, Host, Port).Uri;
        }

        public string Key => string.Join("_",
            Type,
            Host,
            Port,
            Username,
            Password,
            BypassFilter,
            BypassLocalAddress);

        // The settings provider already applied the bypass rules for this destination.
        private sealed class FixedProxy(Uri address, NetworkCredential credentials) : IWebProxy
        {
            public ICredentials Credentials { get; set; } = credentials;
            public Uri GetProxy(Uri destination) => address;
            public bool IsBypassed(Uri host) => false;
        }
    }
}
