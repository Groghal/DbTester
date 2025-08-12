namespace DbLoadApi.Models;

public enum JobState
{
    Queued,
    Running,
    Succeeded,
    Failed,
    Canceled
}