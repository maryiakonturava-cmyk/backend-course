using FEDept.BackendCourse.GroupA1.Api.Template.Application.Audit;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Models;
using FEDept.BackendCourse.GroupA1.Api.Template.Application.Rbac;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FEDept.BackendCourse.GroupA1.Api.Template.Tests.Rbac;

public sealed class RbacPolicyCacheTests
{
    private readonly RbacPolicyCache _cache = new(new RbacAudit(NullLogger<RbacAudit>.Instance));
    private int _loads;

    [Fact]
    public async Task ReusesSnapshot_WhenVersionCurrent()
    {
        var first = await _cache.GetAsync(3, LoadVersion(3), CancellationToken.None);
        var second = await _cache.GetAsync(3, LoadVersion(3), CancellationToken.None);

        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.Equal(1, _loads);
    }

    [Fact]
    public async Task Reloads_WhenDatabaseVersionNewer()
    {
        await _cache.GetAsync(1, LoadVersion(1), CancellationToken.None);

        var reloaded = await _cache.GetAsync(2, LoadVersion(2), CancellationToken.None);

        Assert.Equal(2, reloaded?.Version);
        Assert.Equal(2, _loads);
    }

    [Fact]
    public async Task Reloads_WhenDatabaseVersionOlder()
    {
        await _cache.GetAsync(5, LoadVersion(5), CancellationToken.None);

        // a restored database or a lagging replica: the cached policy is no longer the stored one
        var reloaded = await _cache.GetAsync(3, LoadVersion(3), CancellationToken.None);

        Assert.Equal(3, reloaded?.Version);
        Assert.Equal(2, _loads);
    }

    [Fact]
    public async Task FailedLoad_ClearsSnapshotAndReturnsNull_ThenRetries()
    {
        await _cache.GetAsync(1, LoadVersion(1), CancellationToken.None);

        var failed = await _cache.GetAsync(2, _ => throw new InvalidOperationException("boom"), CancellationToken.None);
        // the old snapshot is gone: even its own version must load again
        var retried = await _cache.GetAsync(1, LoadVersion(1), CancellationToken.None);

        Assert.Null(failed);
        Assert.Equal(1, retried?.Version);
        Assert.Equal(2, _loads);
    }

    [Fact]
    public async Task ConcurrentCallers_LoadOnce()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<RbacPolicySnapshot> SlowLoad(CancellationToken ct)
        {
            Interlocked.Increment(ref _loads);
            await gate.Task;
            return RbacPolicySnapshot.Create(1, [], []);
        }

        var callers = Enumerable.Range(0, 10)
            .Select(_ => Task.Run(() => _cache.GetAsync(1, SlowLoad, CancellationToken.None)))
            .ToArray();
        await Task.Delay(50);
        gate.SetResult();
        var snapshots = await Task.WhenAll(callers);

        Assert.Equal(1, _loads);
        Assert.All(snapshots, snapshot => Assert.Same(snapshots[0], snapshot));
    }

    private Func<CancellationToken, Task<RbacPolicySnapshot>> LoadVersion(long version) => _ =>
    {
        Interlocked.Increment(ref _loads);
        return Task.FromResult(RbacPolicySnapshot.Create(version, [], []));
    };
}
