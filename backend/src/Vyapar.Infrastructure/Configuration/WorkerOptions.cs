namespace Vyapar.Infrastructure.Configuration;

/// <summary>Outbox processing, bound from <c>Worker:Outbox</c> (environment: <c>Worker__Outbox__MaxAttempts=10</c>).</summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Worker:Outbox";

    public int BatchSize { get; set; } = 50;

    /// <summary>Parallel dispatch loops per worker process. Claims use SKIP LOCKED, so loops never share a message.</summary>
    public int Concurrency { get; set; } = 2;

    /// <summary>Fallback polling interval; a Redis signal wakes the worker sooner when it is available.</summary>
    public int PollIntervalSeconds { get; set; } = 10;

    /// <summary>How long a claimed message stays reserved for its worker; after that it is claimed again.</summary>
    public int LeaseSeconds { get; set; } = 300;

    public int MaxAttempts { get; set; } = 8;

    /// <summary>Retry delay = base × 2^(attempt − 1), capped at <see cref="RetryMaxDelaySeconds"/>.</summary>
    public int RetryBaseDelaySeconds { get; set; } = 30;

    public int RetryMaxDelaySeconds { get; set; } = 3600;
}

/// <summary>A worker process's identity in claims, job runs and heartbeats: host, process and a random suffix.</summary>
public sealed class WorkerIdentity
{
    public string WorkerId { get; } = $"{Environment.MachineName}-{Environment.ProcessId}-{Guid.NewGuid().ToString("N")[..6]}";
}

/// <summary>E-mail delivery, bound from <c>Email</c>. Credentials come from the environment (<c>Email__Smtp__Password</c>), never from files.</summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary><c>Log</c> (development: write to the log only) or <c>Smtp</c>.</summary>
    public string Provider { get; set; } = "Log";

    public string FromAddress { get; set; } = "no-reply@vyapar.local";
    public string FromName { get; set; } = "Vyapar";
    public int MaxAttempts { get; set; } = 5;
    public SmtpSettings Smtp { get; set; } = new();

    public sealed class SmtpSettings
    {
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 587;
        public bool UseSsl { get; set; } = true;
        public string? UserName { get; set; }
        public string? Password { get; set; }
    }
}

/// <summary>
/// Scheduled jobs, bound from <c>Worker:Schedule</c>. Each job runs daily at a local time (<c>DailyAt</c>, in
/// <see cref="TimeZone"/>) or every <c>IntervalMinutes</c>; one run per period across all worker instances.
/// </summary>
public sealed class ScheduleOptions
{
    public const string SectionName = "Worker:Schedule";

    public bool Enabled { get; set; } = true;

    /// <summary>IANA or Windows id of the zone <c>DailyAt</c> times are read in.</summary>
    public string TimeZone { get; set; } = "Asia/Kolkata";

    /// <summary>How often the scheduler checks whether a job is due.</summary>
    public int CheckIntervalSeconds { get; set; } = 60;

    /// <summary>A run still marked running after this long is treated as crashed and may be claimed again.</summary>
    public int StaleRunMinutes { get; set; } = 60;

    public int MaxAttempts { get; set; } = 3;

    /// <summary>Heartbeat interval; the API reports the worker unhealthy when no heartbeat is newer than three intervals.</summary>
    public int HeartbeatSeconds { get; set; } = 30;

    public Dictionary<string, ScheduledJobSettings> Jobs { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public TimeZoneInfo Zone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}

public sealed class ScheduledJobSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary>Local time of day, <c>HH:mm</c>. Ignored when <see cref="IntervalMinutes"/> is set.</summary>
    public string? DailyAt { get; set; }

    public int? IntervalMinutes { get; set; }
}

/// <summary>Retention of operational data, bound from <c>Worker:Retention</c> (days).</summary>
public sealed class RetentionOptions
{
    public const string SectionName = "Worker:Retention";

    public int ProcessedOutboxDays { get; set; } = 30;
    public int DeadLetterOutboxDays { get; set; } = 90;
    public int ReadNotificationDays { get; set; } = 90;
    public int UnreadNotificationDays { get; set; } = 180;
    public int EmailDays { get; set; } = 90;
    public int JobRunDays { get; set; } = 60;
    public int AuthTokenDays { get; set; } = 30;
    public int ReportExportDays { get; set; } = 7;
    public int TempFileHours { get; set; } = 24;
}

/// <summary>Reminder rules, bound from <c>Worker:Reminders</c>.</summary>
public sealed class ReminderOptions
{
    public const string SectionName = "Worker:Reminders";

    /// <summary>Invoices due within this many days get a "due soon" reminder.</summary>
    public int DueSoonDays { get; set; } = 3;

    /// <summary>Overdue invoices are reminded again every this many days.</summary>
    public int RepeatEveryDays { get; set; } = 7;
}
