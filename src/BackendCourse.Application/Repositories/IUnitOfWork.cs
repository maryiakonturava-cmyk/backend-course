namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

public interface IAuthTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct);
}

public interface IUnitOfWork
{
    Task<IAuthTransaction> BeginTransactionAsync(CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
    Task CommitTransactionAsync(CancellationToken ct);
}
