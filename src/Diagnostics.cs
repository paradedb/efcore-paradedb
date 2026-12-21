using System.ComponentModel.DataAnnotations.Schema;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace ParadeDB.EntityFrameworkCore;

public sealed class VerifyIndexOptions
{
    public bool? HeapAllIndexed { get; set; }
    public double? SampleRate { get; set; }
    public bool? ReportProgress { get; set; }
    public bool? Verbose { get; set; }
    public bool? OnErrorStop { get; set; }
    public int[]? SegmentIds { get; set; }
}

public sealed class VerifyAllIndexesOptions
{
    public bool? HeapAllIndexed { get; set; }
    public double? SampleRate { get; set; }
    public bool? ReportProgress { get; set; }
    public bool? OnErrorStop { get; set; }
    public string? SchemaPattern { get; set; }
    public string? IndexPattern { get; set; }
}

public class VerifyIndexResult
{
    [Column("check_name")]
    public string CheckName { get; set; } = null!;

    [Column("passed")]
    public bool Passed { get; set; }

    [Column("details")]
    public string Details { get; set; } = null!;
}

public sealed class VerifyAllIndexesResult : VerifyIndexResult
{
    [Column("schemaname")]
    public string SchemaName { get; set; } = null!;

    [Column("indexname")]
    public string IndexName { get; set; } = null!;
}

public sealed class SynonymExpansionResult
{
    [Column("position")]
    public int Position { get; set; }

    [Column("token")]
    public string Token { get; set; } = null!;

    [Column("alternatives")]
    public string[] Alternatives { get; set; } = null!;
}

public sealed class IndexSegment
{
    [Column("partition_name")]
    public string PartitionName { get; set; } = null!;

    [Column("segment_idx")]
    public int SegmentIdx { get; set; }

    [Column("segment_id")]
    public string SegmentId { get; set; } = null!;

    [Column("num_docs")]
    public long NumDocs { get; set; }

    [Column("num_deleted")]
    public long NumDeleted { get; set; }

    [Column("max_doc")]
    public long MaxDoc { get; set; }
}

public sealed class IndexInfo
{
    [Column("schemaname")]
    public string SchemaName { get; set; } = null!;

    [Column("tablename")]
    public string TableName { get; set; } = null!;

    [Column("indexname")]
    public string IndexName { get; set; } = null!;

    [Column("indexrelid", TypeName = "oid")]
    public uint IndexRelId { get; set; }

    [Column("num_segments")]
    public long NumSegments { get; set; }

    [Column("total_docs")]
    public long TotalDocs { get; set; }
}

public sealed class VectorConfig
{
    [Column("index_oid", TypeName = "oid")]
    public uint IndexOid { get; set; }

    [Column("quantized")]
    public bool Quantized { get; set; }

    [Column("layers")]
    public int[]? Layers { get; set; } = null!;

    [Column("bytes_per_row")]
    public int? BytesPerRow { get; set; }

    [Column("settings_version")]
    public int? SettingsVersion { get; set; }
}

public sealed class VectorEstimatorInfo
{
    [Column("depth")]
    public int Depth { get; set; }

    [Column("bias")]
    public float Bias { get; set; }

    [Column("spread")]
    public float Spread { get; set; }

    [Column("sample_rows")]
    public int SampleRows { get; set; }

    [Column("query_count")]
    public int QueryCount { get; set; }

    [Column("query_source")]
    public string QuerySource { get; set; } = null!;
}

public sealed class VectorInfo
{
    [Column("segno")]
    public string Segno { get; set; } = null!;

    [Column("vector_field")]
    public string VectorField { get; set; } = null!;

    [Column("vector_format")]
    public string VectorFormat { get; set; } = null!;

    [Column("vector_num_vectors")]
    public decimal VectorNumVectors { get; set; }

    [Column("vector_num_centroids")]
    public decimal? VectorNumCentroids { get; set; }

    [Column("vector_min_cluster_size")]
    public decimal? VectorMinClusterSize { get; set; }

    [Column("vector_max_cluster_size")]
    public decimal? VectorMaxClusterSize { get; set; }

    [Column("vector_avg_cluster_size")]
    public double? VectorAvgClusterSize { get; set; }

    [Column("vector_empty_clusters")]
    public decimal? VectorEmptyClusters { get; set; }

    [Column("vector_router")]
    public string? VectorRouter { get; set; }

    [Column("vector_router_levels")]
    public int[]? VectorRouterLevels { get; set; }

    [Column("vector_total_rows")]
    public decimal? VectorTotalRows { get; set; }

    [Column("quantized")]
    public bool Quantized { get; set; }

    [Column("layers")]
    public int[]? Layers { get; set; } = null!;

