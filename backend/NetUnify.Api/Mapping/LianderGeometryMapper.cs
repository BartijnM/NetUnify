using System.Text.Json;
using NetTopologySuite.Geometries;

namespace NetUnify.Api.Mapping;

public static class LianderGeometryMapper
{
    public static MultiLineString Map(JsonElement geometry)
    {
        return ArcGisGeometryMapper.Map(geometry);
    }
}