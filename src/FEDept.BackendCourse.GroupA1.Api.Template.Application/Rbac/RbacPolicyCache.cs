using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;

// singleton: one snapshot per process, swapped whole so readers never see a half-built policy
public sealed class RbacPolicyCache(RbacAudit audit)
{
    private readonly SemaphoreSlim _reloadLock = new(1, 1);
    private RbacPolicySnapshot? _current;

    // reuses the snapshot only when its version equals databaseVersion, else loads the current one; null when loading failed.
    // a lower database version (restore, failover) reloads too: the cached policy is no longer the stored one
    public async Task<RbacPolicySnapshot?> GetAsync(long databaseVersion,
        Func<CancellationToken, Task<RbacPolicySnapshot>> load, CancellationToken ct)
    {
        var current = Volatile.Read(ref _current);
        if (current is not null && current.Version == databaseVersion)
        {
            return current;
        }

        await _reloadLock.WaitAsync(ct);
        try
        {
            current = Volatile.Read(ref _current);
            if (current is not null && current.Version == databaseVersion)
            {
                return current;
            }

            try
            {
                var loaded = await load(ct);
                Volatile.Write(ref _current, loaded);
                audit.SnapshotReloaded(loaded.Version);
                return loaded;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // never serve the old snapshot after a failed load: it may grant what was revoked
                Volatile.Write(ref _current, null);
                audit.SnapshotReloadFailed(exception.GetType().Name);
                return null;
            }
        }
        finally
        {
            _reloadLock.Release();
        }
    }
}
