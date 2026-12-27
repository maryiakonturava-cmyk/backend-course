namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

// disposing without a commit rolls back
// Отдельного RollbackAsync нет: dispose без commit уже откатывает транзакцию, а единственный вызов отката стоял
// прямо перед DisposeAsync и ничего не добавлял.
public interface ITransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct);
}
