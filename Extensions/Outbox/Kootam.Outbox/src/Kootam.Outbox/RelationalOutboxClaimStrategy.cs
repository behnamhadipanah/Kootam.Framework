using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kootam.Outbox;

/// <summary>
/// Claims due rows in one statement.
/// Postgres uses <c>FOR UPDATE SKIP LOCKED</c>, SQL Server uses <c>UPDLOCK, READPAST</c>, and other providers use one <c>UPDATE ... RETURNING</c>.
/// </summary>
public sealed class RelationalOutboxClaimStrategy : IOutboxClaimStrategy
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> ClaimAsync(
        DbContext db,
        string owner,
        DateTime utcNow,
        DateTime lockUntilUtc,
        int batchSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);

        var entity = db.Model.FindEntityType(typeof(OutboxMessage))
            ?? throw new InvalidOperationException("OutboxMessage is not mapped. Call modelBuilder.ApplyOutbox().");
        var provider = db.Database.ProviderName ?? string.Empty;
        var sql = BuildSql(entity, provider);
        var raw = db.GetService<IRawSqlCommandBuilder>()
            .Build(sql, new object[] { owner, utcNow, lockUntilUtc, batchSize });
        var parameterObject = new RelationalCommandParameterObject(
            db.GetService<IRelationalConnection>(),
            raw.ParameterValues,
            readerColumns: null,
            context: db,
            logger: db.GetService<IRelationalCommandDiagnosticsLogger>());

        var ids = new List<Guid>(Math.Max(1, batchSize));
        await using var reader = await raw.RelationalCommand.ExecuteReaderAsync(parameterObject, cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            ids.Add(ReadGuid(reader.DbDataReader.GetValue(0)));

        return ids;
    }

    private static string BuildSql(IEntityType entity, string provider)
    {
        var table = Table(entity, provider);
        var id = Column(entity, nameof(OutboxMessage.Id), provider);
        var processed = Column(entity, nameof(OutboxMessage.ProcessedAtUtc), provider);
        var error = Column(entity, nameof(OutboxMessage.Error), provider);
        var next = Column(entity, nameof(OutboxMessage.NextAttemptAtUtc), provider);
        var lockedUntil = Column(entity, nameof(OutboxMessage.LockedUntilUtc), provider);
        var lockedBy = Column(entity, nameof(OutboxMessage.LockedBy), provider);
        var due = $$"""
            {{processed}} IS NULL
              AND {{error}} IS NULL
              AND {{next}} <= {1}
              AND ({{lockedUntil}} IS NULL OR {{lockedUntil}} < {1})
            """;

        if (provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
        {
            return $$"""
                -- kootam-outbox-claim
                UPDATE {{table}} AS target
                SET {{lockedBy}} = {0}, {{lockedUntil}} = {2}
                WHERE target.{{id}} IN (
                    SELECT {{id}} FROM {{table}}
                    WHERE {{due}}
                    ORDER BY {{next}}
                    LIMIT {3}
                    FOR UPDATE SKIP LOCKED
                )
                RETURNING {{id}}
                """;
        }

        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return $$"""
                -- kootam-outbox-claim
                ;WITH due AS (
                    SELECT TOP ({3}) {{id}}
                    FROM {{table}} WITH (UPDLOCK, READPAST, ROWLOCK)
                    WHERE {{due}}
                    ORDER BY {{next}}
                )
                UPDATE target
                SET {{lockedBy}} = {0}, {{lockedUntil}} = {2}
                OUTPUT inserted.{{id}}
                FROM {{table}} AS target
                INNER JOIN due ON due.{{id}} = target.{{id}}
                """;
        }

        return $$"""
            -- kootam-outbox-claim
            UPDATE {{table}}
            SET {{lockedBy}} = {0}, {{lockedUntil}} = {2}
            WHERE {{id}} IN (
                SELECT {{id}} FROM {{table}}
                WHERE {{due}}
                ORDER BY {{next}}
                LIMIT {3}
            )
            RETURNING {{id}}
            """;
    }

    private static string Table(IEntityType entity, string provider)
    {
        var name = entity.GetTableName()
            ?? throw new InvalidOperationException("OutboxMessage has no table name.");
        var schema = entity.GetSchema();
        var table = Quote(name, provider);
        return string.IsNullOrEmpty(schema) ? table : Quote(schema, provider) + "." + table;
    }

    private static string Column(IEntityType entity, string property, string provider)
    {
        var store = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        var column = entity.FindProperty(property)?.GetColumnName(store) ?? property;
        return Quote(column, provider);
    }

    private static string Quote(string identifier, string provider)
    {
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
            return "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";

        return "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private static Guid ReadGuid(object value)
        => value switch
        {
            Guid guid => guid,
            string text => Guid.Parse(text),
            byte[] bytes => new Guid(bytes),
            _ => Guid.Parse(Convert.ToString(value, CultureInfo.InvariantCulture)!)
        };
}
