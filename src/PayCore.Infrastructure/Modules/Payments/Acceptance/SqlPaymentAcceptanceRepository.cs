using Microsoft.EntityFrameworkCore;
using Npgsql;
using PayCore.Application.Interfaces.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Acceptance;
using PayCore.Domain.Modules.Payments.Execution;
using PayCore.Domain.Modules.Payments.Outbox;
using PayCore.Infrastructure.Data;

namespace PayCore.Infrastructure.Modules.Payments.Acceptance;

public sealed class SqlPaymentAcceptanceRepository : IPaymentAcceptanceRepository
{
    private const string IdempotencyUniqueConstraint =
        "IX_idempotency_records_MerchantId_OperationScope_KeyHash";

    private readonly AppDbContext _dbContext;

    public SqlPaymentAcceptanceRepository(AppDbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        _dbContext = dbContext;
    }

    public Task<IdempotencyRecord?> FindIdempotencyRecordAsync(
        Guid merchantId,
        IdempotencyOperationScope operationScope,
        byte[] keyHash,
        CancellationToken cancellationToken)
    {
        return _dbContext.IdempotencyRecords
            .AsNoTracking()
            .SingleOrDefaultAsync(
                record => record.MerchantId == merchantId
                    && record.OperationScope == operationScope
                    && record.KeyHash == keyHash,
                cancellationToken);
    }

    public async Task<PaymentInsertOutcome> InsertPaymentWithIdempotencyAsync(
        Payment payment,
        IdempotencyRecord idempotencyRecord,
        PaymentAttempt paymentAttempt,
        OutboxMessage outboxMessage,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(idempotencyRecord);
        ArgumentNullException.ThrowIfNull(paymentAttempt);
        ArgumentNullException.ThrowIfNull(outboxMessage);

        await using Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction =
            await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            _ = _dbContext.Payments.Add(payment);
            _ = _dbContext.IdempotencyRecords.Add(idempotencyRecord);
            _ = _dbContext.PaymentAttempts.Add(paymentAttempt);
            _ = _dbContext.OutboxMessages.Add(outboxMessage);
            _ = await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return PaymentInsertOutcome.Inserted;
        }
        catch (DbUpdateException exception) when (IsIdempotencyKeyConflict(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            _dbContext.ChangeTracker.Clear();
            return PaymentInsertOutcome.DuplicateKey;
        }
    }

    public Task<Payment?> FindPaymentAsync(
        Guid merchantId,
        Guid paymentId,
        CancellationToken cancellationToken)
    {
        return _dbContext.Payments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                payment => payment.MerchantId == merchantId && payment.Id == paymentId,
                cancellationToken);
    }

    public async Task<IReadOnlyList<Payment>> ListPaymentsCursorAsync(
        Guid merchantId,
        DateTimeOffset? beforeCreatedAtUtc,
        Guid? beforeId,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (beforeCreatedAtUtc.HasValue != beforeId.HasValue)
        {
            throw new ArgumentException("Both cursor values must be supplied together.");
        }

        IQueryable<Payment> query = _dbContext.Payments
            .AsNoTracking()
            .Where(payment => payment.MerchantId == merchantId);

        if (beforeCreatedAtUtc is not null && beforeId is not null)
        {
            DateTimeOffset cursorCreatedAtUtc = beforeCreatedAtUtc.Value;
            Guid cursorId = beforeId.Value;
            query = query.Where(payment => payment.CreatedAtUtc < cursorCreatedAtUtc
                || (payment.CreatedAtUtc == cursorCreatedAtUtc && payment.Id.CompareTo(cursorId) < 0));
        }

        return await query
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .ThenByDescending(payment => payment.Id)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    private static bool IsIdempotencyKeyConflict(DbUpdateException exception)
    {
        return exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: IdempotencyUniqueConstraint
        };
    }
}
