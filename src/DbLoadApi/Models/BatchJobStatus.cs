namespace DbLoadApi.Models;

public class BatchJobStatus
{
    public Guid Id { get; set; }
    public string Target { get; set; } = "default";
    public JobState State { get; set; } = JobState.Queued;
    public DateTimeOffset SubmittedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int Total { get; set; }
    public int Inserted { get; set; }
    public string? Error { get; set; }
}