using System.Text.Json;
using Azure;
using Azure.Data.Tables;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using DealerSite.Core;

namespace DealerSite.Api;

/// <summary>The cars, one row each in the "vehicles" table (pennies a month for a small showroom).</summary>
public sealed class TableVehicleStore(string connectionString) : IVehicleStore
{
    private const string Partition = "stock";
    private readonly TableClient _table = new(connectionString, "vehicles");
    private bool _created;

    public async Task<IReadOnlyList<Vehicle>> ListAsync(CancellationToken ct = default)
    {
        await EnsureTableAsync(ct);
        var rows = new List<TableEntity>();
        await foreach (var row in _table.QueryAsync<TableEntity>(e => e.PartitionKey == Partition, cancellationToken: ct))
            rows.Add(row);
        return rows
            .OrderByDescending(r => r.GetDateTimeOffset("AddedAt") ?? DateTimeOffset.MinValue)
            .ThenBy(r => r.RowKey)
            .Select(ToVehicle)
            .ToList();
    }

    public async Task<Vehicle?> GetAsync(string id, CancellationToken ct = default)
    {
        await EnsureTableAsync(ct);
        var row = await _table.GetEntityIfExistsAsync<TableEntity>(Partition, id, cancellationToken: ct);
        return row.HasValue ? ToVehicle(row.Value!) : null;
    }

    public async Task SaveAsync(Vehicle vehicle, DateTimeOffset? addedAt = null, CancellationToken ct = default)
    {
        await EnsureTableAsync(ct);
        var existing = await _table.GetEntityIfExistsAsync<TableEntity>(Partition, vehicle.Id, cancellationToken: ct);
        var entity = new TableEntity(Partition, vehicle.Id)
        {
            ["Make"] = vehicle.Make,
            ["Model"] = vehicle.Model,
            ["Variant"] = vehicle.Variant,
            ["Year"] = vehicle.Year,
            // Tables have no decimal type; a string keeps the price exact.
            ["Price"] = vehicle.Price?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Mileage"] = vehicle.Mileage,
            ["Fuel"] = vehicle.Fuel,
            ["Transmission"] = vehicle.Transmission,
            ["Colour"] = vehicle.Colour,
            ["Description"] = vehicle.Description,
            ["Photos"] = JsonSerializer.Serialize(vehicle.PhotoUrls),
            ["Status"] = vehicle.Status,
            ["AddedAt"] = existing.HasValue
                ? existing.Value!.GetDateTimeOffset("AddedAt") ?? DateTimeOffset.UtcNow
                : addedAt ?? DateTimeOffset.UtcNow,
            ["UpdatedAt"] = DateTimeOffset.UtcNow,
        };
        await _table.UpsertEntityAsync(entity, TableUpdateMode.Replace, ct);
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
    {
        await EnsureTableAsync(ct);
        var response = await _table.DeleteEntityAsync(Partition, id, ETag.All, ct);
        return response.Status != 404;
    }

    private async Task EnsureTableAsync(CancellationToken ct)
    {
        if (_created) return;
        await _table.CreateIfNotExistsAsync(ct);
        _created = true;
    }

    private static Vehicle ToVehicle(TableEntity e) => new()
    {
        Id = e.RowKey,
        Make = e.GetString("Make") ?? "",
        Model = e.GetString("Model") ?? "",
        Variant = e.GetString("Variant") ?? "",
        Year = e.GetInt32("Year"),
        Price = decimal.TryParse(e.GetString("Price"), System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out var price) ? price : null,
        Mileage = e.GetInt32("Mileage"),
        Fuel = e.GetString("Fuel") ?? "",
        Transmission = e.GetString("Transmission") ?? "",
        Colour = e.GetString("Colour") ?? "",
        Description = e.GetString("Description") ?? "",
        PhotoUrls = e.GetString("Photos") is { Length: > 0 } json ? JsonSerializer.Deserialize<List<string>>(json) ?? [] : [],
        Status = e.GetString("Status") ?? "Available",
    };
}

/// <summary>Car photos in the "photos" blob container, which the public can read but not list.</summary>
public sealed class BlobPhotoStore(string connectionString) : IPhotoStore
{
    private readonly BlobContainerClient _container = new(connectionString, "photos");
    private bool _created;

    public async Task<string> UploadAsync(byte[] data, CancellationToken ct = default)
    {
        var type = PhotoRules.Detect(data) ?? throw new ArgumentException("Not a JPEG, PNG or WebP image.");
        if (!_created)
        {
            try
            {
                await _container.CreateIfNotExistsAsync(PublicAccessType.Blob, cancellationToken: ct);
            }
            catch (RequestFailedException ex) when (ex.ErrorCode == "PublicAccessNotPermitted")
            {
                throw new InvalidOperationException(
                    "The storage account doesn't allow public photos. In Azure, open the storage account > Settings > Configuration, " +
                    "set 'Allow Blob anonymous access' to Enabled, and save.", ex);
            }
            _created = true;
        }

        var blob = _container.GetBlobClient($"{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid():N}{type.Extension}");
        await blob.UploadAsync(new BinaryData(data), new BlobUploadOptions
        {
            // Each upload gets a new name, so browsers can cache photos for a year.
            HttpHeaders = new BlobHttpHeaders { ContentType = type.ContentType, CacheControl = "public, max-age=31536000, immutable" },
        }, ct);
        return blob.Uri.ToString();
    }
}
