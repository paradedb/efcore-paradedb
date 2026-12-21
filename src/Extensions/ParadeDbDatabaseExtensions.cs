using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.Internal;
using ParadeDB.EntityFrameworkCore.Internal.Metadata;

namespace ParadeDB.EntityFrameworkCore.Extensions;

public static class ParadeDbDatabaseExtensions
{
    /// <summary>Creates a ParadeDB index on an existing table without changing the model or migration history.</summary>
    public static async Task CreateParadeDbIndexAsync<TEntity>(
        this DatabaseFacade database,
        string name,
        Expression<Func<TEntity, object?>> firstField,
        Action<ParadeDbIndexBuilder<TEntity>> configure,
        CancellationToken cancellationToken = default
    )
        where TEntity : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var model = database.GetService<IModel>();
        var entity = model.FindEntityType(typeof(TEntity))
            ?? throw new InvalidOperationException(
                $"{typeof(TEntity).Name} is not in the current model."
            );
        var table = StoreObjectIdentifier.Create(entity, StoreObjectType.Table)
            ?? throw new InvalidOperationException($"{entity.Name} is not mapped to a table.");
        if (
            database.GetService<IRelationalAnnotationProvider>()
            is not ParadeDbAnnotationProvider provider
        )
            throw new InvalidOperationException(
                "Configure UseParadeDb() before creating an index."
            );

        // Collect the same options as HasParadeDbIndex without modifying the context's shared model.
        var builder = new ModelBuilder().Entity<TEntity>().HasParadeDbIndex(name, firstField);
        configure(builder);
        var index = builder.Metadata;
        var operation = new CreateIndexOperation
        {
            Name = name,
            Table = table.Name,
            Schema = table.Schema,
            Filter = index.GetFilter(),
        };
        operation.AddAnnotations(provider.ForIndex(index, entity, table));
        if (index[NpgsqlAnnotationNames.CreatedConcurrently] is true)
            operation[NpgsqlAnnotationNames.CreatedConcurrently] = true;

        var command = database
            .GetService<IMigrationsSqlGenerator>()
            .Generate([operation], model)
            .Single();
        await command.ExecuteNonQueryAsync(
            database.GetService<IRelationalConnection>(),
            cancellationToken: cancellationToken
        );
    }
}
