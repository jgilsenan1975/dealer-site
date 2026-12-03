using System.Text.Json;
using DealerSite.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace DealerSite.Api;

public sealed class StockFunctions(IStockService stock, DealerProfile dealer, ILogger<StockFunctions> logger)
{
    [Function("GetStock")]
    public async Task<IActionResult> GetStock(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "stock")] HttpRequest req)
    {
        try
        {
            return new OkObjectResult(await stock.GetStockAsync(req.HttpContext.RequestAborted));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not load stock");
            return new ObjectResult(new { error = "Stock is temporarily unavailable." }) { StatusCode = 503 };
        }
    }

    [Function("GetDealer")]
    public IActionResult GetDealer(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "dealer")] HttpRequest req) =>
        new OkObjectResult(dealer);
}

public sealed class ReviewsFunctions(IReviewsService reviews, ILogger<ReviewsFunctions> logger)
{
    [Function("GetReviews")]
    public async Task<IActionResult> GetReviews(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "reviews")] HttpRequest req)
    {
        try
        {
            var result = await reviews.GetReviewsAsync(req.HttpContext.RequestAborted);
            return result is null ? new NoContentResult() : new OkObjectResult(result);
        }
        catch (Exception ex)
        {
            // Include the reason (e.g. Google's error reply) so it shows in the log stream.
            logger.LogError(ex, "Could not load Google reviews: {Reason}", ex.Message);
            return new ObjectResult(new { error = "Reviews are temporarily unavailable." }) { StatusCode = 503 };
        }
    }
}

public sealed class ChatFunctions(
    ChatService chat,
    RateLimits limits,
    DealerProfile dealer,
    ILogger<ChatFunctions> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Function("Chat")]
    public async Task<IActionResult> Chat(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "chat")] HttpRequest req)
    {
        if (!limits.Chat.TryAcquire(req.ClientKey()))
            return new ObjectResult(new { error = $"You've sent a lot of messages. Please call us on {dealer.Phone}." }) { StatusCode = 429 };

        ChatRequest? body;
        try { body = await JsonSerializer.DeserializeAsync<ChatRequest>(req.Body, Json, req.HttpContext.RequestAborted); }
        catch (JsonException) { return new BadRequestObjectResult(new { error = "Invalid request." }); }
        if (body?.Messages is null) return new BadRequestObjectResult(new { error = "Invalid request." });

        try
        {
            return new OkObjectResult(await chat.ReplyAsync(body, req.HttpContext.RequestAborted));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Chat failed");
            return new OkObjectResult(new ChatResponse(
                $"Sorry, I'm having trouble right now. Please call us on {dealer.Phone} or use the enquiry form.", false));
        }
    }
}

public sealed class LeadFunctions(
    ILeadSink leads,
    IStockService stock,
    RateLimits limits,
    ILogger<LeadFunctions> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public sealed record LeadForm(string? Name, string? Phone, string? Email, string? VehicleId, string? EnquiryType, string? PreferredTime, string? Message, string? Website);

    [Function("SubmitLead")]
    public async Task<IActionResult> Submit(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "lead")] HttpRequest req)
    {
        if (!limits.Lead.TryAcquire(req.ClientKey()))
            return new ObjectResult(new { error = "Too many submissions. Please try again later." }) { StatusCode = 429 };

        LeadForm? form;
        try { form = await JsonSerializer.DeserializeAsync<LeadForm>(req.Body, Json, req.HttpContext.RequestAborted); }
        catch (JsonException) { return new BadRequestObjectResult(new { error = "Invalid request." }); }
        if (form is null) return new BadRequestObjectResult(new { error = "Invalid request." });

        // Honeypot field: real visitors never see or fill it; bots often do.
        if (!string.IsNullOrWhiteSpace(form.Website)) return new OkObjectResult(new { ok = true });

        var vehicles = await stock.GetStockAsync(req.HttpContext.RequestAborted);
        var vehicle = vehicles.FirstOrDefault(v => v.Id == form.VehicleId);

        var lead = new Lead
        {
            Name = (form.Name ?? "").Trim(),
            Phone = (form.Phone ?? "").Trim(),
            Email = (form.Email ?? "").Trim(),
            VehicleId = vehicle?.Id ?? "",
            VehicleTitle = vehicle?.Title ?? "",
            EnquiryType = form.EnquiryType == "viewing" ? "viewing" : "enquiry",
            PreferredTime = (form.PreferredTime ?? "").Trim(),
            Message = (form.Message ?? "").Trim(),
            Source = "form",
        };

        if (LeadValidator.Validate(lead) is { } error) return new BadRequestObjectResult(new { error });

        try
        {
            await leads.SaveAsync(lead, req.HttpContext.RequestAborted);
            return new OkObjectResult(new { ok = true });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lead submission failed");
            return new ObjectResult(new { error = "Sorry, we couldn't send that. Please call us instead." }) { StatusCode = 500 };
        }
    }
}
