using NetTopologySuite.Geometries;

namespace NetUnify.Api.Mapping;

public static class StedinGeometryMapper
{
    public static MultiLineString Map(Geometry? geometry)
    {
        if (geometry is null || geometry.IsEmpty)
        {
            throw new FormatException("GEOMETRY_PATHS_MISSING");
        }

        if (geometry.SRID != 28992)
        {
            throw new FormatException("GEOMETRY_CRS_INVALID");
        }

        var sourceLines = geometry switch
        {
            LineString line => new[] { line },

            MultiLineString multi => Enumerable
                .Range(0, multi.NumGeometries)
                .Select(index => (LineString)multi.GetGeometryN(index))
                .ToArray(),

            _ => throw new FormatException("GEOMETRY_TYPE_INVALID")
        };

        var factory = NetTopologySuite.NtsGeometryServices.Instance
            .CreateGeometryFactory(srid: 28992);

        var lines = new List<LineString>();

        foreach (var sourceLine in sourceLines)
        {
            if (sourceLine.NumPoints < 2)
            {
                throw new FormatException("GEOMETRY_PATH_TOO_SHORT");
            }

            var coordinates = sourceLine.Coordinates;

            if (coordinates.Any(point =>
                    !double.IsFinite(point.X)
                    || !double.IsFinite(point.Y)))
            {
                throw new FormatException(
                    "GEOMETRY_COORDINATE_INVALID");
            }

            var first = coordinates[0];

            if (!coordinates.Any(point => !point.Equals2D(first)))
            {
                throw new FormatException(
                    "GEOMETRY_POINTS_IDENTICAL");
            }

            var copy = coordinates
                .Select(point => new Coordinate(point.X, point.Y))
                .ToArray();

            lines.Add(factory.CreateLineString(copy));
        }

        return factory.CreateMultiLineString(lines.ToArray());
    }
}