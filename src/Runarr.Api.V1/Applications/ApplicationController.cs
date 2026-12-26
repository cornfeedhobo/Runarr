using System;
using System.Linq;
using FluentValidation;
using FluentValidation.Results;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Applications.Sonarr;
using NzbDrone.SignalR;
using Runarr.Http;

namespace Runarr.Api.V1.Applications
{
    [V1ApiController("applications")]
    public class ApplicationController : ProviderControllerBase<ApplicationResource, ApplicationBulkResource, IApplication, ApplicationDefinition>
    {
        public static readonly ProviderResourceMapper<ApplicationResource, ApplicationDefinition> ResourceMapper = new ApplicationMapper();
        public static readonly ProviderBulkResourceMapper<ApplicationBulkResource, ApplicationDefinition> BulkResourceMapper = new();

        public ApplicationController(IBroadcastSignalRMessage signalRBroadcaster, ApplicationFactory applicationsFactory)
            : base(signalRBroadcaster, applicationsFactory, "applications", ResourceMapper, BulkResourceMapper)
        {
        }

        private sealed class ApplicationMapper : ProviderResourceMapper<ApplicationResource, ApplicationDefinition>
        {
            public override ApplicationDefinition ToModel(ApplicationResource resource, ApplicationDefinition existingDefinition)
            {
                if (!string.Equals(resource?.ConfigContract, nameof(SonarrSettings), StringComparison.InvariantCultureIgnoreCase) || existingDefinition?.Settings is not SonarrSettings old)
                {
                    return base.ToModel(resource, existingDefinition);
                }

                var fields = resource.Fields.Where(f => f.Name is "nzbDavApiKey" or "nzbDavBaseUrl" or "nzbDavClientName").ToList();
                if (fields.Count == 0)
                {
                    var definition = base.ToModel(resource, existingDefinition);
                    var settings = (SonarrSettings)definition.Settings;
                    settings.NzbDavClientName = old.NzbDavClientName;
                    settings.NzbDavBaseUrl = old.NzbDavBaseUrl;
                    settings.NzbDavApiKey = old.NzbDavApiKey;
                    return definition;
                }

                string Value(string name) => fields.Find(f => f.Name == name)?.Value?.ToString();
                if (fields.Count != 3 || fields.Select(f => f.Name).Distinct().Count() != 3 ||
                    (Value("nzbDavApiKey") == "********" && (Value("nzbDavBaseUrl") != old.NzbDavBaseUrl || Value("nzbDavClientName") != old.NzbDavClientName)))
                {
                    throw new ValidationException(new[] { new ValidationFailure("NzbDavApiKey", "Supply all NZBdav settings and re-enter the key when changing the binding.") });
                }

                return base.ToModel(resource, existingDefinition);
            }
        }

        protected override bool IncludeInTestAll(ApplicationDefinition definition) => true;
    }
}
