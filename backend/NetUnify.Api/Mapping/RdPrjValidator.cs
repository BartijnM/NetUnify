using ProjNet.CoordinateSystems;

namespace NetUnify.Api.Mapping;

public static class RdPrjValidator
{
    public static void Validate(string wkt)
    {
        var coordinateSystem =
            new CoordinateSystemFactory().CreateFromWkt(wkt);

        if (coordinateSystem is not ProjectedCoordinateSystem crs)
        {
            throw new InvalidOperationException(
                "De Stedin-PRJ moet een geprojecteerd RD New-stelsel bevatten.");
        }

        var projectionName = crs.Projection.ClassName
            .Replace("_", "")
            .Replace(" ", "")
            .ToUpperInvariant();

        var datum = crs.GeographicCoordinateSystem.HorizontalDatum;
        var datumName = datum.Name
            .Replace("_", "")
            .ToUpperInvariant();

        var ellipsoid = datum.Ellipsoid;

        if (projectionName is not (
                "DOUBLESTEREOGRAPHIC" or "OBLIQUESTEREOGRAPHIC")
            || datumName is not ("AMERSFOORT" or "DAMERSFOORT")
            || crs.Dimension != 2
            || !Near(crs.LinearUnit.MetersPerUnit, 1)
            || !Near(
                crs.GeographicCoordinateSystem.AngularUnit.RadiansPerUnit,
                Math.PI / 180d)
            || !Near(
                crs.GeographicCoordinateSystem.PrimeMeridian.Longitude,
                0)
            || !Near(ellipsoid.SemiMajorAxis, 6377397.155)
            || !Near(ellipsoid.InverseFlattening, 299.1528128)
            || !Parameter(crs, "false_easting", 155000)
            || !Parameter(crs, "false_northing", 463000)
            || !Parameter(crs, "central_meridian", 5.38763888888889)
            || !Parameter(crs, "latitude_of_origin", 52.15616055555555)
            || !Parameter(crs, "scale_factor", 0.9999079)
            || crs.GetAxis(0).Orientation != AxisOrientationEnum.East
            || crs.GetAxis(1).Orientation != AxisOrientationEnum.North)
        {
            throw new InvalidOperationException(
                "De Stedin-PRJ wijkt af van de verwachte RD New-definitie.");
        }
    }

    private static bool Parameter(
        ProjectedCoordinateSystem crs,
        string name,
        double expected)
    {
        var parameter = crs.Projection.GetParameter(name);

        return parameter is not null
            && Near(parameter.Value, expected);
    }

    private static bool Near(double actual, double expected)
    {
        return double.IsFinite(actual)
            && Math.Abs(actual - expected) <= 0.00000001;
    }
}