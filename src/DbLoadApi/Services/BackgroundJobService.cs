using System.Collections.Concurrent;
using System.Threading.Channels;
using DbLoadApi.Models;
using Microsoft.Extensions.DependencyInjection;

namespace DbLoadApi.Services;

public class BackgroundJobService
{
    private readonly Channel<object> _channel = Channel.CreateUnbounded<object>();
    private readonly ConcurrentDictionary<Guid, BatchJobStatus> _statuses = new();
    private readonly IServiceScopeFactory _scopeFactory;

    public BackgroundJobService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
        _ = Task.Run(ProcessAsync);
    }

    public BatchJobStatus Enqueue(BatchJobRequest request)
    {
        var id = Guid.NewGuid();
        var status = new BatchJobStatus
        {
            Id = id,
            Target = string.IsNullOrWhiteSpace(request.Target) ? "default" : request.Target!,
            State = JobState.Queued,
            SubmittedAt = DateTimeOffset.UtcNow,
            Total = request.Count,
            Inserted = 0
        };
        _statuses[id] = status;
        _channel.Writer.TryWrite((id, request));
        return status;
    }

    public BatchJobStatus Enqueue(SeedJobRequest request)
    {
        var id = Guid.NewGuid();
        var status = new BatchJobStatus
        {
            Id = id,
            Target = string.IsNullOrWhiteSpace(request.Target) ? "default" : request.Target!,
            State = JobState.Queued,
            SubmittedAt = DateTimeOffset.UtcNow,
            Total = request.ProductCount
        };
        _statuses[id] = status;
        _channel.Writer.TryWrite((id, request));
        return status;
    }

    public bool TryGetStatus(Guid id, out BatchJobStatus status)
    {
        return _statuses.TryGetValue(id, out status!);
    }

    public IEnumerable<BatchJobStatus> GetAllStatuses()
    {
        return _statuses.Values.OrderByDescending(s => s.SubmittedAt).ToArray();
    }

    private async Task ProcessAsync()
    {
        await foreach (var item in _channel.Reader.ReadAllAsync())
            switch (item)
            {
                case ValueTuple<Guid, BatchJobRequest> br:
                {
                    var (id, req) = br;
                    if (!_statuses.TryGetValue(id, out var status)) continue;
                    status.State = JobState.Running;
                    status.StartedAt = DateTimeOffset.UtcNow;
                    try
                    {
                        var remaining = req.Count;
                        var split = req.SplitSize <= 0 ? 1000 : req.SplitSize;
                        while (remaining > 0)
                        {
                            var take = Math.Min(split, remaining);
                            using var scope = _scopeFactory.CreateScope();
                            var loader = scope.ServiceProvider.GetRequiredService<LoadService>();
                            var inserted = await loader.InsertProductsBatchAsync(
                                req.Target,
                                take,
                                req.PayloadKb,
                                req.BatchSize <= 0 ? 100 : req.BatchSize,
                                req.SaveEveryN <= 0 ? 100 : req.SaveEveryN,
                                CancellationToken.None);
                            status.Inserted += inserted;
                            remaining -= take;
                        }

                        status.State = JobState.Succeeded;
                        status.CompletedAt = DateTimeOffset.UtcNow;
                    }
                    catch (Exception ex)
                    {
                        status.State = JobState.Failed;
                        status.Error = ex.Message;
                        status.CompletedAt = DateTimeOffset.UtcNow;
                    }

                    break;
                }
                case ValueTuple<Guid, SeedJobRequest> sr:
                {
                    var (id, req) = sr;
                    if (!_statuses.TryGetValue(id, out var status)) continue;
                    status.State = JobState.Running;
                    status.StartedAt = DateTimeOffset.UtcNow;
                    try
                    {
                        using var scope = _scopeFactory.CreateScope();
                        var loader = scope.ServiceProvider.GetRequiredService<LoadService>();
                        var result = await loader.SeedAsync(req.Target, req.ProductCount, req.CustomerCount,
                            req.PayloadKb, req.RandomSeed, req.OrdersPerCustomer, req.LinesPerOrder,
                            CancellationToken.None);
                        status.Inserted = result.products;
                        status.State = JobState.Succeeded;
                        status.CompletedAt = DateTimeOffset.UtcNow;
                    }
                    catch (Exception ex)
                    {
                        status.State = JobState.Failed;
                        status.Error = ex.Message;
                        status.CompletedAt = DateTimeOffset.UtcNow;
                    }

                    break;
                }
            }
    }
}