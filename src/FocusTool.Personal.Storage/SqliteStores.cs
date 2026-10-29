using System.Globalization;
using Microsoft.Data.Sqlite;

namespace FocusTool.Personal.Storage;

internal static class SqlValues
{
    public const string DateFormat = "yyyy-MM-dd";

    public static object Nullable(DateTimeOffset? value) =>
        value.HasValue ? value.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) : DBNull.Value;

    public static object Nullable(string? value) => value ?? (object)DBNull.Value;

    public static object Nullable(Guid? value) => value?.ToString("N") ?? (object)DBNull.Value;

    public static DateTimeOffset? ReadInstant(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal)
            ? null
            : DateTimeOffset.Parse(reader.GetString(ordinal), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    public static string? ReadString(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    public static Guid? ReadGuid(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Guid.ParseExact(reader.GetString(ordinal), "N");
}

public sealed class SqliteTaskStore : ITaskStore
{
    private const string Columns =
        "SELECT id, date, title, notes, status, completed_at_utc, created_at_utc, estimate_minutes, due_date FROM task";

    private readonly PersonalDatabase _database;

    public SqliteTaskStore(PersonalDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public Task<IReadOnlyList<DailyTask>> ForDateAsync(DateOnly date, CancellationToken cancellationToken = default) =>
        ForRangeAsync(date, date, cancellationToken);

    public async Task<IReadOnlyList<DailyTask>> ForRangeAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = Columns + " WHERE date BETWEEN $from AND $to ORDER BY date, created_at_utc;";
        command.Parameters.AddWithValue("$from", from.ToString(SqlValues.DateFormat));
        command.Parameters.AddWithValue("$to", to.ToString(SqlValues.DateFormat));

        var tasks = new List<DailyTask>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            tasks.Add(Read(reader));
        }

        return tasks;
    }

    public async Task<DailyTask?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = Columns + " WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("N"));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Read(reader) : null;
    }

    public async Task SaveAsync(DailyTask task, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO task (id, date, title, notes, status, completed_at_utc, created_at_utc, estimate_minutes, due_date)
            VALUES ($id, $date, $title, $notes, $status, $completedAt, $createdAt, $estimate, $dueDate)
            ON CONFLICT (id) DO UPDATE SET
                date             = excluded.date,
                title            = excluded.title,
                notes            = excluded.notes,
                status           = excluded.status,
                completed_at_utc = excluded.completed_at_utc,
                estimate_minutes = excluded.estimate_minutes,
                due_date = excluded.due_date;
            """;

        command.Parameters.AddWithValue("$id", task.Id.ToString("N"));
        command.Parameters.AddWithValue("$date", task.Date.ToString(SqlValues.DateFormat));
        command.Parameters.AddWithValue("$title", task.Title);
        command.Parameters.AddWithValue("$notes", SqlValues.Nullable(task.Notes));
        command.Parameters.AddWithValue("$status", task.Status.ToString());
        command.Parameters.AddWithValue("$completedAt", SqlValues.Nullable(task.CompletedAtUtc));
        command.Parameters.AddWithValue("$createdAt", SqlValues.Nullable(task.CreatedAtUtc));
        command.Parameters.AddWithValue("$estimate", task.EstimateMinutes is { } m ? m : DBNull.Value);
        command.Parameters.AddWithValue("$dueDate",
            task.DueDate is { } due ? due.ToString(SqlValues.DateFormat, CultureInfo.InvariantCulture) : DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM task WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("N"));

        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
    }

    private static DailyTask Read(SqliteDataReader reader) => new(
        Guid.ParseExact(reader.GetString(0), "N"),
        DateOnly.ParseExact(reader.GetString(1), SqlValues.DateFormat, CultureInfo.InvariantCulture),
        reader.GetString(2),
        SqlValues.ReadString(reader, 3),
        Enum.Parse<DailyTaskStatus>(reader.GetString(4)),
        SqlValues.ReadInstant(reader, 5),
        SqlValues.ReadInstant(reader, 6),
        reader.IsDBNull(7) ? null : reader.GetInt32(7),
        reader.IsDBNull(8) ? null : DateOnly.ParseExact(reader.GetString(8), SqlValues.DateFormat, CultureInfo.InvariantCulture));
}

public sealed class SqlitePomodoroStore : IPomodoroStore
{
    private const string Columns =
        "SELECT id, started_at_utc, ended_at_utc, planned_minutes, phase, outcome, task_id FROM pomodoro_session";

    private readonly PersonalDatabase _database;

    public SqlitePomodoroStore(PersonalDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public async Task<IReadOnlyList<PomodoroSession>> ForRangeAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();

        // Sessions started while time was untrusted have no timestamp. They are
        // included rather than silently dropped, because a session that happened
        // is data even when it cannot be placed precisely.
        command.CommandText = Columns +
            " WHERE started_at_utc IS NULL OR (started_at_utc >= $from AND started_at_utc <= $to)" +
            " ORDER BY started_at_utc;";
        command.Parameters.AddWithValue("$from", fromUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$to", toUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));

        var sessions = new List<PomodoroSession>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            sessions.Add(Read(reader));
        }

        return sessions;
    }

    public async Task<PomodoroSession?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = Columns + " WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("N"));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Read(reader) : null;
    }

    public async Task SaveAsync(PomodoroSession session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO pomodoro_session (id, started_at_utc, ended_at_utc, planned_minutes, phase, outcome, task_id)
            VALUES ($id, $startedAt, $endedAt, $planned, $phase, $outcome, $taskId)
            ON CONFLICT (id) DO UPDATE SET
                ended_at_utc = excluded.ended_at_utc,
                outcome      = excluded.outcome;
            """;

        command.Parameters.AddWithValue("$id", session.Id.ToString("N"));
        command.Parameters.AddWithValue("$startedAt", SqlValues.Nullable(session.StartedAtUtc));
        command.Parameters.AddWithValue("$endedAt", SqlValues.Nullable(session.EndedAtUtc));
        command.Parameters.AddWithValue("$planned", session.PlannedMinutes);
        command.Parameters.AddWithValue("$phase", session.Phase.ToString());
        command.Parameters.AddWithValue("$outcome", session.Outcome.ToString());
        command.Parameters.AddWithValue("$taskId", SqlValues.Nullable(session.TaskId));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static PomodoroSession Read(SqliteDataReader reader) => new(
        Guid.ParseExact(reader.GetString(0), "N"),
        SqlValues.ReadInstant(reader, 1),
        reader.GetInt32(3),
        Enum.Parse<SessionPhase>(reader.GetString(4)),
        Enum.Parse<SessionOutcome>(reader.GetString(5)),
        SqlValues.ReadInstant(reader, 2),
        SqlValues.ReadGuid(reader, 6));
}

public sealed class SqliteCalendarStore : ICalendarStore
{
    private const string Columns =
        "SELECT id, title, starts_at, ends_at, all_day, notes FROM calendar_event";

    private readonly PersonalDatabase _database;

    public SqliteCalendarStore(PersonalDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public async Task<IReadOnlyList<CalendarEvent>> ForRangeAsync(
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();

        // Overlap rather than containment, so a multi-day event shows on every day
        // it covers instead of only the one it began on.
        command.CommandText = Columns + " WHERE starts_at <= $to AND ends_at >= $from ORDER BY starts_at;";
        command.Parameters.AddWithValue("$from", fromUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$to", toUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));

        var events = new List<CalendarEvent>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            events.Add(Read(reader));
        }

        return events;
    }

    public async Task<CalendarEvent?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = Columns + " WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("N"));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Read(reader) : null;
    }

    public async Task SaveAsync(CalendarEvent calendarEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(calendarEvent);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO calendar_event (id, title, starts_at, ends_at, all_day, notes)
            VALUES ($id, $title, $startsAt, $endsAt, $allDay, $notes)
            ON CONFLICT (id) DO UPDATE SET
                title     = excluded.title,
                starts_at = excluded.starts_at,
                ends_at   = excluded.ends_at,
                all_day   = excluded.all_day,
                notes     = excluded.notes;
            """;

        command.Parameters.AddWithValue("$id", calendarEvent.Id.ToString("N"));
        command.Parameters.AddWithValue("$title", calendarEvent.Title);
        command.Parameters.AddWithValue(
            "$startsAt", calendarEvent.StartsAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue(
            "$endsAt", calendarEvent.EndsAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$allDay", calendarEvent.AllDay ? 1 : 0);
        command.Parameters.AddWithValue("$notes", SqlValues.Nullable(calendarEvent.Notes));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM calendar_event WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("N"));

        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
    }

    private static CalendarEvent Read(SqliteDataReader reader) => new(
        Guid.ParseExact(reader.GetString(0), "N"),
        reader.GetString(1),
        SqlValues.ReadInstant(reader, 2)!.Value,
        SqlValues.ReadInstant(reader, 3)!.Value,
        reader.GetInt32(4) != 0,
        SqlValues.ReadString(reader, 5));
}
