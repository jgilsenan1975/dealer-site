using System.Globalization;
using System.Text;

namespace DealerSite.Core;

public interface IStockService
{
    Task<IReadOnlyList<Vehicle>> GetStockAsync(CancellationToken ct = default);
}

public sealed class StockOptions
{
    /// <summary>
    /// The Google Sheet's "Publish to web" CSV link
    /// (File → Share → Publish to web → choose the sheet → CSV).
    /// Leave empty to use <see cref="LocalCsvPath"/> instead (handy for local development).
    /// </summary>
    public string SheetCsvUrl { get; set; } = "";
    public string LocalCsvPath { get; set; } = "";
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// "sheet" (default): read the Google Sheet. "table": read the cars edited on the admin page,
    /// kept in Azure Table Storage. Switch back to "sheet" at any time.
    /// </summary>
    public string Source { get; set; } = "sheet";
    /// <summary>Table reads are cheap, so edits show on the site quickly.</summary>
    public TimeSpan TableCacheDuration { get; set; } = TimeSpan.FromSeconds(30);

    public bool UsesTable => Source.Trim().Equals("table", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Reads stock from the published Google Sheet (CSV) or, once switched over, from Azure Table Storage,
/// and caches it briefly so the source isn't hit on every page view.
/// </summary>
public sealed class StockService(HttpClient http, StockOptions options, IVehicleStore? store = null) : IStockService
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IReadOnlyList<Vehicle> _cache = [];
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;

    private TimeSpan CacheDuration => options.UsesTable ? options.TableCacheDuration : options.CacheDuration;

    public async Task<IReadOnlyList<Vehicle>> GetStockAsync(CancellationToken ct = default)
    {
        if (DateTimeOffset.UtcNow - _cachedAt < CacheDuration) return _cache;

        await _lock.WaitAsync(ct);
        try
        {
            if (DateTimeOffset.UtcNow - _cachedAt < CacheDuration) return _cache;

            IReadOnlyList<Vehicle> all;
            if (options.UsesTable)
                all = store is not null
                    ? await store.ListAsync(ct)
                    : throw new InvalidOperationException("Stock:Source is \"table\" but Storage:ConnectionString isn't set.");
            else
                all = await LoadSheetAsync(ct);

            _cache = all.Where(v => v.IsAvailable).ToList();
            _cachedAt = DateTimeOffset.UtcNow;
            return _cache;
        }
        catch when (_cache.Count > 0)
        {
            // If the source is briefly unreachable, keep serving the last good copy.
            return _cache;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Makes the next request re-read the stock, e.g. straight after an admin edit.</summary>
    public void Invalidate() => _cachedAt = DateTimeOffset.MinValue;

    /// <summary>Every car in the Google Sheet, sold ones included. Used to import the sheet into the table.</summary>
    public async Task<IReadOnlyList<Vehicle>> LoadSheetAsync(CancellationToken ct = default)
    {
        string csv;
        if (!string.IsNullOrWhiteSpace(options.SheetCsvUrl))
            csv = await http.GetStringAsync(options.SheetCsvUrl, ct);
        else if (!string.IsNullOrWhiteSpace(options.LocalCsvPath) && File.Exists(options.LocalCsvPath))
            csv = await File.ReadAllTextAsync(options.LocalCsvPath, ct);
        else
            throw new InvalidOperationException("No stock sheet configured: set Stock:SheetCsvUrl or Stock:LocalCsvPath.");
        return StockCsvParser.Parse(csv);
    }
}

/// <summary>
/// Parses the stock sheet. Expected header row (case-insensitive, any order):
/// Id, Make, Model, Variant, Year, Price, Mileage, Fuel, Transmission, Colour, Description, Photos, Status.
/// Photos is a list of image URLs separated by spaces, commas inside quotes, or "|".
/// </summary>
public static class StockCsvParser
{
    public static IReadOnlyList<Vehicle> Parse(string csv)
    {
        var rows = ReadRows(csv).ToList();
        if (rows.Count == 0) return [];

        var header = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Col(string name) => header.IndexOf(name);
        string Get(List<string> row, string name)
        {
            var i = Col(name);
            return i >= 0 && i < row.Count ? row[i].Trim() : "";
        }

        var vehicles = new List<Vehicle>();
        foreach (var row in rows.Skip(1))
        {
            var make = Get(row, "make");
            var model = Get(row, "model");
            if (string.IsNullOrWhiteSpace(make) && string.IsNullOrWhiteSpace(model)) continue; // blank row

            var id = Get(row, "id");
            if (string.IsNullOrWhiteSpace(id)) id = Slug($"{Get(row, "year")}-{make}-{model}-{vehicles.Count + 1}");

            vehicles.Add(new Vehicle
            {
                Id = id,
                Make = make,
                Model = model,
                Variant = Get(row, "variant"),
                Year = ParseInt(Get(row, "year")),
                Price = ParseDecimal(Get(row, "price")),
                Mileage = ParseInt(Get(row, "mileage")),
                Fuel = Get(row, "fuel"),
                Transmission = Get(row, "transmission"),
                Colour = Get(row, "colour"),
                Description = Get(row, "description"),
                PhotoUrls = Get(row, "photos")
                    .Split([' ', '|', ',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(u => u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    .ToList(),
                Status = string.IsNullOrWhiteSpace(Get(row, "status")) ? "Available" : Get(row, "status"),
            });
        }
        return vehicles;
    }

    private static int? ParseInt(string s)
    {
        var digits = new string(s.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    private static decimal? ParseDecimal(string s)
    {
        var cleaned = new string(s.Where(c => char.IsDigit(c) || c == '.').ToArray());
        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private static string Slug(string s) =>
        new string(s.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');

    /// <summary>Minimal RFC 4180 CSV reader (handles quotes, escaped quotes and newlines in fields).</summary>
    private static IEnumerable<List<string>> ReadRows(string csv)
    {
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < csv.Length; i++)
        {
            var c = csv[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < csv.Length && csv[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') inQuotes = false;
                else field.Append(c);
            }
            else if (c == '"') inQuotes = true;
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\r') { /* ignore */ }
            else if (c == '\n')
            {
                row.Add(field.ToString()); field.Clear();
                yield return row;
                row = [];
            }
            else field.Append(c);
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            yield return row;
        }
    }
}
