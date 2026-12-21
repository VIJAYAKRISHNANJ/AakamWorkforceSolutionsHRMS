using System.Collections.Concurrent;
using Aakam.Hrms.Api.Services;

namespace Aakam.Hrms.Api.Tests.Infrastructure;

/// <summary>Stands in for the mail server in tests: keeps every email so a test can read it (e.g. the reset link).</summary>
public class CapturingEmailTransport : IEmailTransport
{
    private readonly ConcurrentQueue<OutgoingEmail> _sent = new();

    public Task SendAsync(OutgoingEmail email, CancellationToken ct)
    {
        _sent.Enqueue(email);
        return Task.CompletedTask;
    }

    public IReadOnlyList<OutgoingEmail> To(string address) =>
        _sent.Where(e => e.To.Equals(address, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>Emails go out from a background queue, so wait briefly for one to arrive.</summary>
    public async Task<OutgoingEmail> WaitForAsync(string address, Func<OutgoingEmail, bool>? match = null, int timeoutMs = 5000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < until)
        {
            var found = To(address).LastOrDefault(e => match?.Invoke(e) ?? true);
            if (found is not null) return found;
            await Task.Delay(50);
        }
        throw new TimeoutException($"No matching email to {address} within {timeoutMs} ms.");
    }
}
