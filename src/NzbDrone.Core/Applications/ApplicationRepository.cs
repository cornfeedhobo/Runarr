using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.ThingiProvider;

namespace NzbDrone.Core.Applications
{
    public interface IApplicationsRepository : IProviderRepository<ApplicationDefinition>
    {
    }

    public class ApplicationRepository : ProviderRepository<ApplicationDefinition>, IApplicationsRepository
    {
        public ApplicationRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }
    }
}
