using NzbDrone.Core.Applications;
using NzbDrone.SignalR;
using Runarr.Http;

namespace Runarr.Api.V1.Applications
{
    [V1ApiController("applications")]
    public class ApplicationController : ProviderControllerBase<ApplicationResource, ApplicationBulkResource, IApplication, ApplicationDefinition>
    {
        public static readonly ProviderResourceMapper<ApplicationResource, ApplicationDefinition> ResourceMapper = new();
        public static readonly ProviderBulkResourceMapper<ApplicationBulkResource, ApplicationDefinition> BulkResourceMapper = new();

        public ApplicationController(IBroadcastSignalRMessage signalRBroadcaster, ApplicationFactory applicationsFactory)
            : base(signalRBroadcaster, applicationsFactory, "applications", ResourceMapper, BulkResourceMapper)
        {
        }

        protected override bool IncludeInTestAll(ApplicationDefinition definition) => true;
    }
}
