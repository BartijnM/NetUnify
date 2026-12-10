using NetTopologySuite.Geometries;

namespace NetUnify.Api.Mapping;

public static class StedinGeometryMapper
{
    public static MultiLineString Map(Geometry? geometry,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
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
            cancellationToken.ThrowIfCancellationRequested();
            if (sourceLine.NumPoints < 2)
            {
                throw new FormatException("GEOMETRY_PATH_TOO_SHORT");
            }

            var coordinates = sourceLine.Coordinates;

            var copy = new Coordinate[coordinates.Length];
            var distinct = false;
            for (var index = 0; index < coordinates.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var point = coordinates[index];
                if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
                    throw new FormatException("GEOMETRY_COORDINATE_INVALID");
                distinct |= !point.Equals2D(coordinates[0]);
                copy[index] = new Coordinate(point.X, point.Y);
            }
            if (!distinct) throw new FormatException("GEOMETRY_POINTS_IDENTICAL");

            lines.Add(factory.CreateLineString(copy));
        }

        return factory.CreateMultiLineString(lines.ToArray());
    }
}
