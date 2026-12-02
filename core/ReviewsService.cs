using System.Text.Json;

namespace DealerSite.Core;

public sealed class ReviewsOptions
{
    /// <summary>A Google Cloud API key with the Places API (New) enabled. Leave empty to hide the reviews section.</summary>
    public string ApiKey { get; set; } = "";
    /// <summary>The dealer's Google Place ID (find it with Google's Place ID Finder).</summary>
    public string PlaceId { get; set; } = "";
    /// <summary>Language Google should return reviews in (translated where needed).</summary>
    public string Language { get; set; } = "en-GB";
    /// <summary>How long to reuse a response before asking Google again.</summary>
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromHours(1);
    public string BaseUrl { get; set; } = "https://places.googleapis.com";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(PlaceId);
}

/// <summary>The dealer's Google rating and up to five recent reviews (Google's limit).</summary>
public sealed record GoogleReviews
{
    public string PlaceName { get; init; } = "";
    public double? Rating { get; init; }
    public int TotalReviews { get; init; }
    public string ReviewsUrl { get; init; } = "";
    public string WriteReviewUrl { get; init; } = "";
    public IReadOnlyList<GoogleReview> Reviews { get; init; } = [];
}

public sealed record GoogleReview
{
    public string AuthorName { get; init; } = "";
    public string AuthorUrl { get; init; } = "";
    public string AuthorPhotoUrl { get; init; } = "";
    public int Rating { get; init; }
    public string Text { get; init; } = "";
    public string RelativeTime { get; init; } = "";
    public DateTimeOffset? PublishTime { get; init; }
}

public interface IReviewsService
{
    /// <summary>Returns null when reviews aren't configured.</summary>
    Task<GoogleReviews?> GetReviewsAsync(CancellationToken ct = default);
}

/// <summary>
/// Reads the dealer's rating and reviews from the Google Places API (New) and caches them,
/// so Google is called at most once per <see cref="ReviewsOptions.CacheDuration"/>.
/// </summary>
public sealed class ReviewsService(HttpClient http, ReviewsOptions options, Func<DateTimeOffset>? clock = null) : IReviewsService
{
    private const string FieldMask = "displayName,rating,userRatingCount,googleMapsUri,reviews";

    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private GoogleReviews? _cache;
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;

    public async Task<GoogleReviews?> GetReviewsAsync(CancellationToken ct = default)
    {
        if (!options.IsConfigured) return null;
        if (_cache is not null && _now() - _cachedAt < options.CacheDuration) return _cache;

        await _lock.WaitAsync(ct);
        try
        {
            if (_cache is not null && _now() - _cachedAt < options.CacheDuration) return _cache;

            var url = $"{options.BaseUrl.TrimEnd('/')}/v1/places/{Uri.EscapeDataString(options.PlaceId)}" +
                      $"?languageCode={Uri.EscapeDataString(options.Language)}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("X-Goog-Api-Key", options.ApiKey);
            req.Headers.Add("X-Goog-FieldMask", FieldMask);

            using var res = await http.SendAsync(req, ct);
            var body = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
                throw new HttpRequestException($"Google Places returned {(int)res.StatusCode}: {body}");

            _cache = Parse(body, options.PlaceId);
            _cachedAt = _now();
            return _cache;
        }
        catch when (_cache is not null)
        {
            // If Google is briefly unreachable, keep showing the last good copy.
            return _cache;
        }
        finally
        {
            _lock.Release();
        }
    }

    public static GoogleReviews Parse(string json, string placeId)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var reviews = new List<GoogleReview>();
        if (root.TryGetProperty("reviews", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var r in list.EnumerateArray())
            {
                var author = r.TryGetProperty("authorAttribution", out var a) ? a : default;
                reviews.Add(new GoogleReview
                {
                    AuthorName = Str(author, "displayName"),
                    AuthorUrl = Str(author, "uri"),
                    AuthorPhotoUrl = Str(author, "photoUri"),
                    Rating = r.TryGetProperty("rating", out var stars) && stars.TryGetInt32(out var n) ? n : 0,
                    Text = r.TryGetProperty("text", out var t) ? Str(t, "text") : "",
                    RelativeTime = Str(r, "relativePublishTimeDescription"),
                    PublishTime = DateTimeOffset.TryParse(Str(r, "publishTime"), out var when) ? when : null,
                });
            }
        }

        return new GoogleReviews
        {
            PlaceName = root.TryGetProperty("displayName", out var name) ? Str(name, "text") : "",
            Rating = root.TryGetProperty("rating", out var rating) && rating.TryGetDouble(out var d) ? d : null,
            TotalReviews = root.TryGetProperty("userRatingCount", out var count) && count.TryGetInt32(out var c) ? c : 0,
            ReviewsUrl = Str(root, "googleMapsUri"),
            WriteReviewUrl = $"https://search.google.com/local/writereview?placeid={Uri.EscapeDataString(placeId)}",
            Reviews = reviews,
        };
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? ""
            : "";
}
