using System.Text.Json;
using NetTopologySuite.Geometries;

namespace NetUnify.Api.Mapping;

public static class LianderGeometryMapper
{
    public static MultiLineString Map(JsonElement geometry,
        CancellationToken cancellationToken = default)
    {
        return ArcGisGeometryMapper.Map(geometry, cancellationToken);
    }
}
