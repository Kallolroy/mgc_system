using System.Security.Claims;
using Mgc.Api.Data;
using Mgc.Api.Notifications;
using Microsoft.Data.SqlClient;

namespace Mgc.Api;

public static class NotificationEndpoints
{
    public static void MapNotificationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/notifications")
            .RequireAuthorization("Staff")
            .WithTags("Notifications");

        group.MapGet("", async (
            int? flatId,
            int? periodId,
            string? status,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT n.NotificationLogId AS id, n.FlatId AS flatId, f.FlatNumber AS flatNumber,
                    n.BillingPeriodId AS periodId, n.Channel AS channel, n.Recipient AS recipient,
                    n.MessageType AS messageType, n.MessageText AS message,
                    n.DeliveryStatus AS deliveryStatus, n.ProviderReference AS providerReference,
                    n.FailureReason AS failureReason, n.SentAtUtc AS sentAt, n.CreatedAtUtc AS createdAt
                FROM dbo.NotificationLogs AS n
                LEFT JOIN dbo.Flats AS f ON f.FlatId=n.FlatId
                WHERE (@FlatId IS NULL OR n.FlatId=@FlatId)
                  AND (@PeriodId IS NULL OR n.BillingPeriodId=@PeriodId)
                  AND (@Status IS NULL OR n.DeliveryStatus=@Status)
                ORDER BY n.CreatedAtUtc DESC;
                """, ct, null,
                SqlDataAccess.P("@FlatId", flatId),
                SqlDataAccess.P("@PeriodId", periodId),
                SqlDataAccess.P("@Status", status)))
            .WithName("ListNotifications")
            .WithSummary("View notification history and delivery failures.");

        group.MapPost("", async Task<IResult> (
            SendNotificationRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            INotificationSender sender,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            if (request.MessageType is not ("SERVICE_CHARGE" or "GAS_BILL"))
                throw new ArgumentException("MessageType must be SERVICE_CHARGE or GAS_BILL.");

            var userId = CoreEndpoints.UserId(user);
            await using var connection = await connections.OpenConnectionAsync(ct);
            string recipient;
            string flatNumber;
            string periodName;
            decimal amountDue;
            int periodId;
            int? contactId;
            await using (var details = new SqlCommand(request.MessageType == "SERVICE_CHARGE"
                ? """
                  SELECT TOP (1) f.FlatNumber, p.BillingPeriodId, p.PeriodName,
                      balance.OutstandingAmount, c.ContactId, c.Phone, c.Email
                  FROM dbo.vw_ServiceChargeBalances AS balance
                  INNER JOIN dbo.Flats AS f ON f.FlatId=balance.FlatId
                  INNER JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId=balance.BillingPeriodId
                  OUTER APPLY (
                    SELECT TOP (1) c.ContactId, c.Phone, c.Email
                    FROM dbo.FlatContacts AS fc
                    INNER JOIN dbo.Contacts AS c ON c.ContactId=fc.ContactId
                    WHERE fc.FlatId=f.FlatId AND fc.StartDate<=GETDATE()
                      AND (fc.EndDate IS NULL OR fc.EndDate>=GETDATE()) AND c.IsActive=1
                    ORDER BY fc.IsPrimary DESC, fc.StartDate DESC
                  ) AS c
                  WHERE f.FlatId=@FlatId AND (@PeriodId IS NULL OR p.BillingPeriodId=@PeriodId)
                  ORDER BY p.EndDate DESC;
                  """
                : """
                  SELECT TOP (1) f.FlatNumber, p.BillingPeriodId, p.PeriodName,
                      balance.OutstandingAmount, c.ContactId, c.Phone, c.Email
                  FROM dbo.vw_GasBillBalances AS balance
                  INNER JOIN dbo.Flats AS f ON f.FlatId=balance.FlatId
                  INNER JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId=balance.BillingPeriodId
                  OUTER APPLY (
                    SELECT TOP (1) c.ContactId, c.Phone, c.Email
                    FROM dbo.FlatContacts AS fc
                    INNER JOIN dbo.Contacts AS c ON c.ContactId=fc.ContactId
                    WHERE fc.FlatId=f.FlatId AND fc.StartDate<=GETDATE()
                      AND (fc.EndDate IS NULL OR fc.EndDate>=GETDATE()) AND c.IsActive=1
                    ORDER BY fc.IsPrimary DESC, fc.StartDate DESC
                  ) AS c
                  WHERE f.FlatId=@FlatId AND (@PeriodId IS NULL OR p.BillingPeriodId=@PeriodId)
                  ORDER BY p.EndDate DESC;
                  """, connection))
            {
                details.Parameters.AddRange([
                    SqlDataAccess.P("@FlatId", request.FlatId),
                    SqlDataAccess.P("@PeriodId", request.BillingPeriodId)
                ]);
                await using var reader = await details.ExecuteReaderAsync(ct);
                if (!await reader.ReadAsync(ct))
                    throw new KeyNotFoundException("No matching bill was found for this flat and period.");
                flatNumber = reader.GetString(0);
                periodId = reader.GetInt32(1);
                periodName = reader.GetString(2);
                amountDue = reader.GetDecimal(3);
                contactId = reader.IsDBNull(4) ? null : reader.GetInt32(4);
                var contact = request.Channel == "SMS" ? 5 : 6;
                recipient = reader.IsDBNull(contact) ? "" : reader.GetString(contact);
            }

            if (string.IsNullOrWhiteSpace(recipient))
                throw new InvalidOperationException($"No {request.Channel} contact is available for flat {flatNumber}.");

            var message = request.MessageType == "SERVICE_CHARGE"
                ? $"MGC {periodName} service-charge reminder for flat {flatNumber}. Outstanding balance: Tk {amountDue:N2}."
                : $"MGC {periodName} gas-bill reminder for flat {flatNumber}. Outstanding balance: Tk {amountDue:N2}.";

            long notificationId;
            await using (var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct))
            {
                await using var insert = new SqlCommand("""
                    INSERT INTO dbo.NotificationLogs
                        (FlatId, ContactId, BillingPeriodId, Channel, Recipient, MessageType, MessageText,
                         DeliveryStatus, CreatedByUserId)
                    OUTPUT INSERTED.NotificationLogId
                    VALUES (@FlatId, @ContactId, @PeriodId, @Channel, @Recipient, @MessageType, @MessageText,
                         'PENDING', @UserId);
                    """, connection, transaction);
                insert.Parameters.AddRange([
                    SqlDataAccess.P("@FlatId", request.FlatId),
                    SqlDataAccess.P("@ContactId", contactId),
                    SqlDataAccess.P("@PeriodId", periodId),
                    SqlDataAccess.P("@Channel", request.Channel),
                    SqlDataAccess.Text("@Recipient", recipient, 254),
                    SqlDataAccess.Text("@MessageType", request.MessageType, 50),
                    new SqlParameter("@MessageText", System.Data.SqlDbType.NVarChar, -1) { Value = message },
                    SqlDataAccess.P("@UserId", userId)
                ]);
                notificationId = Convert.ToInt64(await insert.ExecuteScalarAsync(ct));
                await audit.RecordAsync(transaction, userId, "NotificationLogs", notificationId.ToString(),
                    "INSERT", null, new { request.FlatId, periodId, request.Channel, request.MessageType, recipient }, ct);
                await transaction.CommitAsync(ct);
            }

            var delivery = await sender.SendAsync(request.Channel, recipient, message, ct);
            var status = delivery.Delivered ? "SENT" : "FAILED";
            await using (var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct))
            {
                await CoreEndpoints.ExecuteAsync(connection, transaction, """
                UPDATE dbo.NotificationLogs
                SET DeliveryStatus=@Status, ProviderReference=@ProviderReference,
                    FailureReason=@FailureReason,
                    SentAtUtc=CASE WHEN @Status='SENT' THEN SYSUTCDATETIME() ELSE NULL END
                WHERE NotificationLogId=@Id;
                """, ct,
                SqlDataAccess.P("@Status", status),
                SqlDataAccess.Text("@ProviderReference", delivery.ProviderReference, 150),
                SqlDataAccess.Text("@FailureReason", delivery.FailureReason, 1000),
                SqlDataAccess.P("@Id", notificationId));
                await audit.RecordAsync(transaction, userId, "NotificationLogs", notificationId.ToString(),
                    "UPDATE",
                    new { deliveryStatus = "PENDING" },
                    new { deliveryStatus = status, failureReason = delivery.FailureReason }, ct);
                await transaction.CommitAsync(ct);
            }

            return TypedResults.Ok(new
            {
                id = notificationId,
                deliveryStatus = status,
                failureReason = delivery.FailureReason,
                recipient,
                periodName
            });
        })
        .RequireAuthorization("AdministratorOrAccounts")
        .WithName("SendNotification")
        .WithSummary("Send and log a service-charge or gas-bill reminder through the configured provider.");
    }
}