    [Column("quantizer_kinds")]
    public string[]? QuantizerKinds { get; set; } = null!;

    [Column("bytes_per_row")]
    public int? BytesPerRow { get; set; }
}

public static class ParadeDbDiagnosticsExtensions
{
    public static IQueryable<VectorInfo> VectorInfo(
        this DatabaseFacade database,
        string index,
        string field
    ) =>
        database.SqlQuery<VectorInfo>(
            $"SELECT * FROM pdb.vector_info({index}::regclass, {field}::text)"
        );

    public static IQueryable<VectorConfig> VectorConfig(
        this DatabaseFacade database,
        string index,
        string field
    ) =>
        database.SqlQuery<VectorConfig>(
            $"SELECT * FROM pdb.vector_config({index}::regclass, {field}::text)"
        );

    public static IQueryable<VectorEstimatorInfo> VectorEstimatorInfo(
        this DatabaseFacade database,
        string index,
        string field,
        IReadOnlyList<float[]>? queries = null
    )
    {
        List<object> parameters = [index, field];
        var queryArg = "";
        if (queries is not null)
        {
            var values = queries.Select(query =>
            {
                var placeholder = $"{{{parameters.Count}}}::pdb.vector";
                parameters.Add(
                    "["
                        + string.Join(
                            ",",
                            query.Select(value =>
                                value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            )
                        )
                        + "]"
                );
                return placeholder;
            });
            queryArg = $", ARRAY[{string.Join(", ", values)}]::pdb.vector[]";
        }
        return database.SqlQuery<VectorEstimatorInfo>(
            FormattableStringFactory.Create(
                $"SELECT * FROM pdb.vector_estimator_info({{0}}::regclass, {{1}}::text{queryArg})",
                parameters.ToArray()
            )
        );
    }

    public static IQueryable<VerifyIndexResult> VerifyIndex(
        this DatabaseFacade database,
        string index,
        VerifyIndexOptions? options = null
    )
    {
        List<object> parameters = [index];
        var args = RenderOptions(
            parameters,
            ("heapallindexed", options?.HeapAllIndexed),
            ("sample_rate", options?.SampleRate),
            ("report_progress", options?.ReportProgress),
            ("on_error_stop", options?.OnErrorStop),
            ("verbose", options?.Verbose),
            ("segment_ids", options?.SegmentIds)
        );
        if (args.Length > 0)
            args = ", " + args;

        var sql = $"SELECT * FROM pdb.verify_index({{0}}{args})";

        return database.SqlQuery<VerifyIndexResult>(
            FormattableStringFactory.Create(sql, parameters.ToArray())
        );
    }

    private static string RenderOptions(
        List<object> parameters,
        params (string Name, object? Value)[] options
    )
    {
        List<string> args = [];
        foreach (var (name, value) in options)
        {
            if (value is null)
                continue;
            args.Add($"{name} => {{{parameters.Count}}}");
            parameters.Add(value);
        }
        return string.Join(", ", args);
    }

    public static IQueryable<VerifyAllIndexesResult> VerifyAllIndexes(
        this DatabaseFacade database,
        VerifyAllIndexesOptions? options = null
    )
    {
        List<object> parameters = [];
        var args = RenderOptions(
            parameters,
            ("schema_pattern", options?.SchemaPattern),
            ("index_pattern", options?.IndexPattern),
            ("heapallindexed", options?.HeapAllIndexed),
            ("sample_rate", options?.SampleRate),
            ("report_progress", options?.ReportProgress),
            ("on_error_stop", options?.OnErrorStop)
        );
        var sql = $"SELECT * FROM pdb.verify_all_indexes({args})";

        return database.SqlQuery<VerifyAllIndexesResult>(
            FormattableStringFactory.Create(sql, parameters.ToArray())
        );
    }

    public static IQueryable<SynonymExpansionResult> SynonymExpansion(
        this DatabaseFacade database,
        string index,
        string input
    ) =>
        database.SqlQuery<SynonymExpansionResult>(
            $"SELECT * FROM pdb.synonym_expansion({index}::regclass, {input})"
        );

    public static IQueryable<DateTime?> IndexCreatedAt(
        this DatabaseFacade database,
        string index
    ) =>
        database.SqlQuery<DateTime?>(
            $"SELECT pdb.index_created_at({index}::regclass) AS \"Value\""
        );

    public static IQueryable<IndexSegment> IndexSegments(
        this DatabaseFacade database,
        string index
    ) => database.SqlQuery<IndexSegment>($"SELECT * FROM pdb.index_segments({index})");

    public static IQueryable<IndexInfo> Indexes(this DatabaseFacade database) =>
        database.SqlQuery<IndexInfo>($"SELECT * FROM pdb.indexes()");
}
