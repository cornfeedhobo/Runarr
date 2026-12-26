using System;
using System.Collections.Generic;
using FluentValidation.Results;
using NLog;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.ThingiProvider;

namespace NzbDrone.Core.Applications
{
    public interface IApplicationFactory : IProviderFactory<IApplication, ApplicationDefinition>
    {
    }

    public class ApplicationFactory : ProviderFactory<IApplication, ApplicationDefinition>, IApplicationFactory
    {
        private readonly IApplicationStatusService _applicationStatusService;

        public ApplicationFactory(IApplicationStatusService applicationStatusService,
                                  IApplicationsRepository providerRepository,
                                  IEnumerable<IApplication> providers,
                                  IServiceProvider container,
                                  IEventAggregator eventAggregator,
                                  Logger logger)
            : base(providerRepository, providers, container, eventAggregator, logger)
        {
            _applicationStatusService = applicationStatusService;
        }

        public override ValidationResult Test(ApplicationDefinition definition)
        {
            try
            {
                var validation = definition.Settings.Validate();
                var result = validation.IsValid ? base.Test(definition) : validation;

                if (definition.Id != 0)
                {
                    if (result.IsValid)
                    {
                        _applicationStatusService.RecordSuccess(definition.Id);
                    }
                    else
                    {
                        _applicationStatusService.RecordFailure(definition.Id);
                    }
                }

                return result;
            }
            catch (Exception)
            {
                return new ValidationResult(new[] { new ValidationFailure(string.Empty, "Unable to test this connection.") });
            }
        }
    }
}
