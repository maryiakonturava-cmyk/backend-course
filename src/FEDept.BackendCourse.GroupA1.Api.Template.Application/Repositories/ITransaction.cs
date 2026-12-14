namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

// disposing without a commit rolls back
public interface ITransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct);

    Task RollbackAsync(CancellationToken ct);
}
