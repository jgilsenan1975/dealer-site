namespace DealerSite.Core;

/// <summary>One car in stock, from the Google Sheet or the admin page.</summary>
public sealed record Vehicle
{
    public required string Id { get; init; }
    public required string Make { get; init; }
    public required string Model { get; init; }
    public string Variant { get; init; } = "";
    public int? Year { get; init; }
    public decimal? Price { get; init; }
    public int? Mileage { get; init; }
    public string Fuel { get; init; } = "";
    public string Transmission { get; init; } = "";
    public string Colour { get; init; } = "";
    public string Description { get; init; } = "";
    public IReadOnlyList<string> PhotoUrls { get; init; } = [];
    public string Status { get; init; } = "Available";

    public bool IsAvailable => !Status.Equals("Sold", StringComparison.OrdinalIgnoreCase);

    public string Title => string.Join(' ', new[] { Year?.ToString(), Make, Model, Variant }
        .Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>An enquiry or viewing request captured by the chatbot or the enquiry form.</summary>
public sealed record Lead
{
    public required string Name { get; init; }
    public string Phone { get; init; } = "";
    public string Email { get; init; } = "";
    public string VehicleId { get; init; } = "";
    public string VehicleTitle { get; init; } = "";
    public string EnquiryType { get; init; } = "enquiry";   // "enquiry" or "viewing"
    public string PreferredTime { get; init; } = "";
    public string Message { get; init; } = "";
    public string Source { get; init; } = "chat";            // "chat" or "form"
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    public bool HasContactDetails => !string.IsNullOrWhiteSpace(Phone) || !string.IsNullOrWhiteSpace(Email);
}

public sealed record ChatMessage(string Role, string Content);

public sealed record ChatRequest(IReadOnlyList<ChatMessage> Messages);

public sealed record ChatResponse(string Reply, bool LeadCaptured);

/// <summary>Dealer details shown on the site and given to the chatbot.</summary>
public sealed record DealerProfile
{
    public string Name { get; init; } = "Your Dealer Name";
    public string Phone { get; init; } = "01234 567890";
    public string Email { get; init; } = "sales@example.co.uk";
    public string Address { get; init; } = "1 Example Road, Reading";
    public string OpeningHours { get; init; } = "Mon–Sat 9am–5:30pm, Sun closed";
    public string ExtraInfo { get; init; } = "Part-exchange welcome. All cars come with a fresh MOT and a 3-month warranty.";
}
