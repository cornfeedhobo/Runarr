using NzbDrone.Core.RootFolders;

namespace Runarr.Api.V1.RootFolders
{
    public record RootFolderRequest(string Path);

    public record RootFolderResource(int Id, string Path, bool Accessible, long? FreeSpace)
    {
        public static RootFolderResource From(FolderStatus status) => new(status.Root.Id, status.Root.Path, status.Accessible, status.FreeSpace);
    }
}
