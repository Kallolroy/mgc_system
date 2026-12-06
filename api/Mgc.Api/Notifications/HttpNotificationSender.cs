using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Mgc.Api.Notifications;

public sealed class HttpNotificationSender(
    IHttpClientFactory clients,
    IConfiguration configuration,
    IWebHostEnvironment environment,
    ILogger<HttpNotificationSender> logger) : INotificationSender
{
    public async Task<NotificationDelivery> SendAsync(
        string channel,
        string recipient,
        string message,
        CancellationToken cancellationToken)
    {
        var endpoint = configuration["Notifications:Endpoint"];
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return new NotificationDelivery(false, null, "No notification provider endpoint is configured.");
        }

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps
                && !(environment.IsDevelopment() && uri.IsLoopback)))
        {
            return new NotificationDelivery(false, null, "Notification provider must use HTTPS.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = JsonContent.Create(new { channel, recipient, message })
        };
        var apiKey = configuration["Notifications:ApiKey"];
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        HttpResponseMessage response;
        try
        {
            response = await clients.CreateClient(nameof(HttpNotificationSender))
                .SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Notification provider request failed.");
            return new NotificationDelivery(false, null, "Notification provider could not be reached.");
        }

        using (response)
        {
        if (!response.IsSuccessStatusCode)
        {
            return new NotificationDelivery(
                false,
                null,
                $"Notification provider returned HTTP {(int)response.StatusCode}.");
        }

        var providerReference = response.Headers.TryGetValues("X-Message-Id", out var values)
            ? values.FirstOrDefault()
            : null;
        return new NotificationDelivery(true, providerReference, null);
        }
    }
}
