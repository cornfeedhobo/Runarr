using System.Linq;
using System.Threading.Tasks;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.RootFolders;
using Runarr.Http;

namespace Runarr.Api.V1.RootFolders
{
    [V1ApiController("rootfolder")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(401)]
    public class RootFolderController(IRootFolderService folders) : Controller
    {
        [HttpGet]
        [ProducesResponseType(typeof(RootFolderResource[]), 200)]
        public async Task<RootFolderResource[]> GetAll() =>
            (await folders.All()).Select(RootFolderResource.From).ToArray();

        [HttpGet("{id:int:min(1)}")]
        [ProducesResponseType(typeof(RootFolderResource), 200)]
        [ProducesResponseType(404)]
        public async Task<RootFolderResource> Get(int id) => RootFolderResource.From(await folders.Get(id));

        [HttpDelete("{id:int:min(1)}")]
        [ProducesResponseType(typeof(ValidationFailure[]), 400)]
        [ProducesResponseType(200)]
        [ProducesResponseType(404)]
        public IActionResult Delete(int id) => folders.Remove(id) ? Ok() : NotFound();

        [HttpPost]
        [ProducesResponseType(typeof(RootFolderResource), 201)]
        [ProducesResponseType(typeof(ValidationFailure[]), 400)]
        public async Task<ActionResult<RootFolderResource>> Create([FromBody] RootFolderRequest request)
        {
            var result = RootFolderResource.From(await folders.Add(request.Path));
            return CreatedAtAction(nameof(Get), new { id = result.Id }, result);
        }
    }
}
