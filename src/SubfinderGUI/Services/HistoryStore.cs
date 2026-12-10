using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using SubfinderGUI.Models;

namespace SubfinderGUI.Services;

/// <summary>
/// 历史任务的持久化。
/// </summary>
public interface IHistoryStore
{
    /// <summary>建表，重复调用安全。</summary>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>保存一次扫描，返回会话主键。</summary>
    Task<long> SaveAsync(ScanSession session, CancellationToken cancellationToken = default);

    /// <summary>列出最近的会话，不加载结果明细。</summary>
    Task<IReadOnlyList<ScanSession>> ListAsync(int limit = 100, CancellationToken cancellationToken = default);

    /// <summary>加载某个会话的结果明细。</summary>
    Task<IReadOnlyList<SubdomainResult>> LoadResultsAsync(long sessionId, CancellationToken cancellationToken = default);

    /// <summary>删除会话及其结果。</summary>
    Task DeleteAsync(long sessionId, CancellationToken cancellationToken = default);

    /// <summary>清空全部历史。</summary>
    Task ClearAsync(CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed class HistoryStore : IHistoryStore
{
    #region Fields

    private readonly string _connectionString;

    #endregion

    #region Construction

    public HistoryStore()
    {
        AppPaths.EnsureCreated();
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = AppPaths.DatabaseFile,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString();
    }

    #endregion

    #region Schema

    private const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS sessions (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            started_at TEXT NOT NULL,
            finished_at TEXT,
            targets TEXT NOT NULL,
            options TEXT NOT NULL,
            status INTEGER NOT NULL,
            result_count INTEGER NOT NULL
        );

        CREATE TABLE IF NOT EXISTS results (
            session_id INTEGER NOT NULL,
            host TEXT NOT NULL,
            input TEXT NOT NULL,
            sources TEXT NOT NULL,
            ip TEXT,
            discovered_at TEXT NOT NULL,
            is_alive INTEGER NOT NULL DEFAULT 0,
            status_code INTEGER,
            title TEXT,
            PRIMARY KEY (session_id, host)
        );

        CREATE INDEX IF NOT EXISTS ix_results_session ON results(session_id);
        """;

    #endregion

    #region Public Methods

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = SchemaSql;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<long> SaveAsync(ScanSession session, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (var insert = connection.CreateCommand())
        {
            insert.Transaction = (SqliteTransaction)transaction;
            insert.CommandText = """
                INSERT INTO sessions (started_at, finished_at, targets, options, status, result_count)
                VALUES ($started, $finished, $targets, $options, $status, $count);
                SELECT last_insert_rowid();
                """;
            insert.Parameters.AddWithValue("$started", session.StartedAt.ToString("O", CultureInfo.InvariantCulture));
            insert.Parameters.AddWithValue("$finished", session.FinishedAt?.ToString("O", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
            insert.Parameters.AddWithValue("$targets", JsonSerializer.Serialize(session.Targets));
            insert.Parameters.AddWithValue("$options", JsonSerializer.Serialize(session.Options));
            insert.Parameters.AddWithValue("$status", (int)session.Status);
            insert.Parameters.AddWithValue("$count", session.Results.Count);

            var id = Convert.ToInt64(await insert.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
            session.Id = id;

            await InsertResultsAsync(connection, (SqliteTransaction)transaction, id, session.Results, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return session.Id;
    }

    public async Task<IReadOnlyList<ScanSession>> ListAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, started_at, finished_at, targets, options, status, result_count
            FROM sessions ORDER BY id DESC LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);

        var sessions = new List<ScanSession>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            sessions.Add(new ScanSession
            {
                Id = reader.GetInt64(0),
                StartedAt = DateTimeOffset.Parse(reader.GetString(1), CultureInfo.InvariantCulture),
                FinishedAt = reader.IsDBNull(2) ? null : DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture),
                Targets = JsonSerializer.Deserialize<List<string>>(reader.GetString(3)) ?? [],
                Options = JsonSerializer.Deserialize<ScanOptions>(reader.GetString(4)) ?? new ScanOptions(),
                Status = (ScanStatus)reader.GetInt32(5),
                ResultCount = reader.GetInt32(6)
            });
        }

        return sessions;
    }

    public async Task<IReadOnlyList<SubdomainResult>> LoadResultsAsync(long sessionId, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT host, input, sources, ip, discovered_at, is_alive, status_code, title
            FROM results WHERE session_id = $id ORDER BY rowid;
            """;
        command.Parameters.AddWithValue("$id", sessionId);

        var results = new List<SubdomainResult>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var result = new SubdomainResult
            {
                Host = reader.GetString(0),
                InputDomain = reader.GetString(1),
                Sources = JsonSerializer.Deserialize<List<string>>(reader.GetString(2)) ?? [],
                Ip = reader.IsDBNull(3) ? null : reader.GetString(3),
                DiscoveredAt = DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture)
            };

            result.IsAlive = !reader.IsDBNull(5) && reader.GetInt32(5) != 0;
            result.StatusCode = reader.IsDBNull(6) ? null : reader.GetInt32(6);
            result.Title = reader.IsDBNull(7) ? null : reader.GetString(7);

            results.Add(result);
        }

        return results;
    }

    public async Task DeleteAsync(long sessionId, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var deleteResults = connection.CreateCommand();
        deleteResults.CommandText = "DELETE FROM results WHERE session_id = $id;";
        deleteResults.Parameters.AddWithValue("$id", sessionId);
        await deleteResults.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        await using var deleteSession = connection.CreateCommand();
        deleteSession.CommandText = "DELETE FROM sessions WHERE id = $id;";
        deleteSession.Parameters.AddWithValue("$id", sessionId);
        await deleteSession.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM results; DELETE FROM sessions;";
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    #endregion

    #region Helpers

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }

    private static async Task InsertResultsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long sessionId,
        IEnumerable<SubdomainResult> results,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT OR REPLACE INTO results (session_id, host, input, sources, ip, discovered_at, is_alive, status_code, title)
            VALUES ($session, $host, $input, $sources, $ip, $discovered, $alive, $status, $title);
            """;

        var sessionParameter = command.Parameters.Add("$session", SqliteType.Integer);
        var hostParameter = command.Parameters.Add("$host", SqliteType.Text);
        var inputParameter = command.Parameters.Add("$input", SqliteType.Text);
        var sourcesParameter = command.Parameters.Add("$sources", SqliteType.Text);
        var ipParameter = command.Parameters.Add("$ip", SqliteType.Text);
        var discoveredParameter = command.Parameters.Add("$discovered", SqliteType.Text);
        var aliveParameter = command.Parameters.Add("$alive", SqliteType.Integer);
        var statusParameter = command.Parameters.Add("$status", SqliteType.Integer);
        var titleParameter = command.Parameters.Add("$title", SqliteType.Text);

        sessionParameter.Value = sessionId;

        foreach (var result in results)
        {
            hostParameter.Value = result.Host;
            inputParameter.Value = result.InputDomain;
            sourcesParameter.Value = JsonSerializer.Serialize(result.Sources);
            ipParameter.Value = result.Ip ?? (object)DBNull.Value;
            discoveredParameter.Value = result.DiscoveredAt.ToString("O", CultureInfo.InvariantCulture);
            aliveParameter.Value = result.IsAlive ? 1 : 0;
            statusParameter.Value = result.StatusCode ?? (object)DBNull.Value;
            titleParameter.Value = result.Title ?? (object)DBNull.Value;

            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    #endregion
}
