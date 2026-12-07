using System.Text;
using System.Security.Cryptography;
using NetTopologySuite.Features;
using NetTopologySuite.IO.Esri;
using NetTopologySuite.IO.Esri.Shapefiles.Readers;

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
            .Trim('\uFEFF');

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

        using var reader = Shapefile.OpenRead(shapefilePath, options);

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
}