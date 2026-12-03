using Azure.Data.Tables;
using DealerSite.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace DealerSite.Api;

/// <summary>Keeps a copy of each lead in Azure Table Storage (pennies a month). Optional.</summary>
public sealed class TableLeadSink(string connectionString) : ILeadSink
{
    private readonly TableClient _table = new(connectionString, "leads");

    public async Task SaveAsync(Lead lead, CancellationToken ct = default)
    {
        await _table.CreateIfNotExistsAsync(ct);
        var entity = new TableEntity(lead.CreatedAt.ToString("yyyy-MM"), Guid.NewGuid().ToString("N"))
        {
            ["Name"] = lead.Name,
            ["Phone"] = lead.Phone,
            ["Email"] = lead.Email,
            ["VehicleId"] = lead.VehicleId,
            ["VehicleTitle"] = lead.VehicleTitle,
            ["EnquiryType"] = lead.EnquiryType,
            ["PreferredTime"] = lead.PreferredTime,
            ["Message"] = lead.Message,
            ["Source"] = lead.Source,
            ["CreatedAt"] = lead.CreatedAt,
        };
        await _table.AddEntityAsync(entity, ct);
    }
}

/// <summary>Logs that a lead arrived (no personal details), so you can see activity in Application Insights.</summary>
public sealed class LoggingLeadSink(ILogger logger) : ILeadSink
{
    public Task SaveAsync(Lead lead, CancellationToken ct = default)
    {
        logger.LogInformation("New {Type} lead from {Source} for vehicle {VehicleId}", lead.EnquiryType, lead.Source, lead.VehicleId);
        return Task.CompletedTask;
    }
}

/// <summary>Per-visitor limits for the chat, enquiry form and admin endpoints.</summary>
public sealed record RateLimits(RateLimiter Chat, RateLimiter Lead, RateLimiter Login, RateLimiter Upload);

public static class HttpRequestExtensions
{
    /// <summary>Best-effort visitor identifier for rate limiting.</summary>
    public static string ClientKey(this HttpRequest req)
    {
        var forwarded = req.Headers["X-Forwarded-For"].ToString();
        if (!string.IsNullOrWhiteSpace(forwarded))
            return forwarded.Split(',')[0].Trim().Split(':')[0];
        return req.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }
}
