using System.Data;
using System.Data.Common;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TecNM.Api.Core.Security;

namespace TecNM.Api.Data;

public sealed class AuditSessionInterceptor(
    ICurrentUser currentUser,
    IHttpContextAccessor? httpContextAccessor = null) : DbTransactionInterceptor
{
    private const string SetAuditContextSql = """
        SELECT
            set_config('app.current_user_id', @uid, true),
            set_config('app.current_username', @uname, true),
            set_config('app.current_user_email', @uemail, true),
            set_config('app.request_id', @reqId, true);
        """;

    public override DbTransaction TransactionStarted(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result)
    {
        ApplyContext(connection, result);
        return base.TransactionStarted(connection, eventData, result);
    }

    public override async ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        await ApplyContextAsync(connection, result, cancellationToken);
        return await base.TransactionStartedAsync(connection, eventData, result, cancellationToken);
    }

    private void ApplyContext(DbConnection connection, DbTransaction transaction)
    {
        using var command = CreateCommand(connection, transaction);
        command.ExecuteNonQuery();
    }

    private async Task ApplyContextAsync(DbConnection connection, DbTransaction transaction, CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand CreateCommand(DbConnection connection, DbTransaction transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = SetAuditContextSql;

        var httpContext = httpContextAccessor?.HttpContext;
        var requestId = httpContext?.Request.Headers["X-Correlation-Id"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(requestId))
        {
            requestId = httpContext?.TraceIdentifier;
        }

        if (requestId is { Length: > 64 })
        {
            requestId = requestId[..64];
        }

        AddParam(command, "@uid", currentUser.Id?.ToString(CultureInfo.InvariantCulture) ?? string.Empty);
        AddParam(command, "@uname", currentUser.Username ?? string.Empty);
        AddParam(command, "@uemail", currentUser.Email ?? string.Empty);
        AddParam(command, "@reqId", requestId ?? string.Empty);
        return command;
    }

    private static void AddParam(DbCommand command, string name, string value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = DbType.String;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
