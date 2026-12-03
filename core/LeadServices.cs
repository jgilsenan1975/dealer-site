using System.Collections.Concurrent;
using System.Net;
using System.Net.Mail;
using System.Text;

namespace DealerSite.Core;

public sealed class EmailOptions
{
    public string SmtpHost { get; set; } = "";
    public int SmtpPort { get; set; } = 587;
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string From { get; set; } = "";
    /// <summary>Where new leads are sent: the dealer's inbox.</summary>
    public string To { get; set; } = "";

    public bool IsConfigured => MissingSettings().Count == 0;

    /// <summary>The required settings that are empty, by their app-setting names, e.g. "Email__To".</summary>
    public IReadOnlyList<string> MissingSettings()
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(SmtpHost)) missing.Add("Email__SmtpHost");
        if (string.IsNullOrWhiteSpace(From)) missing.Add("Email__From");
        if (string.IsNullOrWhiteSpace(To)) missing.Add("Email__To");
        return missing;
    }
}

/// <summary>Emails each new lead to the dealer. Works with any SMTP provider (Microsoft 365, Gmail app password, Brevo, etc.).</summary>
/// <param name="log">Optional: told whether each lead was emailed or skipped, so it shows in the log stream.</param>
public sealed class EmailLeadSink(EmailOptions options, Action<string>? log = null) : ILeadSink
{
    public async Task SaveAsync(Lead lead, CancellationToken ct = default)
    {
        var missing = options.MissingSettings();
        if (missing.Count > 0)
        {
            log?.Invoke($"Lead not emailed: email isn't set up. Missing settings: {string.Join(", ", missing)}");
            return;
        }

        using var client = new SmtpClient(options.SmtpHost, options.SmtpPort)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(options.Username, options.Password),
        };
        using var message = new MailMessage(options.From, options.To)
        {
            Subject = LeadFormatter.Subject(lead),
            Body = LeadFormatter.Body(lead),
        };
        if (MailAddress.TryCreate(lead.Email, out var replyTo)) message.ReplyToList.Add(replyTo);

        await client.SendMailAsync(message, ct);
        log?.Invoke($"Lead emailed to {options.To} via {options.SmtpHost}:{options.SmtpPort}");
    }
}

/// <summary>Sends a lead to several sinks (e.g. email + storage). A failure in one doesn't stop the others.</summary>
public sealed class CompositeLeadSink(IEnumerable<ILeadSink> sinks, Action<Exception>? onError = null) : ILeadSink
{
    public async Task SaveAsync(Lead lead, CancellationToken ct = default)
    {
        var failures = 0;
        var all = sinks.ToList();
        foreach (var sink in all)
        {
            try { await sink.SaveAsync(lead, ct); }
            catch (Exception ex) { failures++; onError?.Invoke(ex); }
        }
        if (all.Count > 0 && failures == all.Count)
            throw new InvalidOperationException("The enquiry could not be saved or sent.");
    }
}

public static class LeadFormatter
{
    public static string Subject(Lead lead)
    {
        var kind = lead.EnquiryType == "viewing" ? "Viewing request" : "New enquiry";
        return string.IsNullOrWhiteSpace(lead.VehicleTitle) ? $"{kind} from {lead.Name}" : $"{kind}: {lead.VehicleTitle} – {lead.Name}";
    }

    public static string Body(Lead lead)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Name: {lead.Name}");
        if (lead.Phone != "") sb.AppendLine($"Phone: {lead.Phone}");
        if (lead.Email != "") sb.AppendLine($"Email: {lead.Email}");
        if (lead.VehicleTitle != "") sb.AppendLine($"Car: {lead.VehicleTitle} (id {lead.VehicleId})");
        sb.AppendLine($"Type: {lead.EnquiryType}");
        if (lead.PreferredTime != "") sb.AppendLine($"Preferred time: {lead.PreferredTime}");
        if (lead.Message != "") sb.AppendLine($"Message: {lead.Message}");
        sb.AppendLine($"Source: {(lead.Source == "chat" ? "website chatbot" : "website form")}");
        sb.AppendLine($"Received: {lead.CreatedAt:dd/MM/yyyy HH:mm} UTC");
        return sb.ToString();
    }
}

public static class LeadValidator
{
    /// <summary>Validates a lead submitted from the website form. Returns an error message, or null if valid.</summary>
    public static string? Validate(Lead lead)
    {
        if (string.IsNullOrWhiteSpace(lead.Name) || lead.Name.Length > 100) return "Please enter your name.";
        if (!lead.HasContactDetails) return "Please enter a phone number or email address.";
        if (lead.Email != "" && !MailAddress.TryCreate(lead.Email, out _)) return "Please enter a valid email address.";
        if (lead.Phone.Length > 30 || lead.Email.Length > 200) return "Contact details look too long.";
        if (lead.Message.Length > 2000) return "Please keep your message under 2,000 characters.";
        return null;
    }
}

/// <summary>
/// Simple per-visitor limit (e.g. 30 chat messages an hour) to stop abuse running up the AI bill.
/// In-memory and per-instance, which is fine at this scale; pair it with a monthly spend limit in the Claude Console.
/// </summary>
public sealed class RateLimiter(int maxRequests, TimeSpan window, Func<DateTimeOffset>? clock = null)
{
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _hits = new();
    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);

    public bool TryAcquire(string key)
    {
        var now = _now();
        var queue = _hits.GetOrAdd(key, _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            while (queue.Count > 0 && now - queue.Peek() > window) queue.Dequeue();
            if (queue.Count >= maxRequests) return false;
            queue.Enqueue(now);
            return true;
        }
    }
}
