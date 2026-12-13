namespace FEDept.BackendCourse.GroupA1.Api.Template.Application.Repositories;

public interface IUnitOfWork
{
    Task<ITransaction> BeginTransactionAsync(CancellationToken ct);

    // throws UniqueConstraintViolationException when an insert or update hits a unique index
    Task SaveChangesAsync(CancellationToken ct);

    // forgets every pending change and loaded entity
    void DiscardChanges();
}
