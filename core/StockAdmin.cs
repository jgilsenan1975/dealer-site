using System.Security.Cryptography;
using System.Text;

namespace DealerSite.Core;

/// <summary>Where the cars live when the stock is kept in Azure instead of the Google Sheet.</summary>
public interface IVehicleStore
{
    /// <summary>Every car, sold ones included, newest first.</summary>
    Task<IReadOnlyList<Vehicle>> ListAsync(CancellationToken ct = default);
    Task<Vehicle?> GetAsync(string id, CancellationToken ct = default);
    /// <summary>Creates or replaces a car. A new car is listed at <paramref name="addedAt"/> (default: now); an existing one keeps its place.</summary>
    Task SaveAsync(Vehicle vehicle, DateTimeOffset? addedAt = null, CancellationToken ct = default);
    Task<bool> DeleteAsync(string id, CancellationToken ct = default);
}

/// <summary>Stores uploaded car photos and returns their public address.</summary>
public interface IPhotoStore
{
    /// <summary>Rejects anything that isn't a JPEG, PNG or WebP (see <see cref="PhotoRules"/>).</summary>
    Task<string> UploadAsync(byte[] data, CancellationToken ct = default);
}

/// <summary>A car as entered on the admin page.</summary>
public sealed record VehicleInput
{
    public string? Make { get; init; }
    public string? Model { get; init; }
    public string? Variant { get; init; }
    public int? Year { get; init; }
    public decimal? Price { get; init; }
    public int? Mileage { get; init; }
    public string? Fuel { get; init; }
    public string? Transmission { get; init; }
    public string? Colour { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<string>? PhotoUrls { get; init; }
    public string? Status { get; init; }
}

public static class VehicleValidator
{
    public static readonly IReadOnlyList<string> Statuses = ["Available", "Reserved", "Sold"];
    public const int MaxPhotos = 30;

    /// <summary>Checks and tidies an admin edit. Returns an error message, or null and the car to save.</summary>
    public static string? Validate(VehicleInput input, string id, out Vehicle vehicle, DateTimeOffset? now = null)
    {
        vehicle = null!;
        string Clean(string? s) => (s ?? "").Trim();

        var make = Clean(input.Make);
        var model = Clean(input.Model);
        if (make == "" || model == "") return "Make and model are required.";
        if (make.Length > 50 || model.Length > 50) return "Make and model must be 50 characters or fewer.";
        if (Clean(input.Variant).Length > 100) return "Variant must be 100 characters or fewer.";
        if (new[] { input.Fuel, input.Transmission, input.Colour }.Any(s => Clean(s).Length > 40))
            return "Fuel, gearbox and colour must be 40 characters or fewer.";
        if (Clean(input.Description).Length > 5000) return "Description must be 5,000 characters or fewer.";

        var thisYear = (now ?? DateTimeOffset.UtcNow).Year;
        if (input.Year is { } y && (y < 1900 || y > thisYear + 1)) return $"Year must be between 1900 and {thisYear + 1}.";
        if (input.Price is { } p && (p < 0 || p > 10_000_000)) return "Price doesn't look right.";
        if (input.Mileage is { } m && (m < 0 || m > 2_000_000)) return "Mileage doesn't look right.";

        var photos = (input.PhotoUrls ?? []).Select(u => u.Trim()).Where(u => u != "").Distinct().ToList();
        if (photos.Count > MaxPhotos) return $"A car can have up to {MaxPhotos} photos.";
        if (photos.Any(u => !Uri.TryCreate(u, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
            return "Photo links must start with https://.";

        var status = Statuses.FirstOrDefault(s => s.Equals(Clean(input.Status), StringComparison.OrdinalIgnoreCase)) ?? "Available";

        vehicle = new Vehicle
        {
            Id = id,
            Make = make,
            Model = model,
            Variant = Clean(input.Variant),
            Year = input.Year,
            Price = input.Price is { } price ? Math.Round(price, 2) : null,
            Mileage = input.Mileage,
            Fuel = Clean(input.Fuel),
            Transmission = Clean(input.Transmission),
            Colour = Clean(input.Colour),
            Description = Clean(input.Description),
            PhotoUrls = photos,
            Status = status,
        };
        return null;
    }
}

public static class VehicleIds
{
    /// <summary>Ids appear in page addresses and as storage keys: lower-case letters, digits and dashes only.</summary>
    public static bool IsValid(string id) =>
        id.Length is > 0 and <= 80 && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    public static string Slug(string s)
    {
        var chars = s.ToLowerInvariant().Select(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') ? c : '-').ToArray();
        var slug = string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return slug.Length > 70 ? slug[..70].Trim('-') : slug;
    }

    /// <summary>A readable, unique id for a new car, e.g. "2019-ford-focus-7k3q".</summary>
    public static string ForNewVehicle(VehicleInput input)
    {
        var baseSlug = Slug($"{input.Year} {input.Make} {input.Model}");
        var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(2)).ToLowerInvariant();
        return baseSlug == "" ? $"car-{suffix}" : $"{baseSlug}-{suffix}";
    }

    /// <summary>Turns an id from the Google Sheet into a valid one.</summary>
    public static string FromSheet(string id) => IsValid(id) ? id : Slug(id) is { Length: > 0 } s ? s : $"car-{Guid.NewGuid():N}"[..12];
}

public static class PhotoRules
{
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>Works out the image type from the file's first bytes (not what the browser claims). Null if it isn't a JPEG, PNG or WebP.</summary>
    public static (string ContentType, string Extension)? Detect(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return ("image/jpeg", ".jpg");
        if (data.Length >= 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return ("image/png", ".png");
        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return ("image/webp", ".webp");
        return null;
    }
}

public sealed class AdminOptions
{
    public const int MinPasswordLength = 12;

    /// <summary>The admin page password. The admin page stays switched off until this is at least 12 characters.</summary>
    public string Password { get; set; } = "";
    public TimeSpan SessionLength { get; set; } = TimeSpan.FromHours(8);

    public bool IsEnabled => Password.Length >= MinPasswordLength;
}

/// <summary>
/// Swaps the admin password for a signed session token, so the browser never has to keep the password.
/// The signing key comes from the password, so changing the password signs everyone out.
/// </summary>
public sealed class AdminAuth(AdminOptions options, Func<DateTimeOffset>? clock = null)
{
    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly byte[] _key = SHA256.HashData(Encoding.UTF8.GetBytes("dealer-site-admin-session:" + options.Password));

    public bool IsEnabled => options.IsEnabled;

    /// <summary>Returns a session token and its expiry, or null if the password is wrong.</summary>
    public (string Token, DateTimeOffset ExpiresAt)? Login(string? password)
    {
        if (!IsEnabled || password is null) return null;
        // Compare hashes in constant time so the response time gives nothing away.
        var given = SHA256.HashData(Encoding.UTF8.GetBytes(password));
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(options.Password));
        if (!CryptographicOperations.FixedTimeEquals(given, expected)) return null;

        var expires = _now().Add(options.SessionLength);
        var payload = expires.ToUnixTimeSeconds().ToString();
        return ($"{payload}.{Sign(payload)}", expires);
    }

    public bool IsValid(string? token)
    {
        if (!IsEnabled || string.IsNullOrEmpty(token)) return false;
        var parts = token.Split('.');
        if (parts.Length != 2 || !long.TryParse(parts[0], out var expiresUnix)) return false;
        if (DateTimeOffset.FromUnixTimeSeconds(expiresUnix) <= _now()) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(parts[0])), Encoding.ASCII.GetBytes(parts[1]));
    }

    private string Sign(string payload) =>
        Convert.ToBase64String(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(payload)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
