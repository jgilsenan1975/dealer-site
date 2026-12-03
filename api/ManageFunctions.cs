using System.Text.Json;
using DealerSite.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace DealerSite.Api;

/// <summary>The Azure storage behind the admin page. Both are null until Storage:ConnectionString is set.</summary>
public sealed record AdminStorage(IVehicleStore? Vehicles, IPhotoStore? Photos);

/// <summary>
/// The admin page's API: sign in with the admin password, then add, edit and remove cars and upload photos.
/// Routes start with "manage" because Azure Functions reserves "admin" for itself.
/// </summary>
public sealed class ManageFunctions(
    AdminAuth auth,
    AdminStorage storage,
    StockService stock,
    StockOptions stockOptions,
    RateLimits limits,
    ILogger<ManageFunctions> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public sealed record LoginForm(string? Password);

    [Function("ManageLogin")]
    public async Task<IActionResult> Login(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "manage/login")] HttpRequest req)
    {
        if (!auth.IsEnabled)
            return Error(503, $"The admin page isn't set up. Add an Admin__Password setting of at least {AdminOptions.MinPasswordLength} characters.");
        if (!limits.Login.TryAcquire(req.ClientKey()))
            return Error(429, "Too many sign-in attempts. Please wait 15 minutes and try again.");

        var form = await ReadJsonAsync<LoginForm>(req);
        if (auth.Login(form?.Password) is not { } session)
        {
            logger.LogWarning("Failed admin sign-in from {Client}", req.ClientKey());
            return Error(401, "That password isn't right.");
        }
        logger.LogInformation("Admin signed in");
        return new OkObjectResult(new { token = session.Token, expiresAt = session.ExpiresAt });
    }

    [Function("ManageListStock")]
    public async Task<IActionResult> List(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "manage/stock")] HttpRequest req)
    {
        if (Unauthorised(req) is { } denied) return denied;
        var vehicles = storage.Vehicles is null ? [] : await storage.Vehicles.ListAsync(req.HttpContext.RequestAborted);
        return new OkObjectResult(new
        {
            // Lets the admin page say whether the public site is showing these cars yet.
            source = stockOptions.UsesTable ? "table" : "sheet",
            storageReady = storage.Vehicles is not null,
            sheetConfigured = !string.IsNullOrWhiteSpace(stockOptions.SheetCsvUrl) || !string.IsNullOrWhiteSpace(stockOptions.LocalCsvPath),
            vehicles,
        });
    }

    [Function("ManageCreateVehicle")]
    public async Task<IActionResult> Create(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "manage/stock")] HttpRequest req)
    {
        if (Unauthorised(req) is { } denied) return denied;
        if (storage.Vehicles is null) return StorageMissing();

        var input = await ReadJsonAsync<VehicleInput>(req);
        if (input is null) return Error(400, "Invalid request.");
        if (VehicleValidator.Validate(input, VehicleIds.ForNewVehicle(input), out var vehicle) is { } error) return Error(400, error);

        await storage.Vehicles.SaveAsync(vehicle, ct: req.HttpContext.RequestAborted);
        stock.Invalidate();
        logger.LogInformation("Admin added {VehicleId}", vehicle.Id);
        return new OkObjectResult(vehicle);
    }

    [Function("ManageUpdateVehicle")]
    public async Task<IActionResult> Update(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "manage/stock/{id}")] HttpRequest req, string id)
    {
        if (Unauthorised(req) is { } denied) return denied;
        if (storage.Vehicles is null) return StorageMissing();
        if (!VehicleIds.IsValid(id) || await storage.Vehicles.GetAsync(id, req.HttpContext.RequestAborted) is null)
            return Error(404, "That car no longer exists.");

        var input = await ReadJsonAsync<VehicleInput>(req);
        if (input is null) return Error(400, "Invalid request.");
        if (VehicleValidator.Validate(input, id, out var vehicle) is { } error) return Error(400, error);

        await storage.Vehicles.SaveAsync(vehicle, ct: req.HttpContext.RequestAborted);
        stock.Invalidate();
        logger.LogInformation("Admin updated {VehicleId}", id);
        return new OkObjectResult(vehicle);
    }

    [Function("ManageDeleteVehicle")]
    public async Task<IActionResult> Delete(
        [HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "manage/stock/{id}")] HttpRequest req, string id)
    {
        if (Unauthorised(req) is { } denied) return denied;
        if (storage.Vehicles is null) return StorageMissing();
        if (!VehicleIds.IsValid(id)) return Error(404, "That car no longer exists.");

        await storage.Vehicles.DeleteAsync(id, req.HttpContext.RequestAborted);
        stock.Invalidate();
        logger.LogInformation("Admin deleted {VehicleId}", id);
        return new OkObjectResult(new { ok = true });
    }

    /// <summary>Upload one photo as the raw request body. Returns its public address.</summary>
    [Function("ManageUploadPhoto")]
    public async Task<IActionResult> UploadPhoto(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "manage/photos")] HttpRequest req)
    {
        if (Unauthorised(req) is { } denied) return denied;
        if (storage.Photos is null) return StorageMissing();
        if (!limits.Upload.TryAcquire(req.ClientKey())) return Error(429, "Too many uploads. Please wait a few minutes.");

        // Read at most one byte over the limit, so a huge upload is turned away without loading it all.
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await req.Body.ReadAsync(chunk, req.HttpContext.RequestAborted)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > PhotoRules.MaxBytes) return Error(413, "That photo is too large (the limit is 5 MB).");
        }
        var data = buffer.ToArray();
        if (PhotoRules.Detect(data) is null) return Error(415, "Photos must be JPEG, PNG or WebP images.");

        try
        {
            var url = await storage.Photos.UploadAsync(data, req.HttpContext.RequestAborted);
            return new OkObjectResult(new { url });
        }
        catch (InvalidOperationException ex)
        {
            logger.LogError(ex, "Photo upload failed: {Reason}", ex.Message);
            return Error(503, ex.Message);
        }
    }

    /// <summary>Copies every car from the Google Sheet into the table. Safe to run again: cars are matched by Id.</summary>
    [Function("ManageImportSheet")]
    public async Task<IActionResult> ImportSheet(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "manage/import-sheet")] HttpRequest req)
    {
        if (Unauthorised(req) is { } denied) return denied;
        if (storage.Vehicles is null) return StorageMissing();

        IReadOnlyList<Vehicle> sheet;
        try { sheet = await stock.LoadSheetAsync(req.HttpContext.RequestAborted); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not read the Google Sheet for import: {Reason}", ex.Message);
            return Error(502, "Couldn't read the Google Sheet. Check the Stock__SheetCsvUrl setting.");
        }

        // Keep the sheet's order: the first row is listed first (newest).
        var start = DateTimeOffset.UtcNow;
        for (var i = 0; i < sheet.Count; i++)
        {
            var vehicle = sheet[i] with { Id = VehicleIds.FromSheet(sheet[i].Id) };
            await storage.Vehicles.SaveAsync(vehicle, start.AddSeconds(-i), req.HttpContext.RequestAborted);
        }
        stock.Invalidate();
        logger.LogInformation("Admin imported {Count} cars from the Google Sheet", sheet.Count);
        return new OkObjectResult(new { imported = sheet.Count });
    }

    private IActionResult? Unauthorised(HttpRequest req)
    {
        if (!auth.IsEnabled) return Error(503, "The admin page isn't set up.");
        var header = req.Headers.Authorization.ToString();
        var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..].Trim() : null;
        return auth.IsValid(token) ? null : Error(401, "Please sign in again.");
    }

    private static IActionResult StorageMissing() =>
        Error(503, "Azure storage isn't set up yet. Add the Storage__ConnectionString setting to the Function App.");

    private static ObjectResult Error(int status, string message) => new(new { error = message }) { StatusCode = status };

    private static async Task<T?> ReadJsonAsync<T>(HttpRequest req) where T : class
    {
        try { return await JsonSerializer.DeserializeAsync<T>(req.Body, Json, req.HttpContext.RequestAborted); }
        catch (JsonException) { return null; }
    }
}
