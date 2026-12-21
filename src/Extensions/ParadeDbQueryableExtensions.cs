using System.Data;
using Microsoft.EntityFrameworkCore;

namespace ParadeDB.EntityFrameworkCore.Extensions;

public static class ParadeDbQueryableExtensions
{
    /// <summary>Return the PostgreSQL plan without executing the query.</summary>
    public static async Task<string> ExplainAsync(
        this IQueryable query,
        CancellationToken cancellationToken = default
    )
    {
        await using var command = query.CreateDbCommand();
        command.CommandText = "EXPLAIN (COSTS OFF) " + command.CommandText;
        var connection = command.Connection!;
        var shouldOpen = connection.State == ConnectionState.Closed;
        if (shouldOpen)
            await connection.OpenAsync(cancellationToken);
        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var lines = new List<string>();
            while (await reader.ReadAsync(cancellationToken))
                lines.Add(reader.GetString(0));
            return string.Join('\n', lines);
        }
        finally
        {
            if (shouldOpen)
                await connection.CloseAsync();
        }
    }
}
