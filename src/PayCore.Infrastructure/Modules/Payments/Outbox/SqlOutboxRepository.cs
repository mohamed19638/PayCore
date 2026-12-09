using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using PayCore.Application.Modules.Payments.Outbox;
using PayCore.Infrastructure.Data;

namespace PayCore.Infrastructure.Modules.Payments.Outbox;

public sealed class SqlOutboxRepository : IOutboxRepository
{
    private const int MaximumBatchSize = 100;
    private const int MaximumErrorLength = 2000;

    private const string ClaimBatchSql = """
        WITH candidates AS (
            SELECT "Id", "CreatedAtUtc"
            FROM outbox_messages
            WHERE "PublishedAtUtc" IS NULL
              AND ("LockedUntilUtc" IS NULL OR "LockedUntilUtc" <= @now)
            ORDER BY "CreatedAtUtc", "Id"
            LIMIT @batchSize
            FOR UPDATE SKIP LOCKED
        ), claimed AS (
            UPDATE outbox_messages AS message
            SET "LockToken" = gen_random_uuid(),
                "LockedUntilUtc" = @lockedUntilUtc
            FROM candidates
            WHERE message."Id" = candidates."Id"
              AND message."PublishedAtUtc" IS NULL
              AND (message."LockedUntilUtc" IS NULL OR message."LockedUntilUtc" <= @now)
            RETURNING message."Id", message."EventType", message."RoutingKey",
                      message."PayloadJson", message."LockToken", candidates."CreatedAtUtc"
        )
        SELECT claimed."Id", claimed."EventType", claimed."RoutingKey",
               claimed."PayloadJson", claimed."LockToken"
        FROM claimed
        ORDER BY claimed."CreatedAtUtc", claimed."Id";
        """;

    private const string MarkPublishedSql = """
        UPDATE outbox_messages
        SET "PublishedAtUtc" = @publishedAtUtc,
            "LockToken" = NULL,
            "LockedUntilUtc" = NULL,
            "LastError" = NULL
        WHERE "Id" = @messageId
          AND "LockToken" = @lockToken
          AND "PublishedAtUtc" IS NULL;
        """;

    private const string RecordFailureSql = """
        UPDATE outbox_messages
        SET "LockToken" = NULL,
            "LockedUntilUtc" = NULL,
            "AttemptCount" = "AttemptCount" + 1,
            "LastError" = @error
        WHERE "Id" = @messageId
          AND "LockToken" = @lockToken
          AND "PublishedAtUtc" IS NULL;
        """;

    private readonly AppDbContext _dbContext;

    public SqlOutboxRepository(AppDbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        _dbContext = dbContext;
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        _ = command.Parameters.Add(parameter);
    }

    private async Task<bool> ExecuteConditionalUpdateAsync(
        string sql,
        Guid messageId,
        Guid lockToken,
        DateTimeOffset timestamp,
        CancellationToken cancellationToken)
    {
        DbConnection connection = _dbContext.Database.GetDbConnection();
        bool closeConnection = connection.State != ConnectionState.Open;

        if (closeConnection)
        {
            await _dbContext.Database.OpenConnectionAsync(cancellationToken);
        }

        try
        {
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = sql;
            AddParameter(command, "@messageId", messageId);
            AddParameter(command, "@lockToken", lockToken);
            AddParameter(command, "@publishedAtUtc", timestamp);

            int affectedRows = await command.ExecuteNonQueryAsync(cancellationToken);
            return affectedRows == 1;
        }
        finally
        {
            if (closeConnection)
            {
                await _dbContext.Database.CloseConnectionAsync();
            }
        }
    }

    public async Task<IReadOnlyList<OutboxBatchItem>> ClaimBatchAsync(
        int batchSize,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken)
    {
        if (batchSize is < 1 or > MaximumBatchSize)
        {
            throw new ArgumentOutOfRangeException(nameof(batchSize), $"Batch size must be between 1 and {MaximumBatchSize}.");
        }

        if (leaseDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration), "Lease duration must be positive.");
        }

        DateTimeOffset normalizedNow = now.ToUniversalTime();
        DateTimeOffset lockedUntilUtc = normalizedNow.Add(leaseDuration);
        DbConnection connection = _dbContext.Database.GetDbConnection();
        bool closeConnection = connection.State != ConnectionState.Open;

        if (closeConnection)
        {
            await _dbContext.Database.OpenConnectionAsync(cancellationToken);
        }

        try
        {
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = ClaimBatchSql;
            AddParameter(command, "@now", normalizedNow);
            AddParameter(command, "@batchSize", batchSize);
            AddParameter(command, "@lockedUntilUtc", lockedUntilUtc);

            await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
            List<OutboxBatchItem> items = [];

            while (await reader.ReadAsync(cancellationToken))
            {
                items.Add(new OutboxBatchItem(
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetGuid(4)));
            }

            return items;
        }
        finally
        {
            if (closeConnection)
            {
                await _dbContext.Database.CloseConnectionAsync();
            }
        }
    }

    public async Task<bool> MarkPublishedAsync(
        Guid messageId,
        Guid lockToken,
        DateTimeOffset publishedAtUtc,
        CancellationToken cancellationToken)
    {
        if (messageId == Guid.Empty)
        {
            throw new ArgumentException("Message ID cannot be empty.", nameof(messageId));
        }

        ArgumentOutOfRangeException.ThrowIfEqual(lockToken, Guid.Empty);

        return await ExecuteConditionalUpdateAsync(
            MarkPublishedSql,
            messageId,
            lockToken,
            publishedAtUtc.ToUniversalTime(),
            cancellationToken);
    }

    public async Task<bool> RecordFailureAsync(
        Guid messageId,
        Guid lockToken,
        string failureReason,
        CancellationToken cancellationToken)
    {
        if (messageId == Guid.Empty)
        {
            throw new ArgumentException("Message ID cannot be empty.", nameof(messageId));
        }

        ArgumentOutOfRangeException.ThrowIfEqual(lockToken, Guid.Empty);

        ArgumentException.ThrowIfNullOrWhiteSpace(failureReason);
        string normalizedError = failureReason.Trim();
        if (normalizedError.Length > MaximumErrorLength)
        {
            normalizedError = normalizedError[..MaximumErrorLength];
        }

        DbConnection connection = _dbContext.Database.GetDbConnection();
        bool closeConnection = connection.State != ConnectionState.Open;

        if (closeConnection)
        {
            await _dbContext.Database.OpenConnectionAsync(cancellationToken);
        }

        try
        {
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = RecordFailureSql;
            AddParameter(command, "@messageId", messageId);
            AddParameter(command, "@lockToken", lockToken);
            AddParameter(command, "@error", normalizedError);

            int affectedRows = await command.ExecuteNonQueryAsync(cancellationToken);
            return affectedRows == 1;
        }
        finally
        {
            if (closeConnection)
            {
                await _dbContext.Database.CloseConnectionAsync();
            }
        }
    }

}
