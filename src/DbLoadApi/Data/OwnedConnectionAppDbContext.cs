using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace DbLoadApi.Data;

public class OwnedConnectionAppDbContext : AppDbContext
{
    private readonly DbConnection _connection;
    private readonly bool _ownsConnection;

    public OwnedConnectionAppDbContext(DbContextOptions<AppDbContext> options, DbConnection connection,
        bool ownsConnection)
        : base(options)
    {
        _connection = connection;
        _ownsConnection = ownsConnection;
    }

    public override void Dispose()
    {
        base.Dispose();
        if (_ownsConnection)
            try
            {
                _connection.Dispose();
            }
            catch
            {
            }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (_ownsConnection)
            try
            {
                await _connection.DisposeAsync();
            }
            catch
            {
            }
    }
}