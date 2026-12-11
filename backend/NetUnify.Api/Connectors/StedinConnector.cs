using System.Text;
using System.Security.Cryptography;
using NetTopologySuite.Features;
using NetTopologySuite.IO.Esri;
using NetTopologySuite.IO.Esri.Shapefiles.Readers;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Connectors;

public sealed class StedinConnector
{
    public async Task<string> GetSnapshotIdAsync(
    string shapefilePath,
    CancellationToken cancellationToken = default)
    {
        using var snapshotHash =
            IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        foreach (var extension in new[]
        {
        ".shp", ".shx", ".dbf", ".prj", ".cpg"
    })
        {
            cancellationToken.ThrowIfCancellationRequested();

            var path = Path.ChangeExtension(shapefilePath, extension);

            await using var stream = File.OpenRead(path);

            var componentHash = await SHA256.HashDataAsync(
                stream, cancellationToken);

            snapshotHash.AppendData(componentHash);
        }

        return Convert.ToHexString(
            snapshotHash.GetHashAndReset()).ToLowerInvariant();
    }
    
    public IReadOnlyList<(int RecordNumber, IFeature Feature)> ReadSample(
        string shapefilePath,
        CancellationToken cancellationToken = default)
    {
        using var reader = Open(shapefilePath, cancellationToken);

        var records = new List<(int RecordNumber, IFeature Feature)>();
        var recordNumber = 0;

        while (records.Count < 3
            && reader.Read(out var deleted, out var feature))
        {
            cancellationToken.ThrowIfCancellationRequested();

            recordNumber++;

            if (deleted)
            {
                continue;
            }

            records.Add((recordNumber, feature));
        }

        return records;
    }

    /// <summary>
    /// Alle actieve records waarvan de geometrie het RD-gebied raakt, met hun echte recordnummer. Het bestand
    /// wordt volledig sequentieel gelezen (het MbrFilter van de bibliotheek loopt bij grote bestanden vast).
    /// Boven <paramref name="maxRecords"/> stopt het lezen met een weigering.
    /// </summary>
    public IReadOnlyList<(int RecordNumber, IFeature Feature)> ReadArea(
        string shapefilePath, RdArea area, int maxRecords,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(area);
        using var reader = Open(shapefilePath, cancellationToken);
        var polygon = area.ToPolygon(NetTopologySuite.NtsGeometryServices.Instance.CreateGeometryFactory(srid: 28992));
        var envelope = polygon.EnvelopeInternal;
        var records = new List<(int RecordNumber, IFeature Feature)>();
        var recordNumber = 0;

        while (reader.Read(out var deleted, out var feature))
        {
            recordNumber++;
            if ((recordNumber & 0x3FFF) == 0) cancellationToken.ThrowIfCancellationRequested();
            if (deleted || feature.Geometry is null
                || !feature.Geometry.EnvelopeInternal.Intersects(envelope)
                || !feature.Geometry.Intersects(polygon))
            {
                continue;
            }

            records.Add((recordNumber, feature));
            if (records.Count > maxRecords)
            {
                throw new SourceSelectionTooLargeException(records.Count, maxRecords);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return records;
    }

    private static ShapefileReader Open(string shapefilePath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!File.Exists(shapefilePath))
        {
            throw new FileNotFoundException(
                "Het Stedin-shapefilebestand is niet gevonden.",
                shapefilePath);
        }

        var projection = File.ReadAllText(
            Path.ChangeExtension(shapefilePath, ".prj"));

        NetUnify.Api.Mapping.RdPrjValidator.Validate(projection);

        var encodingName = File.ReadAllText(
            Path.ChangeExtension(shapefilePath, ".cpg"))
            .Trim()
            .Trim('﻿');

        if (!encodingName.Equals(
                "UTF-8", StringComparison.OrdinalIgnoreCase)
            && encodingName != "65001")
        {
            throw new InvalidOperationException(
                "De Stedin-CPG moet UTF-8 vermelden.");
        }

        var options = new ShapefileReaderOptions
        {
            Encoding = Encoding.UTF8,
            Factory = NetTopologySuite.NtsGeometryServices.Instance
                .CreateGeometryFactory(srid: 28992)
        };

        return Shapefile.OpenRead(shapefilePath, options);
    }
}