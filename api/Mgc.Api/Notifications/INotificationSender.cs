namespace Mgc.Api.Notifications;

public interface INotificationSender
{
    Task<NotificationDelivery> SendAsync(
        string channel,
        string recipient,
        string message,
        CancellationToken cancellationToken);
}

public sealed record NotificationDelivery(bool Delivered, string? ProviderReference, string? FailureReason);
