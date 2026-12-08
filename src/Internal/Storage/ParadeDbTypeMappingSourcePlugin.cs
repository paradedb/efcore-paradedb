using Microsoft.EntityFrameworkCore.Storage;

namespace ParadeDB.EntityFrameworkCore.Internal.Storage;

internal sealed class ParadeDbTypeMappingSourcePlugin : IRelationalTypeMappingSourcePlugin
{
    public RelationalTypeMapping? FindMapping(in RelationalTypeMappingInfo mappingInfo)
    {
        var storeType = mappingInfo.StoreTypeNameBase;
        if (
            !string.Equals(storeType, "pdb.vector", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(storeType, "vector", StringComparison.OrdinalIgnoreCase)
        )
        {
            return null;
        }

        if (mappingInfo.ClrType is not null && mappingInfo.ClrType != typeof(float[]))
        {
            return null;
        }

        return new PdbVectorTypeMapping(mappingInfo.StoreTypeName!);
    }
}
