using System.Linq;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.RootFolders;
using Runarr.Http;

namespace Runarr.Api.V1.RootFolders
{
    public record RemotePathMappingRequest(int ApplicationId, string RemotePath, int RootFolderId);

    [V1ApiController("remotepathmapping")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(401)]
    public class RemotePathMappingController(IRootFolderRepository folders) : Controller
    {
        [HttpGet]
        [ProducesResponseType(typeof(RemotePathMapping[]), 200)]
        public RemotePathMapping[] GetAll() => folders.Mappings();

        [HttpGet("{id:int:min(1)}")]
        [ProducesResponseType(typeof(RemotePathMapping), 200)]
        [ProducesResponseType(404)]
        public ActionResult<RemotePathMapping> Get(int id) =>
            folders.Mappings().SingleOrDefault(m => m.Id == id) is { } mapping ? mapping : NotFound();

        [HttpPost]
        [ProducesResponseType(typeof(RemotePathMapping), 201)]
        [ProducesResponseType(typeof(ValidationFailure[]), 400)]
        public ActionResult<RemotePathMapping> Create([FromBody] RemotePathMappingRequest request)
        {
            var mapping = folders.SaveMapping(null, request.ApplicationId, request.RemotePath, request.RootFolderId);
            return CreatedAtAction(nameof(Get), new { id = mapping.Id }, mapping);
        }

        [HttpPut("{id:int:min(1)}")]
        [ProducesResponseType(typeof(RemotePathMapping), 200)]
        [ProducesResponseType(typeof(ValidationFailure[]), 400)]
        [ProducesResponseType(404)]
        public RemotePathMapping Update(int id, [FromBody] RemotePathMappingRequest request) =>
            folders.SaveMapping(id, request.ApplicationId, request.RemotePath, request.RootFolderId);

        [HttpDelete("{id:int:min(1)}")]
        [ProducesResponseType(200)]
        [ProducesResponseType(404)]
        public IActionResult Delete(int id) => folders.RemoveMapping(id) ? Ok() : NotFound();
    }
}
