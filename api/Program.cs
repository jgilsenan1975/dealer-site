using DealerSite.Api;
using DealerSite.Core;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var config = builder.Configuration;

T Bind<T>(string section) where T : new()
{
    var options = new T();
    config.GetSection(section).Bind(options);
    return options;
}

var stockOptions = Bind<StockOptions>("Stock");
var reviewsOptions = Bind<ReviewsOptions>("Reviews");
var claudeOptions = Bind<ClaudeOptions>("Claude");
var emailOptions = Bind<EmailOptions>("Email");
var dealer = Bind<DealerProfile>("Dealer");
var adminOptions = Bind<AdminOptions>("Admin");

// One Azure storage account holds the cars, their photos and a copy of each enquiry.
var storageConnection = config["Storage:ConnectionString"] ?? "";
var tableConnection = config["Leads:TableConnection"] is { Length: > 0 } leadsConnection ? leadsConnection : storageConnection;
var adminStorage = string.IsNullOrWhiteSpace(storageConnection)
    ? new AdminStorage(null, null)
    : new AdminStorage(new TableVehicleStore(storageConnection), new BlobPhotoStore(storageConnection));

builder.Services.AddSingleton(stockOptions);
builder.Services.AddSingleton(claudeOptions);
builder.Services.AddSingleton(emailOptions);
builder.Services.AddSingleton(dealer);
builder.Services.AddSingleton(adminStorage);
builder.Services.AddSingleton(new AdminAuth(adminOptions));

builder.Services.AddHttpClient("stock", c => c.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHttpClient("claude", c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddHttpClient("google", c => c.Timeout = TimeSpan.FromSeconds(10));

// Singleton so the stock cache is shared across requests (and cleared after admin edits).
builder.Services.AddSingleton(sp =>
    new StockService(sp.GetRequiredService<IHttpClientFactory>().CreateClient("stock"), stockOptions, adminStorage.Vehicles));
builder.Services.AddSingleton<IStockService>(sp => sp.GetRequiredService<StockService>());

// Singleton so the Google reviews cache is shared across requests.
builder.Services.AddSingleton<IReviewsService>(sp =>
    new ReviewsService(sp.GetRequiredService<IHttpClientFactory>().CreateClient("google"), reviewsOptions));

builder.Services.AddSingleton<ILeadSink>(sp =>
{
    var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Leads");
    var sinks = new List<ILeadSink> { new LoggingLeadSink(logger), new EmailLeadSink(emailOptions, msg => logger.LogInformation("{EmailStatus}", msg)) };
    if (!string.IsNullOrWhiteSpace(tableConnection)) sinks.Add(new TableLeadSink(tableConnection));
    return new CompositeLeadSink(sinks, ex => logger.LogError(ex, "Failed to deliver a lead"));
});

builder.Services.AddTransient(sp => new ChatService(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("claude"),
    claudeOptions,
    sp.GetRequiredService<IStockService>(),
    sp.GetRequiredService<ILeadSink>(),
    dealer));

// Per visitor: 30 chat messages and 5 form submissions an hour, 10 admin sign-in attempts
// every 15 minutes, and 60 photo uploads every 10 minutes.
builder.Services.AddSingleton(new RateLimits(
    Chat: new RateLimiter(30, TimeSpan.FromHours(1)),
    Lead: new RateLimiter(5, TimeSpan.FromHours(1)),
    Login: new RateLimiter(10, TimeSpan.FromMinutes(15)),
    Upload: new RateLimiter(60, TimeSpan.FromMinutes(10))));

builder.Build().Run();
