using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;
using Testcontainers.PostgreSql;
using TUnit.Core.Interfaces;

namespace ParadeDB.EntityFrameworkCore.Tests.Persistence;

public sealed class DbFixture : IAsyncInitializer, IAsyncDisposable
{
    private PostgreSqlContainer? _container;
    private readonly string _schemaName = $"paradedb_tests_{Guid.NewGuid():N}";
    private bool _schemaCreated;
    private string _connectionString = null!;

    private DbContextOptions<TestDbContext> _options = null!;

    public string SchemaName => _schemaName;

    public async Task InitializeAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable("PARADEDB_TEST_DSN");
        if (string.IsNullOrEmpty(connectionString))
        {
            _container = new PostgreSqlBuilder("postgres:18")
                .WithImage(
                    Environment.GetEnvironmentVariable("PARADEDB_IMAGE")
                        ?? $"paradedb/paradedb:{Environment.GetEnvironmentVariable("PARADEDB_VERSION") ?? "0.28.1"}-pg{Environment.GetEnvironmentVariable("PARADEDB_POSTGRES_VERSION") ?? "18"}"
                )
                .WithDatabase("pg_search_test")
                .WithUsername("test")
                .WithPassword("Pass!w0rd1")
                .Build();

            await _container.StartAsync();
            connectionString = _container.GetConnectionString();
        }

        _connectionString = connectionString;
        _options = new DbContextOptionsBuilder<TestDbContext>()
            .UseNpgsql(connectionString, o => o.UseParadeDb())
            .Options;

        await using var context = new TestDbContext(_options);
        // The schema identifier is generated from a GUID, never supplied by the caller.
        var createSchemaSql = $"CREATE SCHEMA \"{_schemaName}\"";
        await context.Database.ExecuteSqlRawAsync(createSchemaSql);
        _schemaCreated = true;
        var connectionBuilder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            SearchPath = $"{_schemaName}, public",
        };
        _options = new DbContextOptionsBuilder<TestDbContext>()
            .UseNpgsql(connectionBuilder.ConnectionString, o => o.UseParadeDb())
            .Options;

        await using var isolatedContext = new TestDbContext(_options);
        await isolatedContext.Database.ExecuteSqlAsync(
            $"CALL pdb.create_paradedb_test_table(schema_name => {_schemaName}, table_name => 'mock_items')"
        );

        await isolatedContext.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE "MockItems" AS
            SELECT
              id AS "Id",
              description AS "Description",
              rating AS "Rating",
              category AS "Category",
              in_stock AS "InStock",
              metadata AS "Metadata",
              created_at AS "CreatedAt",
              last_updated_date AS "LastUpdatedDate",
              latest_available_time AS "LatestAvailableTime",
              weight_range AS "WeightRange",
              embedding AS "Embedding"
            FROM mock_items;
            """
        );

        await isolatedContext.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS search_idx ON "MockItems"
            USING paradedb (
              "Id",
              "Description",
              ("Description"::pdb.simple('alias=description_simple')),
              "Category",
              "Rating",
              "InStock",
              "CreatedAt",
              ("Metadata"::pdb.unicode_words('columnar=true')),
              (lower("Description")::pdb.literal('alias=literal_description')),
              "WeightRange",
              "Embedding" pdb.vector_cosine_ops
            );
            """
        );
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_schemaCreated)
            {
                await using var context = new TestDbContext(_options);
                var dropSchemaSql = $"DROP SCHEMA \"{_schemaName}\" CASCADE";
                await context.Database.ExecuteSqlRawAsync(dropSchemaSql);
                _schemaCreated = false;
            }
        }
        finally
        {
            if (_container is not null)
            {
                await _container.DisposeAsync();
            }
        }
    }

    // The data source connection string omits the password after the fixture connects.
    public string GetIsolatedDatabaseConnectionString(string database)
    {
        var builder = new NpgsqlConnectionStringBuilder(_connectionString)
        {
            Database = database,
            SearchPath = null,
            Pooling = false,
        };
        return builder.ConnectionString;
    }

    public TestDbContext CreateContext() => new(_options);

    public TestDbContext CreateContext(IInterceptor interceptor) =>
        new(
            new DbContextOptionsBuilder<TestDbContext>(_options)
                .AddInterceptors(interceptor)
                .Options
        );
}
