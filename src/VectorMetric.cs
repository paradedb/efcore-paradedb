namespace ParadeDB.EntityFrameworkCore;

public enum VectorMetric
{
    L2,
    Cosine,
    InnerProduct,
}

internal static class VectorMetricExtensions
{
    public static string ToOpclass(this VectorMetric metric) =>
        metric switch
        {
            VectorMetric.L2 => "pdb.vector_l2_ops",
            VectorMetric.Cosine => "pdb.vector_cosine_ops",
            VectorMetric.InnerProduct => "pdb.vector_ip_ops",
            _ => throw new ArgumentOutOfRangeException(nameof(metric)),
        };
}
