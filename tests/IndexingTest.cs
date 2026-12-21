using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;
using ParadeDB.EntityFrameworkCore.Tests.Persistence;
using Shouldly;

namespace ParadeDB.EntityFrameworkCore.Tests;

public sealed class IndexingTest : TestBase
{
    private sealed class ExistingTableContext(DbContextOptions<ExistingTableContext> options)
        : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var entity = modelBuilder.Entity<IndexingItem>();
            entity.ToTable("direct_items", "pg_temp", t => t.ExcludeFromMigrations());
            entity.Property(e => e.Id).HasColumnName("item_id");
            entity.Property(e => e.Description).HasColumnName("body");
            entity
                .Property(e => e.EmbeddingCosine)
                .HasColumnName("embedding")
                .HasColumnType("pdb.vector(3)");
        }
    }

    [Test]
    public async Task CreateIndexOnExistingTable()
    {
        await using var connection = DbFixture.CreateContext();
        var options = new DbContextOptionsBuilder<ExistingTableContext>()
            .UseNpgsql(connection.Database.GetDbConnection(), o => o.UseParadeDb())
            .Options;
        await using var context = new ExistingTableContext(options);
        await context.Database.OpenConnectionAsync();
        await context.Database.ExecuteSqlRawAsync(
            "CREATE TEMP TABLE direct_items (item_id integer PRIMARY KEY, body text, embedding pdb.vector(3))"
        );
        await using var transaction = await context.Database.BeginTransactionAsync();
        await context.Database.ExecuteSqlRawAsync(
            "INSERT INTO direct_items (item_id, body) VALUES (1, 'running shoes'), (2, 'hat')"
        );
        await context.Database.CreateParadeDbIndexAsync<IndexingItem>(
            "direct_idx",
            e => e.Id,
            index =>
                index
                    .HasField(e => e.Description, Tokenizer.Simple())
                    .HasField(e => e.EmbeddingCosine, VectorMetric.Cosine)
                    .HasFilter("item_id > 0")
        );

        var definition = await context
            .Database.SqlQuery<string>(
                $"""SELECT pg_get_indexdef('pg_temp.direct_idx'::regclass) AS "Value" """
            )
            .SingleAsync();
        definition.ShouldContain("USING paradedb (item_id");
        definition.ShouldContain("body");
        definition.ShouldContain("pdb.simple");
        definition.ShouldContain("embedding pdb.vector_cosine_ops");
        definition.ShouldContain("WHERE");
        var match = await context
            .Set<IndexingItem>()
            .Where(item => item.Id > 0 && EF.Functions.MatchAny(item.Description, "shoes"))
            .Select(item => item.Id)
            .SingleAsync();
        match.ShouldBe(1);
        context.Model.FindEntityType(typeof(IndexingItem))!.GetIndexes().ShouldBeEmpty();
        await transaction.RollbackAsync();
        var exists = await context
            .Database.SqlQuery<bool>(
                $"""SELECT to_regclass('pg_temp.direct_idx') IS NOT NULL AS "Value" """
            )
            .SingleAsync();
        exists.ShouldBeFalse();
    }

    private sealed class RegularIndexContext(DbContextOptions<RegularIndexContext> options)
        : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<IndexingItem>(entity =>
            {
                entity.ToTable("indexing_items");
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Description).HasColumnName("description");

                entity.HasIndex(e => e.Description).HasDatabaseName("indexing_items_idx");
            });
        }
    }

    // We include a regular index here to check that the code changes to support ParadeDB indexes aren't inadvertently
    // breaking regular ones
    [Test]
    public async Task RegularIndex()
    {
        await using var context = DbFixture.CreateContext();
        await context.Database.OpenConnectionAsync();
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TEMP TABLE indexing_items (
                id int PRIMARY KEY,
                description text
            );
            """
        );

        var sql = GenerateCreateIndexSql<RegularIndexContext, IndexingItem>();

        sql.ShouldBe(
            """
            CREATE INDEX indexing_items_idx ON indexing_items (description);

            """
        );
        await context.Database.ExecuteSqlRawAsync(sql);
    }

    private sealed class JsonExpressionIndexContext(
        DbContextOptions<JsonExpressionIndexContext> options
    ) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<IndexingItem>(entity =>
            {
                entity.ToTable("indexing_items");
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Description).HasColumnName("description");
                entity.Property(e => e.Metadata).HasColumnName("metadata");
                entity.Property(e => e.Rating).HasColumnName("rating");

                entity
                    .HasParadeDbIndex("indexing_items_idx", e => e.Id)
                    .HasField(
                        e => e.Description,
                        Tokenizer.Ngram(3, 3, new() { ["positions"] = true })
                    )
                    .HasField(
                        "metadata ->> 'color'",
                        Tokenizer.Literal(new() { ["alias"] = "metadata_color" })
                    )
                    .HasField(e => e.Rating, new FieldAlias("my_rating_alias"))
                    .HasField("rating + 1", new FieldAlias("escape' me"))
                    .HasFilter("rating > 0")
                    .HasSearchTokenizer(Tokenizer.Simple(new() { ["lowercase"] = false }));
            });
        }
    }

    [Test]
    public async Task ParadeDbIndex_WithJsonExpressionTokenizerOptionsAndFilter()
    {
        await using var context = DbFixture.CreateContext();
        await context.Database.OpenConnectionAsync();
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TEMP TABLE indexing_items (
                id int PRIMARY KEY,
                description text,
                metadata jsonb,
                rating int
            );
            """
        );

        var sql = GenerateCreateIndexSql<JsonExpressionIndexContext, IndexingItem>();

        sql.ShouldBe(
            """
            CREATE INDEX indexing_items_idx ON indexing_items USING paradedb (id, (description::pdb.ngram(3,3,'positions=true')), ((metadata ->> 'color')::pdb.literal('alias=metadata_color')), (rating::pdb.alias('my_rating_alias')), ((rating + 1)::pdb.alias('escape'' me'))) WITH (search_tokenizer = 'simple(lowercase=false)') WHERE rating > 0;

            """
        );
        await context.Database.ExecuteSqlRawAsync(sql);
    }

    private sealed class SimpleIndexContext(DbContextOptions<SimpleIndexContext> options)
        : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<IndexingItem>(entity =>
            {
                entity.ToTable("indexing_items");
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Description).HasColumnName("description");
                entity.Property(e => e.Metadata).HasColumnName("metadata");
                entity.Property(e => e.Rating).HasColumnName("rating");

                entity
                    .HasParadeDbIndex("indexing_items_idx", e => e.Description)
                    .IsCreatedConcurrently()
                    .HasField(e => e.Id)
                    .HasField(e => e.Metadata);
            });
        }
    }

    [Test]
    public async Task SimpleParadeDbIndex()
    {
        await using var context = DbFixture.CreateContext();
        await context.Database.OpenConnectionAsync();
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TEMP TABLE indexing_items (
                id int PRIMARY KEY,
                description text,
                metadata jsonb,
                rating int
            );
            """
        );

        var sql = GenerateCreateIndexSql<SimpleIndexContext, IndexingItem>();

        sql.ShouldBe(
            """
            CREATE INDEX CONCURRENTLY indexing_items_idx ON indexing_items USING paradedb (description, id, metadata);

            """
        );
        await context.Database.ExecuteSqlRawAsync(sql);
    }

    private sealed class PascalCaseIndexContext(DbContextOptions<PascalCaseIndexContext> options)
        : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<IndexingItem>(entity =>
            {
                entity.ToTable("Items");
                entity
                    .HasParadeDbIndex("indexing_items_idx", e => e.Id)
                    .HasField(e => e.Description, Tokenizer.Literal())
                    .HasField(e => e.Rating, new FieldAlias("rating_alias"))
                    .HasField(e => e.EmbeddingL2, VectorMetric.L2);
            });
        }
    }

    [Test]
    public void ParadeDbIndex_QuotesPascalCaseColumnNames()
    {
        var sql = GenerateCreateIndexSql<PascalCaseIndexContext, IndexingItem>();

        sql.ShouldBe(
            """
            CREATE INDEX indexing_items_idx ON "Items" USING paradedb ("Id", ("Description"::pdb.literal), ("Rating"::pdb.alias('rating_alias')), "EmbeddingL2" pdb.vector_l2_ops);

            """
        );
    }

    private sealed class ArrayExpressionIndexContext(
        DbContextOptions<ArrayExpressionIndexContext> options
    ) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<IndexingItem>(entity =>
            {
                entity.ToTable("indexing_items");
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Description).HasColumnName("description");
                entity.Property(e => e.Category).HasColumnName("category");
                entity.Property(e => e.Categories).HasColumnName("categories");
                entity.Property(e => e.Tags).HasColumnName("tags");

                entity
                    .HasParadeDbIndex("indexing_items_idx", e => e.Id)
                    .HasField(e => e.Categories)
                    .HasField(e => e.Tags, Tokenizer.Literal())
                    .HasField(
                        "description || ' ' || category",
                        Tokenizer.Simple(new() { ["alias"] = "description_concat" })
                    )
                    .HasField(e => e.Description, Tokenizer.Literal())
                    .HasField(
                        e => e.Description,
                        Tokenizer.Simple(new() { ["alias"] = "description_simple" })
                    );
            });
        }
    }

    [Test]
    public async Task ParadeDbIndex_WithArrayExpressionAndMultipleTokenizers()
    {
        await using var context = DbFixture.CreateContext();
        await context.Database.OpenConnectionAsync();
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TEMP TABLE indexing_items (
                id int PRIMARY KEY,
                description text,
                category text,
                categories text[],
                tags varchar(255)[]
            );
            """
        );

        var sql = GenerateCreateIndexSql<ArrayExpressionIndexContext, IndexingItem>();

        sql.ShouldBe(
            """
            CREATE INDEX indexing_items_idx ON indexing_items USING paradedb (id, categories, (tags::pdb.literal), ((description || ' ' || category)::pdb.simple('alias=description_concat')), (description::pdb.literal), (description::pdb.simple('alias=description_simple')));

            """
        );
        await context.Database.ExecuteSqlRawAsync(sql);
    }

    public static IEnumerable<(
        Tokenizer Tokenizer,
        string ExpectedSearchTokenizer
    )> SearchTokenizerVariations()
    {
        yield return (
            Tokenizer.Unicode(new() { ["remove_emojis"] = true }),
            "unicode_words(remove_emojis=true)"
        );
        yield return (
            Tokenizer.Simple(
                new()
                {
                    ["stemmer"] = "english",
                    ["max_token_length"] = 255,
                    ["threshold"] = 2.3f,
                }
            ),
            "simple(stemmer=english,max_token_length=255,threshold=2.3)"
        );
        yield return (Tokenizer.Icu(), "icu");
        yield return (Tokenizer.ChineseCompatible([]), "chinese_compatible");
        yield return (Tokenizer.Jieba(), "jieba");
        yield return (Tokenizer.Literal(), "literal");
        yield return (
            Tokenizer.LiteralNormalized(new() { ["trim"] = true }),
            "literal_normalized(trim=true)"
        );
        yield return (
            Tokenizer.Ngram(3, 3, new() { ["positions"] = true, ["prefix_only"] = true }),
            "ngram(3,3,positions=true,prefix_only=true)"
        );
        yield return (
            Tokenizer.EdgeNgram(2, 5, new() { ["token_chars"] = "letter,digit,punctuation" }),
            "edge_ngram(2,5,token_chars=letter,digit,punctuation)"
        );
        yield return (Tokenizer.RegexPattern("isn't", []), "regex_pattern(''isn''''t'')");
        yield return (Tokenizer.SourceCode(), "source_code");
        yield return (Tokenizer.Whitespace(), "whitespace");
    }

    private sealed class SearchTokenizerIndexContext(
        DbContextOptions<SearchTokenizerIndexContext> options,
        Tokenizer tokenizer
    ) : DbContext(options)
    {
        public Tokenizer Tokenizer { get; } = tokenizer;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<IndexingItem>(entity =>
            {
                entity.ToTable("indexing_items");
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Description).HasColumnName("description");

                entity
                    .HasParadeDbIndex("indexing_items_idx", e => e.Id)
                    .HasField(e => e.Description)
                    .HasSearchTokenizer(Tokenizer);
            });
        }
    }

    private sealed class SearchTokenizerIndexModelCacheKeyFactory : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) =>
            context is SearchTokenizerIndexContext searchTokenizerContext
                ? (context.GetType(), searchTokenizerContext.Tokenizer.ToString(), designTime)
                : (context.GetType(), designTime);

        public object Create(DbContext context) => Create(context, false);
    }

    [Test]
    [MethodDataSource(nameof(SearchTokenizerVariations))]
    public async Task ParadeDbIndex_SearchTokenizerRendersTokenizer(
        Tokenizer tokenizer,
        string expectedSearchTokenizer
    )
    {
        await using var context = DbFixture.CreateContext();
        await context.Database.OpenConnectionAsync();
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TEMP TABLE indexing_items (
                id int PRIMARY KEY,
                description text
            );
            """
        );

        var sql = GenerateSearchTokenizerCreateIndexSql(tokenizer);

        sql.ShouldBe(
            $"CREATE INDEX indexing_items_idx ON indexing_items USING paradedb (id, description) WITH (search_tokenizer = '{expectedSearchTokenizer}');\n"
        );
        await context.Database.ExecuteSqlRawAsync(sql);
    }

    private sealed class VectorIndexContext(DbContextOptions<VectorIndexContext> options)
        : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<IndexingItem>(entity =>
            {
                entity.ToTable("indexing_items");
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Description).HasColumnName("description");
                entity
                    .Property(e => e.EmbeddingL2)
                    .HasColumnName("embedding_l2")
                    .HasColumnType("pdb.vector(3)");
                entity
                    .Property(e => e.EmbeddingCosine)
                    .HasColumnName("embedding_cosine")
                    .HasColumnType("vector(3)");
                entity
                    .Property(e => e.EmbeddingIp)
                    .HasColumnName("embedding_ip")
                    .HasColumnType("pdb.vector(3)");

                entity
                    .HasParadeDbIndex("indexing_items_idx", e => e.Id)
                    .HasField(e => e.Description)
                    .HasField(e => e.EmbeddingL2, VectorMetric.L2)
                    .HasField(e => e.EmbeddingCosine, VectorMetric.Cosine)
                    .HasField("embedding_ip", VectorMetric.InnerProduct);
            });
        }
    }

    [Test]
    public void ParadeDbIndex_WithVectorFields()
    {
        var sql = GenerateCreateIndexSql<VectorIndexContext, IndexingItem>();

        // ParadeDB takes one vector field for each index, so this statement does not run.
        sql.ShouldBe(
            """
            CREATE INDEX indexing_items_idx ON indexing_items USING paradedb (id, description, embedding_l2 pdb.vector_l2_ops, embedding_cosine vector_cosine_ops, (embedding_ip) pdb.vector_ip_ops);

            """
        );
    }

    private class VectorIndexOptionsContext(DbContextOptions options) : DbContext(options)
    {
        protected virtual bool Quantize => true;
        protected virtual string VectorType => "pdb.vector(64)";

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<IndexingItem>(entity =>
            {
                entity.ToTable("indexing_items");
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Description).HasColumnName("description");
                entity
                    .Property(e => e.EmbeddingCosine)
                    .HasColumnName("embedding_cosine")
                    .HasColumnType(VectorType);

                var index = entity
                    .HasParadeDbIndex("indexing_items_idx", e => e.Description)
                    .HasField(e => e.Id)
                    .HasField(e => e.EmbeddingCosine, VectorMetric.Cosine)
                    .HasTrainingSampleRatio(0.05)
                    .HasTargetLeafSize(64)
                    .HasPartitionBy("embedding_cosine")
                    .HasTargetSegmentCount(8);

                if (Quantize)
                    index.HasVectorQuantization([1, 4]);
                else
                    index.HasVectorQuantization(0);
            });
        }
    }

    private sealed class PgVectorIndexOptionsContext(
        DbContextOptions<PgVectorIndexOptionsContext> options
    ) : VectorIndexOptionsContext(options)
    {
        protected override string VectorType => "vector(64)";
    }

    [Test]
    public async Task ParadeDbIndex_NativeVectorTopK()
    {
        await using var context = DbFixture.CreateContext();
        var name = $"native_vector_{Guid.NewGuid():N}";
        var connectionString = DbFixture.GetIsolatedDatabaseConnectionString(name);
        await context.Database.OpenConnectionAsync();
        await using var admin = context.Database.GetDbConnection().CreateCommand();
        admin.CommandText = $"CREATE DATABASE {name} TEMPLATE template0";
        await admin.ExecuteNonQueryAsync();

        try
        {
            await using (var connection = new NpgsqlConnection(connectionString))
            {
                await connection.OpenAsync();
                await using var setup = connection.CreateCommand();
                setup.CommandText = "CREATE EXTENSION pg_search";
                await setup.ExecuteNonQueryAsync();
                setup.CommandText = "SELECT 1 FROM pg_extension WHERE extname = 'vector'";
                (await setup.ExecuteScalarAsync()).ShouldBeNull();
            }

            var options = new DbContextOptionsBuilder<TestDbContext>()
                .UseNpgsql(connectionString, o => o.UseParadeDb())
                .Options;
            await using var isolated = new TestDbContext(options);
            await isolated.Database.OpenConnectionAsync();
            await VerifyVectorTopK(isolated, pgvector: false);

            // pdb.indexes() scans the entire database, including other sessions' temporary indexes.
            var index = await isolated.Database.Indexes().SingleAsync();
            index.IndexName.ShouldBe("indexing_items_idx");
            index.IndexRelId.ShouldBeGreaterThan(0u);
            index.TotalDocs.ShouldBe(2);
            var segments = await isolated.Database.IndexSegments(index.IndexName).ToListAsync();
            segments.Sum(row => row.NumDocs).ShouldBe(index.TotalDocs);
        }
        finally
        {
            admin.CommandText = $"DROP DATABASE {name}";
            await admin.ExecuteNonQueryAsync();
        }
    }

    [Test]
    public async Task ParadeDbIndex_PgVectorTopK()
    {
        await using var context = DbFixture.CreateContext();
        await context.Database.OpenConnectionAsync();
        await VerifyVectorTopK(context, pgvector: true);
    }

    private async Task VerifyVectorTopK(TestDbContext context, bool pgvector)
    {
        var type = pgvector ? "public.vector" : "pdb.vector";
        var createTable =
            $"CREATE TEMP TABLE indexing_items (id int, description text, embedding_cosine {type}(64));";
        await context.Database.ExecuteSqlRawAsync(createTable);
        var indexSql = pgvector
            ? GenerateCreateIndexSql<PgVectorIndexOptionsContext, IndexingItem>()
            : GenerateCreateIndexSql<VectorIndexOptionsContext, IndexingItem>();
        await context.Database.ExecuteSqlRawAsync(indexSql);

        await using var command = context.Database.GetDbConnection().CreateCommand();

        var nearest = new float[64];
        var other = new float[64];
        nearest[0] = 1;
        other[1] = 1;
        command.CommandText =
            "INSERT INTO indexing_items VALUES (1, 'near', @nearest), (2, 'far', @other)";
        command.Parameters.Add(
            new Npgsql.NpgsqlParameter("nearest", nearest) { DataTypeName = type }
        );
        command.Parameters.Add(new Npgsql.NpgsqlParameter("other", other) { DataTypeName = type });
        await command.ExecuteNonQueryAsync();

        const string query =
            "SELECT id FROM indexing_items ORDER BY embedding_cosine <=> @nearest LIMIT 1";
        command.CommandText = "EXPLAIN (COSTS OFF) " + query;
        await using (var reader = await command.ExecuteReaderAsync())
        {
            var plan = new List<string>();
            while (await reader.ReadAsync())
                plan.Add(reader.GetString(0));
            string.Join("\n", plan).ShouldContain("TopKScanExecState");
        }

        command.CommandText = query;
        (await command.ExecuteScalarAsync()).ShouldBe(1);
    }

    private sealed class UnquantizedVectorIndexOptionsContext(
        DbContextOptions<UnquantizedVectorIndexOptionsContext> options
    ) : VectorIndexOptionsContext(options)
    {
        protected override bool Quantize => false;
    }

    [Test]
    public async Task ParadeDbIndex_WithVectorIndexOptions()
    {
        await using var context = DbFixture.CreateContext();
        await context.Database.OpenConnectionAsync();
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TEMP TABLE indexing_items (
                id int PRIMARY KEY,
                description text,
                embedding_cosine pdb.vector(64)
            );
            """
        );

        var sql = GenerateCreateIndexSql<VectorIndexOptionsContext, IndexingItem>();

        sql.ShouldBe(
            """
            CREATE INDEX indexing_items_idx ON indexing_items USING paradedb (description, id, embedding_cosine pdb.vector_cosine_ops) WITH (training_sample_ratio = 0.05, target_leaf_size = 64, partition_by = 'embedding_cosine', target_segment_count = 8, quantization = '[1,4]');

            """
        );
        await context.Database.ExecuteSqlRawAsync(sql);

        await context.Database.ExecuteSqlRawAsync("DROP INDEX indexing_items_idx");
        var unquantizedSql = GenerateCreateIndexSql<
            UnquantizedVectorIndexOptionsContext,
            IndexingItem
        >();
        unquantizedSql.ShouldBe(
            sql.Replace("quantization = '[1,4]'", "quantization = '0'", StringComparison.Ordinal)
        );
        await context.Database.ExecuteSqlRawAsync(unquantizedSql);
    }

    private sealed class TrainingSampleRatioIndexContext(
        DbContextOptions<TrainingSampleRatioIndexContext> options
    ) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<IndexingItem>(entity =>
            {
                entity.ToTable("indexing_items");
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Description).HasColumnName("description");

                entity
                    .HasParadeDbIndex("indexing_items_idx", e => e.Id)
                    .HasField(e => e.Description)
                    .HasTrainingSampleRatio(0.5);
            });
        }
    }

    [Test]
    public void ParadeDbIndex_WithSingleVectorIndexOption()
    {
        var sql = GenerateCreateIndexSql<TrainingSampleRatioIndexContext, IndexingItem>();

        sql.ShouldBe(
            """
            CREATE INDEX indexing_items_idx ON indexing_items USING paradedb (id, description) WITH (training_sample_ratio = 0.5);

            """
        );
    }

    private sealed class TunedIndexContext(DbContextOptions<TunedIndexContext> options)
        : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<IndexingItem>(entity =>
            {
                entity.ToTable("indexing_items");
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Description).HasColumnName("description");
                entity
                    .HasParadeDbIndex("indexing_items_idx", e => e.Id)
                    .HasField(e => e.Description)
                    .HasSearchTokenizer(Tokenizer.Simple(new() { ["lowercase"] = false }))
                    .HasLayerSizes("0")
                    .HasBackgroundLayerSizes("100MB, 1GB")
                    .HasMutableSegmentRows(1000);
            });
        }
    }

    [Test]
    public async Task IndexTuningOptionsSurviveMigrationGeneration()
    {
        await using var context = DbFixture.CreateContext();
        await context.Database.OpenConnectionAsync();
        await context.Database.ExecuteSqlRawAsync(
            "CREATE TEMP TABLE indexing_items (id int PRIMARY KEY, description text)"
        );
        var sql = GenerateCreateIndexSql<TunedIndexContext, IndexingItem>();
        sql.ShouldContain("layer_sizes = '0'");
        sql.ShouldContain("background_layer_sizes = '100MB, 1GB'");
        sql.ShouldContain("mutable_segment_rows = 1000");
        await context.Database.ExecuteSqlRawAsync(sql);
        var options = await context
            .Database.SqlQueryRaw<string[]>(
                "SELECT reloptions AS \"Value\" FROM pg_class WHERE oid = 'indexing_items_idx'::regclass"
            )
            .SingleAsync();
        options.ShouldContain("search_tokenizer=simple(lowercase=false)");
        options.ShouldContain("layer_sizes=0");
        options.ShouldContain("background_layer_sizes=100MB, 1GB");
        options.ShouldContain("mutable_segment_rows=1000");
    }

    private static string GenerateCreateIndexSql<TContext, TEntity>(
        string indexName = "indexing_items_idx"
    )
        where TContext : DbContext
    {
        using var context = (TContext)
            Activator.CreateInstance(
                typeof(TContext),
                new DbContextOptionsBuilder<TContext>()
                    .UseNpgsql("Host=localhost;Database=test", o => o.UseParadeDb())
                    .Options
            )!;
        var model = context.GetService<IDesignTimeModel>().Model;
        var index = model
            .FindEntityType(typeof(TEntity))!
            .GetIndexes()
            .Single(i => i.GetDatabaseName() == "indexing_items_idx")
            .GetMappedTableIndexes()
            .Single();

        return context
            .GetService<IMigrationsSqlGenerator>()
            .Generate([CreateIndexOperation.CreateFrom(index)], model)
            .Single()
            .CommandText;
    }

    private static string GenerateSearchTokenizerCreateIndexSql(Tokenizer tokenizer)
    {
        using var context = new SearchTokenizerIndexContext(
            new DbContextOptionsBuilder<SearchTokenizerIndexContext>()
                .UseNpgsql("Host=localhost;Database=test", o => o.UseParadeDb())
                .ReplaceService<IModelCacheKeyFactory, SearchTokenizerIndexModelCacheKeyFactory>()
                .Options,
            tokenizer
        );
        var model = context.GetService<IDesignTimeModel>().Model;
        var index = model
            .FindEntityType(typeof(IndexingItem))!
            .GetIndexes()
            .Single(i => i.GetDatabaseName() == "indexing_items_idx")
            .GetMappedTableIndexes()
            .Single();

        return context
            .GetService<IMigrationsSqlGenerator>()
            .Generate([CreateIndexOperation.CreateFrom(index)], model)
            .Single()
            .CommandText;
    }

    private sealed class IndexingItem
    {
        public int Id { get; set; }
        public string Description { get; set; } = "";
        public string Category { get; set; } = "";
        public string[] Categories { get; set; } = [];
        public string[] Tags { get; set; } = [];
        public JsonDocument? Metadata { get; set; }
        public int Rating { get; set; }
        public float[]? EmbeddingL2 { get; set; }
        public float[]? EmbeddingCosine { get; set; }
        public float[]? EmbeddingIp { get; set; }
    }
}
