using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.Internal;

namespace ParadeDB.EntityFrameworkCore.Internal.Metadata;

internal sealed class ParadeDbAnnotationProvider : NpgsqlAnnotationProvider
{
    private readonly ISqlGenerationHelper _sqlGenerationHelper;

    public ParadeDbAnnotationProvider(
        RelationalAnnotationProviderDependencies dependencies,
        ISqlGenerationHelper sqlGenerationHelper
    )
        : base(dependencies)
    {
        _sqlGenerationHelper = sqlGenerationHelper;
    }

    public override IEnumerable<IAnnotation> For(ITableIndex index, bool designTime)
    {
        foreach (var annotation in base.For(index, designTime))
        {
            yield return annotation;
        }

        var mappedIndex = index.MappedIndexes.FirstOrDefault(i =>
            i.FindAnnotation(ParadeDbAnnotationNames.IndexFieldProperties)?.Value is string[]
        );
        if (mappedIndex is null)
        {
            yield break;
        }

        var table = StoreObjectIdentifier.Table(index.Table.Name, index.Table.Schema);
        foreach (var annotation in ForIndex(mappedIndex, mappedIndex.DeclaringEntityType, table))
            yield return annotation;
    }

    internal IEnumerable<IAnnotation> ForIndex(
        IReadOnlyIndex mappedIndex,
        IReadOnlyEntityType entityType,
        StoreObjectIdentifier storeObject
    )
    {
        var fieldProperties = (string[])
            mappedIndex.FindAnnotation(ParadeDbAnnotationNames.IndexFieldProperties)!.Value!;
        var fieldKinds = (string[])
            mappedIndex.FindAnnotation(ParadeDbAnnotationNames.IndexFieldKinds)!.Value!;
        var fieldTokenizers = (string[])
            mappedIndex.FindAnnotation(ParadeDbAnnotationNames.IndexFieldTokenizers)!.Value!;
        var fieldAliases = (string[])
            mappedIndex.FindAnnotation(ParadeDbAnnotationNames.IndexFieldAliases)!.Value!;
        var fieldOpclasses = (string[])
            mappedIndex.FindAnnotation(ParadeDbAnnotationNames.IndexFieldOpclasses)!.Value!;

        if (
            fieldProperties.Length != fieldKinds.Length
            || fieldProperties.Length != fieldTokenizers.Length
            || fieldProperties.Length != fieldAliases.Length
            || fieldProperties.Length != fieldOpclasses.Length
        )
        {
            throw new InvalidOperationException(
                "A ParadeDB index must have one kind, tokenizer, alias, and opclass entry for each field."
            );
        }

        yield return new Annotation(
            ParadeDbAnnotationNames.IndexFields,
            fieldProperties
                .Select(
                    (field, i) =>
                        RenderField(
                            entityType,
                            field,
                            fieldKinds[i],
                            storeObject,
                            string.IsNullOrEmpty(fieldTokenizers[i]) ? null : fieldTokenizers[i],
                            string.IsNullOrEmpty(fieldAliases[i]) ? null : fieldAliases[i],
                            string.IsNullOrEmpty(fieldOpclasses[i]) ? null : fieldOpclasses[i]
                        )
                )
                .ToArray()
        );

        if (
            mappedIndex.FindAnnotation(ParadeDbAnnotationNames.IndexSearchTokenizer)?.Value
            is string searchTokenizer
        )
        {
            yield return new Annotation(
                ParadeDbAnnotationNames.IndexSearchTokenizer,
                searchTokenizer
            );
        }

        string[] vectorOptionNames =
        [
            ParadeDbAnnotationNames.IndexTrainingSampleRatio,
            ParadeDbAnnotationNames.IndexTargetLeafSize,
            ParadeDbAnnotationNames.IndexMutableSegmentRows,
            ParadeDbAnnotationNames.IndexBackgroundLayerSizes,
            ParadeDbAnnotationNames.IndexLayerSizes,
            ParadeDbAnnotationNames.IndexPartitionBy,
            ParadeDbAnnotationNames.IndexTargetSegmentCount,
            ParadeDbAnnotationNames.IndexQuantization,
        ];
        foreach (var name in vectorOptionNames)
        {
            if (mappedIndex.FindAnnotation(name)?.Value is { } value)
            {
                yield return new Annotation(name, value);
            }
        }
    }

    private string RenderField(
        IReadOnlyEntityType entityType,
        string field,
        string kind,
        StoreObjectIdentifier storeObject,
        string? tokenizer,
        string? alias,
        string? opclass
    )
    {
        var sql = kind switch
        {
            "property" => _sqlGenerationHelper.DelimitIdentifier(
                entityType.FindProperty(field)?.GetColumnName(storeObject)
                    ?? throw new InvalidOperationException(
                        $"Property '{field}' is not mapped to table '{storeObject.Name}'."
                    )
            ),
            "sql" => field,
            _ => throw new InvalidOperationException($"Unknown field kind '{kind}'"),
        };

        if (opclass is not null)
        {
            var storeType =
                kind == "property"
                    ? entityType.FindProperty(field)!.GetColumnType(storeObject)
                    : null;
            if (
                opclass.StartsWith("pdb.", StringComparison.Ordinal)
                && (
                    storeType == "vector"
                    || storeType?.StartsWith("vector(", StringComparison.Ordinal) == true
                )
            )
            {
                opclass = opclass[4..];
            }

            return kind == "property" ? $"{sql} {opclass}" : $"({sql}) {opclass}";
        }

        if (tokenizer is null && alias is null)
        {
            return sql;
        }

        if (tokenizer is not null && alias is not null)
        {
            throw new InvalidOperationException(
                $"A field may not have a tokenizer and alias at the same time {tokenizer}, {alias}"
            );
        }

        if (tokenizer is not null)
        {
            return kind == "property" ? $"({sql}::{tokenizer})" : $"(({sql})::{tokenizer})";
        }

        return kind == "property"
            ? $"({sql}::pdb.alias('{alias}'))"
            : $"(({sql})::pdb.alias('{alias}'))";
    }
}
