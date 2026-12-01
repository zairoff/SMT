using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Data;
using System.Text.Json;
using System.Threading.Tasks;

namespace SMT.Agents.DataAssistant.Sql
{
    public interface IReadOnlySqlRunner
    {
        /// <summary>Runs a query that already passed <see cref="SqlQueryGuard"/>; returns the result as JSON.</summary>
        Task<string> RunAsync(string sql);
    }

    /// <summary>
    /// Runs assistant queries over a dedicated read-only login (never the app's own connection),
    /// with READ UNCOMMITTED so a report query can never block the production lines' writes,
    /// a short timeout and a row cap.
    /// </summary>
    public class ReadOnlySqlRunner : IReadOnlySqlRunner
    {
        public const int MaxRows = 200;
        private const int TimeoutSeconds = 15;
        private const int MaxCellLength = 300;

        private readonly string _connectionString;

        public ReadOnlySqlRunner(string connectionString)
        {
            _connectionString = connectionString;
        }

        public async Task<string> RunAsync(string sql)
        {
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            using (var isolation = connection.CreateCommand())
            {
                isolation.CommandText = "SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED; SET LOCK_TIMEOUT 5000;";
                await isolation.ExecuteNonQueryAsync();
            }

            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = TimeoutSeconds;

            using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleResult);
            var columns = new List<string>();
            for (var i = 0; i < reader.FieldCount; i++)
                columns.Add(reader.GetName(i));

            var rows = new List<object[]>();
            var truncated = false;
            while (await reader.ReadAsync())
            {
                if (rows.Count == MaxRows)
                {
                    truncated = true;
                    break;
                }
                var row = new object[reader.FieldCount];
                for (var i = 0; i < reader.FieldCount; i++)
                    row[i] = Cell(reader.IsDBNull(i) ? null : reader.GetValue(i));
                rows.Add(row);
            }

            return JsonSerializer.Serialize(new
            {
                columns,
                rows,
                rowCount = rows.Count,
                truncated,
                note = truncated ? $"Only the first {MaxRows} rows are shown; aggregate (GROUP BY/COUNT/SUM) or filter instead of listing raw rows." : null,
            });
        }

        private static object Cell(object value)
        {
            switch (value)
            {
                case null: return null;
                case DateTime d: return d.ToString(d.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm");
                case string s: return s.Length <= MaxCellLength ? s : s.Substring(0, MaxCellLength) + "...";
                case byte[] _: return "(binary)";
                case bool _:
                case byte _:
                case short _:
                case int _:
                case long _:
                case decimal _:
                case double _:
                case float _:
                    return value;
                default: return value.ToString();
            }
        }
    }
}
