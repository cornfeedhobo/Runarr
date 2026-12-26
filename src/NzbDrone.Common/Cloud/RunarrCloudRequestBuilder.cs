using NzbDrone.Common.Http;

namespace NzbDrone.Common.Cloud
{
    public interface IRunarrCloudRequestBuilder
    {
        IHttpRequestBuilderFactory Services { get; }
        IHttpRequestBuilderFactory Releases { get; }
    }

    public class RunarrCloudRequestBuilder : IRunarrCloudRequestBuilder
    {
        public RunarrCloudRequestBuilder()
        {
            Services = new HttpRequestBuilder("https://runarr.servarr.com/v1/")
                .CreateFactory();

            Releases = new HttpRequestBuilder("https://releases.servarr.com/v1/")
                .CreateFactory();
        }

        public IHttpRequestBuilderFactory Services { get; private set; }

        public IHttpRequestBuilderFactory Releases { get; private set; }
    }
}
