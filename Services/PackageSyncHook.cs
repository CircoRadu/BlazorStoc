namespace BlazorStoc.Services;

/// <summary>
/// What the services of proposals and bug reports tell the package server module (Modules/PackageServer) after they save or delete an item, so its package on the server is renewed or taken
/// away. A hook never throws: saving an item must not fail because the server is out. The kinds are "propunere" and "bug".
/// </summary>
public interface IPackageSyncHook
{
    Task OnChangedAsync(string kind, int id, CancellationToken cancellationToken = default);
    /// <summary>One or more items were deleted: the server is reconciled with the database.</summary>
    Task OnRemovedAsync(string kind, CancellationToken cancellationToken = default);
}
