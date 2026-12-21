using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ParadeDB.EntityFrameworkCore.Extensions;
using ParadeDB.EntityFrameworkCore.Tests.Persistence;
using Shouldly;

namespace ParadeDB.EntityFrameworkCore.Tests;

public sealed class DiagnosticsTests : TestBase
{
    private static readonly DbContextOptions<TestDbContext> Options =
        new DbContextOptionsBuilder<TestDbContext>()
            .UseNpgsql("Host=localhost;Database=paradedb_tests", o => o.UseParadeDb())
            .Options;

    private static void AssertSql(IQueryable query, string expected) =>
        NormalizeSql(query.ToQueryString()).ShouldBe(NormalizeSql(expected));

    private static string NormalizeSql(string sql) =>
        Regex
            .Replace(
                Regex.Replace(sql.ReplaceLineEndings("\n").TrimEnd(), @"@p\d+", "@p"),
                @"-- p\d+=",
                "-- @p="
            )
            .Replace(" (Nullable = true)", "");

    [Test]
    public void VerifyIndex()
    {
        using var context = new TestDbContext(Options);

        var query = context.Database.VerifyIndex(
            "search_idx",
            new VerifyIndexOptions
            {
                HeapAllIndexed = true,
                SampleRate = 0.1,
                ReportProgress = true,
                Verbose = true,
                OnErrorStop = true,
                SegmentIds = [0, 2],
            }
        );

        var sql = """
            -- @p='search_idx'
            -- @p='True'
            -- @p='0.1'
            -- @p='True'
            -- @p='True'
            -- @p='True'
            -- @p={ '0', '2' } (DbType = Object)
            SELECT * FROM pdb.verify_index(@p, heapallindexed => @p, sample_rate => @p, report_progress => @p, on_error_stop => @p, verbose => @p, segment_ids => @p)
            """;

        AssertSql(query, sql);
    }

    [Test]
    public void VerifyIndex_WithNoOptions()
    {
        using var context = new TestDbContext(Options);

        var query = context.Database.VerifyIndex("search_idx");

        var sql = """
            -- @p='search_idx'
            SELECT * FROM pdb.verify_index(@p)
            """;

        AssertSql(query, sql);
    }

    [Test]
    public void VerifyAllIndexes()
    {
        using var context = new TestDbContext(Options);

        var query = context.Database.VerifyAllIndexes(
            new VerifyAllIndexesOptions
            {
                SchemaPattern = "public",
                IndexPattern = "search_%",
                HeapAllIndexed = true,
                SampleRate = 0.5,
                ReportProgress = true,
                OnErrorStop = true,
            }
        );

        var sql = """
            -- @p='public'
            -- @p='search_%'
            -- @p='True'
            -- @p='0.5'
            -- @p='True'
            -- @p='True'
            SELECT * FROM pdb.verify_all_indexes(schema_pattern => @p, index_pattern => @p, heapallindexed => @p, sample_rate => @p, report_progress => @p, on_error_stop => @p)
            """;

        AssertSql(query, sql);
    }

    [Test]
    public void VerifyAllIndexes_WithNoOptions()
    {
        using var context = new TestDbContext(Options);

        var query = context.Database.VerifyAllIndexes();

        AssertSql(query, "SELECT * FROM pdb.verify_all_indexes()");
    }

    [Test]
    public void IndexSegments()
    {
        using var context = new TestDbContext(Options);

        AssertSql(
            context.Database.IndexSegments("search_idx"),
            """
            -- @p='search_idx'
            SELECT * FROM pdb.index_segments(@p)
            """
        );
        AssertSql(context.Database.Indexes(), "SELECT * FROM pdb.indexes()");
    }

    [Test]
    public async Task IndexCreatedAt()
    {
        await using var context = DbFixture.CreateContext();
        var created = await context.Database.IndexCreatedAt("search_idx").SingleAsync();
        created.ShouldNotBeNull();
        created.Value.Kind.ShouldBe(DateTimeKind.Utc);
    }

    [Test]
    public async Task VerifyLiveIndex()
    {
        await using var context = DbFixture.CreateContext();
        var checks = await context.Database.VerifyIndex("search_idx").ToListAsync();
        checks.ShouldNotBeEmpty();
        checks.ShouldAllBe(row => row.Passed);
        var matches = await context
            .Database.VerifyAllIndexes(
                new VerifyAllIndexesOptions
                {
                    SchemaPattern = DbFixture.SchemaName,
                    IndexPattern = "search_idx",
                }
            )
            .ToListAsync();
        matches.ShouldNotBeEmpty();
        matches.ShouldAllBe(row =>
            row.Passed && row.IndexName == "search_idx" && row.SchemaName == DbFixture.SchemaName
        );
    }

    [Test]
    public async Task EstimateQuantizedIndex()
    {
        await using var context = DbFixture.CreateContext();
        await context.Database.OpenConnectionAsync();
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TEMP TABLE estimator_items (id integer PRIMARY KEY, embedding pdb.vector(64));
            INSERT INTO estimator_items
            SELECT i, (SELECT json_agg(sin(i * n))::text FROM generate_series(1,64) AS n)::pdb.vector
            FROM generate_series(1,1500) AS i;
            CREATE INDEX estimator_idx ON estimator_items USING paradedb (id, embedding pdb.vector_l2_ops)
            WITH (quantization='[1]');
            """
        );
        var samples = new[] { Enumerable.Repeat(1f, 64).ToArray() };
        var estimates = await context
            .Database.VectorEstimatorInfo("estimator_idx", "embedding", samples)
            .ToListAsync();
        var estimate = estimates.First();
        estimate.QuerySource.ShouldBe("provided");
        estimate.QueryCount.ShouldBe(1);
        estimate.SampleRows.ShouldBeGreaterThan(0);
        var info = (
            await context.Database.VectorInfo("estimator_idx", "embedding").ToListAsync()
        ).First();
        var config = await context
            .Database.VectorConfig("estimator_idx", "embedding")
            .SingleAsync();
        config.Quantized.ShouldBeTrue();
        info.VectorField.ShouldBe("embedding");
        info.Quantized.ShouldBe(config.Quantized);
        info.VectorRouter.ShouldNotBeNullOrEmpty();
        (info.VectorRouterLevels is { Length: > 0 }).ShouldBeTrue();
    }

    [Test]
    public void VectorDiagnostics()
    {
        using var context = new TestDbContext(Options);
        foreach (
            var (query, function) in new (IQueryable, string)[]
            {
                (context.Database.VectorInfo("search_idx", "embedding"), "vector_info"),
                (context.Database.VectorConfig("search_idx", "embedding"), "vector_config"),
                (
                    context.Database.VectorEstimatorInfo("search_idx", "embedding"),
                    "vector_estimator_info"
                ),
            }
        )
        {
            AssertSql(
                query,
                $"""
                -- @p='search_idx'
                -- @p='embedding'
                SELECT * FROM pdb.{function}(@p::regclass, @p::text)
                """
            );
        }
        AssertSql(
            context.Database.VectorEstimatorInfo(
                "search_idx",
                "embedding",
                [
                    [0.1f, 0.2f],
                ]
            ),
            """
            -- @p='search_idx'
            -- @p='embedding'
            -- @p='[0.1,0.2]'
            SELECT * FROM pdb.vector_estimator_info(@p::regclass, @p::text, ARRAY[@p::pdb.vector]::pdb.vector[])
            """
        );
    }
}
