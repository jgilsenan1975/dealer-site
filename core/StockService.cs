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
}

/// <summary>
/// Reads stock from a published Google Sheet (CSV) and caches it for a few minutes,
/// so the sheet isn't hit on every page view.
/// </summary>
public sealed class StockService(HttpClient http, StockOptions options) : IStockService
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IReadOnlyList<Vehicle> _cache = [];
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;

    public async Task<IReadOnlyList<Vehicle>> GetStockAsync(CancellationToken ct = default)
    {
        if (DateTimeOffset.UtcNow - _cachedAt < options.CacheDuration) return _cache;

        await _lock.WaitAsync(ct);
        try
        {
            if (DateTimeOffset.UtcNow - _cachedAt < options.CacheDuration) return _cache;

            string csv;
            if (!string.IsNullOrWhiteSpace(options.SheetCsvUrl))
                csv = await http.GetStringAsync(options.SheetCsvUrl, ct);
            else if (!string.IsNullOrWhiteSpace(options.LocalCsvPath) && File.Exists(options.LocalCsvPath))
                csv = await File.ReadAllTextAsync(options.LocalCsvPath, ct);
            else
                throw new InvalidOperationException("No stock source configured: set Stock:SheetCsvUrl or Stock:LocalCsvPath.");

            _cache = StockCsvParser.Parse(csv).Where(v => v.IsAvailable).ToList();
            _cachedAt = DateTimeOffset.UtcNow;
            return _cache;
        }
        catch when (_cache.Count > 0)
        {
            // If the sheet is briefly unreachable, keep serving the last good copy.
            return _cache;
        }
        finally
        {
            _lock.Release();
        }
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
