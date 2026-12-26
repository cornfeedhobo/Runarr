using Microsoft.AspNetCore.Authorization.Infrastructure;

namespace Runarr.Http.Authentication
{
    public class BypassableDenyAnonymousAuthorizationRequirement : DenyAnonymousAuthorizationRequirement
    {
    }
}
