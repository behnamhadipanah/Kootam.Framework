using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data;
using System.Data.Common;
using Kootam.Framework.Utilities.Extensions;
namespace Kootam.Framework.Infrastructure.Interceptors;

public class SetPersianYeKeInterceptor : DbCommandInterceptor
{
    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        command.ApplyCorrectYeKe();
        return base.NonQueryExecuting(command, eventData, result);
    }
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        command.ApplyCorrectYeKe();
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }
    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        command.ApplyCorrectYeKe();
        return base.ReaderExecuting(command, eventData, result);
    }
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        command.ApplyCorrectYeKe();
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        command.ApplyCorrectYeKe();
        return base.ScalarExecuting(command, eventData, result);
    }
    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        command.ApplyCorrectYeKe();
        return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }
}

/// <summary>
/// Replaces the Arabic Ye and Ke characters with their Persian forms in the
/// text and the string parameters of a command, before it is executed.
/// </summary>
internal static class DbCommandYeKeExtensions
{
    public static void ApplyCorrectYeKe(this DbCommand command)
    {
        command.CommandText = FixYeKe(command.CommandText);

        foreach (DbParameter parameter in command.Parameters)
        {
            if (parameter.Value is string value && IsStringParameter(parameter.DbType))
            {
                parameter.Value = FixYeKe(value);
            }
        }
    }

    private static bool IsStringParameter(DbType type) =>
        type is DbType.String or DbType.StringFixedLength or DbType.AnsiString or DbType.AnsiStringFixedLength;

    private static string FixYeKe(string text) =>
        string.IsNullOrEmpty(text)
            ? text
            : text.Replace(StringExtensions.ArabicYeChar, StringExtensions.PersianYeChar)
                  .Replace(StringExtensions.ArabicKeChar, StringExtensions.PersianKeChar);
}
