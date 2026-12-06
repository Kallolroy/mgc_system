using System.Security.Claims;
using Mgc.Api.Data;
using Microsoft.Data.SqlClient;

namespace Mgc.Api;

public static class FinancialEndpoints
{
    public static void MapFinancialEndpoints(this WebApplication app)
    {
        var staff = app.MapGroup("/api").RequireAuthorization("Staff");

        staff.MapGet("/service-charges/rates", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT r.ServiceChargeRateId AS id, COALESCE(r.BuildingId, f.BuildingId) AS buildingId,
                    COALESCE(b.BuildingName, fb.BuildingName) AS buildingName,
                    r.FlatId AS flatId, f.FlatNumber AS flatNumber, r.EffectiveFrom AS effectiveFrom,
                    r.EffectiveTo AS effectiveTo, r.Amount AS amount, r.Description AS description
                FROM dbo.ServiceChargeRates AS r
                LEFT JOIN dbo.Buildings AS b ON b.BuildingId=r.BuildingId
                LEFT JOIN dbo.Flats AS f ON f.FlatId=r.FlatId
                LEFT JOIN dbo.Buildings AS fb ON fb.BuildingId=f.BuildingId
                ORDER BY r.EffectiveFrom DESC, r.ServiceChargeRateId DESC;
                """, ct))
            .WithName("ListServiceChargeRates")
            .WithSummary("List effective-dated service-charge rates.");

        staff.MapPost("/service-charges/rates", async Task<IResult> (
            ServiceChargeRateRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            var flatIds = request.FlatIds?.Where(id => id > 0).Distinct().ToArray() ?? [];
            if (flatIds.Length > 0 && request.FlatId is not null)
                throw new ArgumentException("Specify either FlatId or FlatIds, not both.");
            var targetFlatIds = request.FlatId is not null ? [request.FlatId.Value] : flatIds;
            ValidateRateScope(targetFlatIds.Length > 0 ? null : request.BuildingId,
                targetFlatIds.Length == 1 ? targetFlatIds[0] : null, request.EffectiveFrom, request.EffectiveTo);
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var targetIds = targetFlatIds.Length > 0 ? targetFlatIds : [0];
            long? lastId = null;
            foreach (var flatId in targetIds)
            {
                await using var command = new SqlCommand("""
                    INSERT INTO dbo.ServiceChargeRates
                        (BuildingId, FlatId, EffectiveFrom, EffectiveTo, Amount, Description)
                    OUTPUT INSERTED.ServiceChargeRateId
                    VALUES (@BuildingId, @FlatId, @From, @To, @Amount, @Description);
                    """, connection, transaction);
                command.Parameters.AddRange([
                    SqlDataAccess.P("@BuildingId", targetFlatIds.Length > 0 ? null : request.BuildingId),
                    SqlDataAccess.P("@FlatId", flatId == 0 ? null : flatId),
                    SqlDataAccess.P("@From", request.EffectiveFrom.ToDateTime(TimeOnly.MinValue)),
                    SqlDataAccess.P("@To", request.EffectiveTo?.ToDateTime(TimeOnly.MinValue)),
                    SqlDataAccess.Decimal("@Amount", request.Amount),
                    SqlDataAccess.Text("@Description", request.Description, 250)
                ]);
                lastId = Convert.ToInt64(await command.ExecuteScalarAsync(ct));
            }
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "ServiceChargeRates",
                lastId?.ToString() ?? "multiple", "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created("/api/service-charges/rates", new { ids = targetIds.Where(id => id != 0).ToArray(), id = lastId });
        })
        .WithName("CreateServiceChargeRate")
        .WithSummary("Create a service-charge rate for the association, a building, or a flat.");

        staff.MapPut("/service-charges/rates/{id:int}", async Task<IResult> (
            int id,
            ServiceChargeRateRequest request,
            ClaimsPrincipal user,
            SqlDataAccess db,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            var flatIds = request.FlatIds?.Where(flatId => flatId > 0).Distinct().ToArray() ?? [];
            if (flatIds.Length > 0 && request.FlatId is not null)
                throw new ArgumentException("Specify either FlatId or FlatIds, not both.");
            var flatIdsToApply = request.FlatId is not null ? [request.FlatId.Value] : flatIds;
            var flatId = flatIdsToApply.FirstOrDefault();
            ValidateRateScope(flatIdsToApply.Length > 0 ? null : request.BuildingId,
                flatIdsToApply.Length == 1 ? flatId : null, request.EffectiveFrom, request.EffectiveTo);

            var old = await CoreEndpoints.FindAsync(db,
                """
                SELECT r.ServiceChargeRateId AS id, r.BuildingId AS buildingId, r.FlatId AS flatId,
                    r.EffectiveFrom AS effectiveFrom, r.EffectiveTo AS effectiveTo,
                    r.Amount AS amount, r.Description AS description
                FROM dbo.ServiceChargeRates AS r
                WHERE r.ServiceChargeRateId=@Id;
                """,
                ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();

            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await CoreEndpoints.ExecuteAsync(connection, transaction,
                """
                UPDATE dbo.ServiceChargeRates SET BuildingId=@BuildingId, FlatId=@FlatId,
                    EffectiveFrom=@From, EffectiveTo=@To, Amount=@Amount, Description=@Description
                WHERE ServiceChargeRateId=@Id;
                """,
                ct,
                SqlDataAccess.P("@BuildingId", flatIdsToApply.Length > 0 ? null : request.BuildingId),
                SqlDataAccess.P("@FlatId", flatIdsToApply.Length > 0 ? flatId : null),
                SqlDataAccess.P("@From", request.EffectiveFrom.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@To", request.EffectiveTo?.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.Decimal("@Amount", request.Amount),
                SqlDataAccess.Text("@Description", request.Description, 250),
                SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "ServiceChargeRates", id.ToString(),
                "UPDATE", old, request, ct);
            var createdIds = new List<int>();
            foreach (var additionalFlatId in flatIdsToApply.Skip(1))
            {
                await using var insert = new SqlCommand("""
                    INSERT INTO dbo.ServiceChargeRates
                        (BuildingId, FlatId, EffectiveFrom, EffectiveTo, Amount, Description)
                    OUTPUT INSERTED.ServiceChargeRateId
                    VALUES (NULL, @FlatId, @From, @To, @Amount, @Description);
                    """, connection, transaction);
                insert.Parameters.AddRange([
                    SqlDataAccess.P("@FlatId", additionalFlatId),
                    SqlDataAccess.P("@From", request.EffectiveFrom.ToDateTime(TimeOnly.MinValue)),
                    SqlDataAccess.P("@To", request.EffectiveTo?.ToDateTime(TimeOnly.MinValue)),
                    SqlDataAccess.Decimal("@Amount", request.Amount),
                    SqlDataAccess.Text("@Description", request.Description, 250)
                ]);
                var createdId = Convert.ToInt32(await insert.ExecuteScalarAsync(ct));
                createdIds.Add(createdId);
                await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "ServiceChargeRates",
                    createdId.ToString(), "INSERT", null, new { request, flatId = additionalFlatId }, ct);
            }
            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { id, createdIds });
        })
        .WithName("UpdateServiceChargeRate")
        .WithSummary("Update an effective-dated service-charge rate.");

        staff.MapDelete("/service-charges/rates/{id:int}", async Task<IResult> (
            int id,
            ClaimsPrincipal user,
            SqlDataAccess db,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            var old = await CoreEndpoints.FindAsync(db,
                """
                SELECT r.ServiceChargeRateId AS id, r.BuildingId AS buildingId, r.FlatId AS flatId,
                    r.EffectiveFrom AS effectiveFrom, r.EffectiveTo AS effectiveTo,
                    r.Amount AS amount, r.Description AS description
                FROM dbo.ServiceChargeRates AS r
                WHERE r.ServiceChargeRateId=@Id;
                """,
                ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();

            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var usedCount = await CoreEndpoints.ExecuteScalarAsync(connection, transaction,
                "SELECT COUNT(*) FROM dbo.ServiceChargeBills WHERE ServiceChargeRateId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            if (usedCount != 0)
                throw new InvalidOperationException("This service-charge rate cannot be deleted because generated bills use it.");
            await CoreEndpoints.ExecuteAsync(connection, transaction,
                "DELETE FROM dbo.ServiceChargeRates WHERE ServiceChargeRateId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "ServiceChargeRates", id.ToString(),
                "DELETE", old, null, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        })
        .WithName("DeleteServiceChargeRate")
        .WithSummary("Delete a service-charge rate that is not used by generated bills.");

        staff.MapGet("/service-charges/bills", async (
            int? periodId,
            int? flatId,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT b.ServiceChargeBillId AS id, b.FlatId AS flatId, f.FlatNumber AS flatNumber,
                    b.BuildingId AS buildingId, b.PeriodName AS periodName,
                    b.BillingPeriodId AS periodId, b.AmountBilled AS amountBilled,
                    b.AmountPaid AS amountPaid, b.OutstandingAmount AS outstandingAmount
                FROM dbo.vw_ServiceChargeBalances AS b
                INNER JOIN dbo.Flats AS f ON f.FlatId=b.FlatId
                WHERE (@PeriodId IS NULL OR b.BillingPeriodId=@PeriodId)
                  AND (@FlatId IS NULL OR b.FlatId=@FlatId)
                ORDER BY b.BillingPeriodId DESC, b.BuildingId, b.FlatId;
                """, ct, null,
                SqlDataAccess.P("@PeriodId", periodId),
                SqlDataAccess.P("@FlatId", flatId)))
            .WithName("ListServiceChargeBills")
            .WithSummary("List service-charge bills, collections, and outstanding balances.");

        staff.MapPost("/service-charges/bills/generate", async Task<IResult> (
            int periodId,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);

            var periodCommand = new SqlCommand("""
                SELECT StartDate, IsClosed FROM dbo.BillingPeriods WITH (UPDLOCK, HOLDLOCK)
                WHERE BillingPeriodId=@PeriodId;
                """, connection, transaction);
            periodCommand.Parameters.AddWithValue("@PeriodId", periodId);
            DateTime periodStart;
            await using (var periodReader = await periodCommand.ExecuteReaderAsync(ct))
            {
                if (!await periodReader.ReadAsync(ct)) throw new KeyNotFoundException("Billing period was not found.");
                periodStart = periodReader.GetDateTime(0);
                if (periodReader.GetBoolean(1)) throw new InvalidOperationException("The billing period is closed.");
            }

            var flats = new List<(int FlatId, int BuildingId)>();
            await using (var flatsCommand = new SqlCommand("""
                SELECT f.FlatId, f.BuildingId
                FROM dbo.Flats AS f
                WHERE f.IsActive=1
                  AND NOT EXISTS (
                    SELECT 1 FROM dbo.ServiceChargeBills AS existing
                    WHERE existing.FlatId=f.FlatId AND existing.BillingPeriodId=@PeriodId)
                ORDER BY f.BuildingId, f.FlatNumber;
                """, connection, transaction))
            {
                flatsCommand.Parameters.AddWithValue("@PeriodId", periodId);
                await using var flatsReader = await flatsCommand.ExecuteReaderAsync(ct);
                while (await flatsReader.ReadAsync(ct))
                {
                    flats.Add((flatsReader.GetInt32(0), flatsReader.GetInt32(1)));
                }
            }

            var selected = new List<(int FlatId, int RateId, decimal Amount)>();
            var missing = new List<int>();
            foreach (var flat in flats)
            {
                await using var rateCommand = new SqlCommand("""
                    SELECT TOP (1) ServiceChargeRateId, Amount
                    FROM dbo.ServiceChargeRates
                    WHERE EffectiveFrom <= @EffectiveDate
                      AND (EffectiveTo IS NULL OR EffectiveTo >= @EffectiveDate)
                      AND (FlatId=@FlatId OR (FlatId IS NULL AND BuildingId=@BuildingId)
                           OR (FlatId IS NULL AND BuildingId IS NULL))
                    ORDER BY CASE WHEN FlatId=@FlatId THEN 0
                                  WHEN BuildingId=@BuildingId THEN 1 ELSE 2 END,
                             EffectiveFrom DESC, ServiceChargeRateId DESC;
                    """, connection, transaction);
                rateCommand.Parameters.AddRange([
                    SqlDataAccess.P("@EffectiveDate", periodStart),
                    SqlDataAccess.P("@FlatId", flat.FlatId),
                    SqlDataAccess.P("@BuildingId", flat.BuildingId)
                ]);
                await using var rateReader = await rateCommand.ExecuteReaderAsync(ct);
                if (await rateReader.ReadAsync(ct))
                    selected.Add((flat.FlatId, rateReader.GetInt32(0), rateReader.GetDecimal(1)));
                else
                    missing.Add(flat.FlatId);
            }

            if (missing.Count > 0)
            {
                throw new InvalidOperationException(
                    $"No effective service-charge rate exists for active flat IDs: {string.Join(", ", missing)}.");
            }

            foreach (var bill in selected)
            {
                await using var insert = new SqlCommand("""
                    INSERT INTO dbo.ServiceChargeBills
                        (FlatId, BillingPeriodId, ServiceChargeRateId, AmountBilled, IssuedByUserId)
                    OUTPUT INSERTED.ServiceChargeBillId
                    VALUES (@FlatId, @PeriodId, @RateId, @Amount, @UserId);
                    """, connection, transaction);
                insert.Parameters.AddRange([
                    SqlDataAccess.P("@FlatId", bill.FlatId),
                    SqlDataAccess.P("@PeriodId", periodId),
                    SqlDataAccess.P("@RateId", bill.RateId),
                    SqlDataAccess.Decimal("@Amount", bill.Amount),
                    SqlDataAccess.P("@UserId", CoreEndpoints.UserId(user))
                ]);
                var billId = Convert.ToInt64(await insert.ExecuteScalarAsync(ct));
                await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "ServiceChargeBills", billId.ToString(),
                    "INSERT", null, new { bill.FlatId, periodId, bill.RateId, bill.Amount }, ct);
            }

            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { periodId, billsCreated = selected.Count, billsAlreadyExisted = 0 });
        })
        .WithName("GenerateServiceChargeBills")
        .WithSummary("Generate once-per-flat service-charge bills using the effective flat, building, or association rate.");

        staff.MapGet("/service-charges/payments", async (
            int? periodId,
            int? flatId,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT le.LedgerEntryId AS id, le.FlatId AS flatId, f.FlatNumber AS flatNumber,
                    le.BillingPeriodId AS periodId, p.PeriodName AS periodName,
                    le.TransactionDate AS transactionDate, le.Amount AS amount,
                    le.ReceiptNumber AS receiptNumber, le.ReferenceNumber AS referenceNumber,
                    le.Remarks AS remarks, le.IsVoided AS isVoided
                FROM dbo.ServiceChargePayments AS sp
                INNER JOIN dbo.LedgerEntries AS le ON le.LedgerEntryId=sp.LedgerEntryId
                LEFT JOIN dbo.Flats AS f ON f.FlatId=le.FlatId
                LEFT JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId=le.BillingPeriodId
                WHERE (@PeriodId IS NULL OR le.BillingPeriodId=@PeriodId)
                  AND (@FlatId IS NULL OR le.FlatId=@FlatId)
                ORDER BY le.TransactionDate DESC, le.LedgerEntryId DESC;
                """, ct, null,
                SqlDataAccess.P("@PeriodId", periodId),
                SqlDataAccess.P("@FlatId", flatId)))
            .WithName("ListServiceChargePayments")
            .WithSummary("List service-charge receipts.");

        staff.MapPost("/service-charges/payments", async Task<IResult> (
            ServiceChargePaymentRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            var allocations = request.Allocations;
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await EnsureOpenPeriodAsync(connection, transaction, request.BillingPeriodId, ct);
            await EnsureReceiptCategoryAsync(connection, transaction, "Service charge", "INCOME", ct);

            var receipt = string.IsNullOrWhiteSpace(request.ReceiptNumber)
                ? ReceiptNumber("SC", request.TransactionDate)
                : request.ReceiptNumber.Trim();
            var categoryId = await GetCategoryIdAsync(connection, transaction, "Service charge", "INCOME", ct);
            var entryId = await InsertLedgerEntryAsync(connection, transaction,
                "INCOME", "SERVICE_CHARGE", request.TransactionDate, request.BillingPeriodId,
                categoryId, request.FlatId, null, "Service-charge collection", null, request.Amount,
                receipt, "SERVICE_CHARGE", request.ReferenceNumber, request.Remarks, CoreEndpoints.UserId(user), ct);
            var paymentId = await InsertIdAsync(connection, transaction, """
                INSERT INTO dbo.ServiceChargePayments (LedgerEntryId) OUTPUT INSERTED.ServiceChargePaymentId
                VALUES (@LedgerEntryId);
                """, ct, SqlDataAccess.P("@LedgerEntryId", entryId));

            var billAllocations = allocations is { Count: > 0 }
                ? allocations.Select(item => (item.BillId, item.Amount)).ToList()
                : await AllocateOldestServiceChargeAsync(connection, transaction, request.FlatId, request.Amount, ct);
            ValidateAllocationTotal(billAllocations, request.Amount);

            foreach (var allocation in billAllocations)
            {
                await ValidateBillAllocationAsync(connection, transaction, allocation.BillId, request.FlatId,
                    allocation.Amount, "ServiceChargeBills", "ServiceChargePaymentAllocations",
                    "ServiceChargeBillId", ct);
                await CoreEndpoints.ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.ServiceChargePaymentAllocations
                        (ServiceChargePaymentId, ServiceChargeBillId, AmountApplied)
                    VALUES (@PaymentId, @BillId, @Amount);
                    """, ct,
                    SqlDataAccess.P("@PaymentId", paymentId),
                    SqlDataAccess.P("@BillId", allocation.BillId),
                    SqlDataAccess.Decimal("@Amount", allocation.Amount));
            }

            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "LedgerEntries", entryId.ToString(),
                "INSERT", null, request with { ReceiptNumber = receipt }, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/service-charges/payments/{paymentId}",
                new { id = paymentId, ledgerEntryId = entryId, receiptNumber = receipt });
        })
        .WithName("RecordServiceChargePayment")
        .WithSummary("Record a service-charge payment, allocate it to bills, and issue a unique receipt.");

        staff.MapGet("/ledger", async (
            int? periodId,
            string? entryType,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT e.LedgerEntryId AS id, e.EntryType AS entryType, e.SourceType AS sourceType,
                    e.TransactionDate AS transactionDate, e.BillingPeriodId AS periodId,
                    p.PeriodName AS periodName, e.LedgerCategoryId AS categoryId,
                    c.CategoryName AS categoryName, e.FlatId AS flatId, f.FlatNumber AS flatNumber,
                    e.Description AS description, e.Counterparty AS counterparty, e.Amount AS amount,
                    e.ReceiptNumber AS receiptNumber, e.ReferenceNumber AS referenceNumber,
                    e.Remarks AS remarks, e.IsVoided AS isVoided
                FROM dbo.LedgerEntries AS e
                INNER JOIN dbo.LedgerCategories AS c ON c.LedgerCategoryId=e.LedgerCategoryId
                LEFT JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId=e.BillingPeriodId
                LEFT JOIN dbo.Flats AS f ON f.FlatId=e.FlatId
                WHERE (@PeriodId IS NULL OR e.BillingPeriodId=@PeriodId)
                  AND (@EntryType IS NULL OR e.EntryType=@EntryType)
                ORDER BY e.TransactionDate DESC, e.LedgerEntryId DESC;
                """, ct, null,
                SqlDataAccess.P("@PeriodId", periodId),
                SqlDataAccess.P("@EntryType", entryType)))
            .WithName("ListLedgerEntries")
            .WithSummary("List period-based income and expense entries.");

        staff.MapPost("/ledger", async Task<IResult> (
            LedgerEntryRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            ValidateLedgerEntry(request);
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await EnsureOpenPeriodAsync(connection, transaction, request.BillingPeriodId, ct);
            await EnsureCategoryTypeAsync(connection, transaction, request.LedgerCategoryId, request.EntryType, ct);
            var entryId = await InsertLedgerEntryAsync(connection, transaction,
                request.EntryType, request.SourceType, request.TransactionDate, request.BillingPeriodId,
                request.LedgerCategoryId, request.FlatId, null, request.Description, request.Counterparty,
                request.Amount, request.ReceiptNumber, request.ReceiptScope, request.ReferenceNumber,
                request.Remarks, CoreEndpoints.UserId(user), ct,
                request.ServiceStartDate, request.ServiceEndDate);
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "LedgerEntries", entryId.ToString(),
                "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/ledger/{entryId}", new { id = entryId });
        })
        .WithName("CreateLedgerEntry")
        .WithSummary("Record other income or an expense in the association ledger.");

        staff.MapPut("/ledger/{id:long}", async Task<IResult> (
            long id,
            LedgerEntryRequest request,
            ClaimsPrincipal user,
            SqlDataAccess db,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            ValidateLedgerEntry(request);
            var old = await CoreEndpoints.FindAsync(db, """
                SELECT LedgerEntryId AS id, EntryType AS entryType, SourceType AS sourceType,
                    TransactionDate AS transactionDate, BillingPeriodId AS periodId,
                    LedgerCategoryId AS categoryId, Description AS description, Amount AS amount,
                    IsVoided AS isVoided
                FROM dbo.LedgerEntries WHERE LedgerEntryId=@Id;
                """, ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            if (!string.Equals(old["SourceType"]?.ToString(), request.SourceType, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("A ledger record cannot be changed into another transaction type.");
            if (!string.Equals(request.SourceType, "OTHER_INCOME", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(request.SourceType, "EXPENSE", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Bill-payment ledger entries must be corrected by voiding and reposting the payment.");

            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await EnsureOpenPeriodAsync(connection, transaction, request.BillingPeriodId, ct);
            await EnsureCategoryTypeAsync(connection, transaction, request.LedgerCategoryId, request.EntryType, ct);
            await CoreEndpoints.ExecuteAsync(connection, transaction, """
                UPDATE dbo.LedgerEntries SET EntryType=@EntryType, TransactionDate=@Date,
                    BillingPeriodId=@PeriodId, LedgerCategoryId=@CategoryId, FlatId=@FlatId,
                    Description=@Description, Counterparty=@Counterparty, ServiceStartDate=@ServiceStart,
                    ServiceEndDate=@ServiceEnd, Amount=@Amount, ReceiptNumber=@Receipt,
                    ReceiptScope=@ReceiptScope, ReferenceNumber=@Reference, Remarks=@Remarks,
                    ModifiedAtUtc=SYSUTCDATETIME(), ModifiedByUserId=@UserId
                WHERE LedgerEntryId=@Id AND IsVoided=0;
                """, ct,
                SqlDataAccess.P("@Id", id),
                SqlDataAccess.P("@EntryType", request.EntryType),
                SqlDataAccess.P("@Date", request.TransactionDate.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@PeriodId", request.BillingPeriodId),
                SqlDataAccess.P("@CategoryId", request.LedgerCategoryId),
                SqlDataAccess.P("@FlatId", request.FlatId),
                SqlDataAccess.Text("@Description", request.Description.Trim(), 500),
                SqlDataAccess.Text("@Counterparty", request.Counterparty, 200),
                SqlDataAccess.P("@ServiceStart", request.ServiceStartDate?.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@ServiceEnd", request.ServiceEndDate?.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.Decimal("@Amount", request.Amount),
                SqlDataAccess.Text("@Receipt", request.ReceiptNumber, 50),
                SqlDataAccess.Text("@ReceiptScope", request.ReceiptScope, 50),
                SqlDataAccess.Text("@Reference", request.ReferenceNumber, 100),
                SqlDataAccess.Text("@Remarks", request.Remarks, 1000),
                SqlDataAccess.P("@UserId", CoreEndpoints.UserId(user)));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "LedgerEntries", id.ToString(),
                "UPDATE", old, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { id });
        })
        .WithName("UpdateLedgerEntry")
        .WithSummary("Correct a standalone income or expense ledger entry with an audit record.");

        staff.MapDelete("/ledger/{id:long}", async Task<IResult> (
            long id,
            ClaimsPrincipal user,
            SqlDataAccess db,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            if (!user.IsInRole("AssociationAdministrator"))
                return TypedResults.Forbid();
            var old = await CoreEndpoints.FindAsync(db,
                "SELECT LedgerEntryId AS id, EntryType AS entryType, SourceType AS sourceType, Amount AS amount, IsVoided AS isVoided FROM dbo.LedgerEntries WHERE LedgerEntryId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            if (Equals(old["isVoided"], true)) throw new InvalidOperationException("Ledger entry is already voided.");

            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await CoreEndpoints.ExecuteAsync(connection, transaction, """
                UPDATE dbo.LedgerEntries
                SET IsVoided=1, VoidedAtUtc=SYSUTCDATETIME(), VoidedByUserId=@UserId,
                    ModifiedAtUtc=SYSUTCDATETIME(), ModifiedByUserId=@UserId
                WHERE LedgerEntryId=@Id AND IsVoided=0;
                """, ct,
                SqlDataAccess.P("@Id", id),
                SqlDataAccess.P("@UserId", CoreEndpoints.UserId(user)));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "LedgerEntries", id.ToString(),
                "VOID", old, new { isVoided = true }, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        })
        .RequireAuthorization("Administrator")
        .WithName("VoidLedgerEntry")
        .WithSummary("Void a financial ledger entry without deleting its history.");

        staff.MapGet("/reports/financial", async Task<IResult> (int periodId, SqlDataAccess db, CancellationToken ct) =>
        {
            var rows = await db.QueryAsync("""
                SELECT s.BillingPeriodId AS periodId, s.PeriodName AS periodName,
                    s.StartDate AS startDate, s.EndDate AS endDate,
                    s.OpeningBalance AS openingBalance, s.TotalIncome AS totalIncome,
                    s.TotalExpenditure AS totalExpenses, s.ClosingBalance AS closingBalance
                FROM dbo.vw_PeriodFinancialSummary AS s WHERE s.BillingPeriodId=@PeriodId;
                """, ct, null, SqlDataAccess.P("@PeriodId", periodId));
            return rows.Count == 0 ? TypedResults.NotFound() : TypedResults.Ok(rows[0]);
        })
        .WithName("FinancialReport")
        .WithSummary("View opening balance, income, expenses, and calculated closing balance.");
    }

    internal static async Task EnsureOpenPeriodAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int periodId,
        CancellationToken ct)
    {
        await using var command = new SqlCommand(
            "SELECT IsClosed FROM dbo.BillingPeriods WHERE BillingPeriodId=@Id;", connection, transaction);
        command.Parameters.AddWithValue("@Id", periodId);
        var value = await command.ExecuteScalarAsync(ct);
        if (value is null) throw new KeyNotFoundException("Billing period was not found.");
        if (Convert.ToBoolean(value)) throw new InvalidOperationException("The billing period is closed.");
    }

    private static void ValidateRateScope(int? buildingId, int? flatId, DateOnly start, DateOnly? end)
    {
        if (buildingId is not null && flatId is not null)
            throw new ArgumentException("A service-charge rate applies to the whole association, one building, or one flat.");
        if (end < start) throw new ArgumentException("Rate end date cannot be before its effective start date.");
    }

    private static void ValidateLedgerEntry(LedgerEntryRequest request)
    {
        if ((request.EntryType == "INCOME" && request.SourceType != "OTHER_INCOME")
            || (request.EntryType == "EXPENSE" && request.SourceType != "EXPENSE"))
            throw new ArgumentException("General ledger entries must use OTHER_INCOME/INCOME or EXPENSE/EXPENSE.");
        if (request.ServiceEndDate < request.ServiceStartDate)
            throw new ArgumentException("Service end date cannot be before service start date.");
    }

    private static async Task EnsureCategoryTypeAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int categoryId,
        string entryType,
        CancellationToken ct)
    {
        await using var command = new SqlCommand("""
            SELECT COUNT(*) FROM dbo.LedgerCategories
            WHERE LedgerCategoryId=@Id AND EntryType=@EntryType AND IsActive=1;
            """, connection, transaction);
        command.Parameters.AddRange([
            SqlDataAccess.P("@Id", categoryId),
            SqlDataAccess.P("@EntryType", entryType)
        ]);
        if (Convert.ToInt32(await command.ExecuteScalarAsync(ct)) == 0)
            throw new ArgumentException("Selected ledger category is inactive or has the wrong entry type.");
    }

    internal static async Task EnsureReceiptCategoryAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string name,
        string type,
        CancellationToken ct)
    {
        await using var command = new SqlCommand("""
            IF NOT EXISTS (SELECT 1 FROM dbo.LedgerCategories WITH (UPDLOCK, HOLDLOCK)
                           WHERE CategoryName=@Name AND EntryType=@Type)
                INSERT INTO dbo.LedgerCategories (CategoryName, EntryType) VALUES (@Name, @Type);
            """, connection, transaction);
        command.Parameters.AddRange([
            SqlDataAccess.Text("@Name", name, 100),
            SqlDataAccess.P("@Type", type)
        ]);
        await command.ExecuteNonQueryAsync(ct);
    }

    internal static async Task<int> GetCategoryIdAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string name,
        string type,
        CancellationToken ct)
    {
        await using var command = new SqlCommand("""
            SELECT LedgerCategoryId FROM dbo.LedgerCategories
            WHERE CategoryName=@Name AND EntryType=@Type;
            """, connection, transaction);
        command.Parameters.AddRange([
            SqlDataAccess.Text("@Name", name, 100),
            SqlDataAccess.P("@Type", type)
        ]);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }

    internal static async Task<long> InsertLedgerEntryAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string entryType,
        string sourceType,
        DateOnly transactionDate,
        int periodId,
        int categoryId,
        int? flatId,
        int? staffId,
        string description,
        string? counterparty,
        decimal amount,
        string? receiptNumber,
        string receiptScope,
        string? referenceNumber,
        string? remarks,
        int userId,
        CancellationToken ct,
        DateOnly? serviceStart = null,
        DateOnly? serviceEnd = null)
    {
        await using var command = new SqlCommand("""
            INSERT INTO dbo.LedgerEntries
                (EntryType, SourceType, TransactionDate, BillingPeriodId, LedgerCategoryId, FlatId,
                 StaffId, Description, Counterparty, ServiceStartDate, ServiceEndDate, Amount,
                 ReceiptNumber, ReceiptScope, ReferenceNumber, Remarks, CreatedByUserId)
            OUTPUT INSERTED.LedgerEntryId
            VALUES
                (@EntryType, @SourceType, @Date, @PeriodId, @CategoryId, @FlatId,
                 @StaffId, @Description, @Counterparty, @ServiceStart, @ServiceEnd, @Amount,
                 @Receipt, @ReceiptScope, @Reference, @Remarks, @UserId);
            """, connection, transaction);
        command.Parameters.AddRange([
            SqlDataAccess.P("@EntryType", entryType),
            SqlDataAccess.P("@SourceType", sourceType),
            SqlDataAccess.P("@Date", transactionDate.ToDateTime(TimeOnly.MinValue)),
            SqlDataAccess.P("@PeriodId", periodId),
            SqlDataAccess.P("@CategoryId", categoryId),
            SqlDataAccess.P("@FlatId", flatId),
            SqlDataAccess.P("@StaffId", staffId),
            SqlDataAccess.Text("@Description", description, 500),
            SqlDataAccess.Text("@Counterparty", counterparty, 200),
            SqlDataAccess.P("@ServiceStart", serviceStart?.ToDateTime(TimeOnly.MinValue)),
            SqlDataAccess.P("@ServiceEnd", serviceEnd?.ToDateTime(TimeOnly.MinValue)),
            SqlDataAccess.Decimal("@Amount", amount),
            SqlDataAccess.Text("@Receipt", receiptNumber, 50),
            SqlDataAccess.Text("@ReceiptScope", receiptScope, 50),
            SqlDataAccess.Text("@Reference", referenceNumber, 100),
            SqlDataAccess.Text("@Remarks", remarks, 1000),
            SqlDataAccess.P("@UserId", userId)
        ]);
        return Convert.ToInt64(await command.ExecuteScalarAsync(ct));
    }

    private static async Task<long> InsertIdAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string sql,
        CancellationToken ct,
        params SqlParameter[] parameters)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.AddRange(parameters);
        return Convert.ToInt64(await command.ExecuteScalarAsync(ct));
    }

    internal static async Task<List<(long BillId, decimal Amount)>> AllocateOldestServiceChargeAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int flatId,
        decimal payment,
        CancellationToken ct)
    {
        var allocations = new List<(long BillId, decimal Amount)>();
        await using var command = new SqlCommand("""
            SELECT b.ServiceChargeBillId, b.OutstandingAmount
            FROM dbo.vw_ServiceChargeBalances AS b
            INNER JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId=b.BillingPeriodId
            WHERE b.FlatId=@FlatId AND b.OutstandingAmount > 0
            ORDER BY p.StartDate, b.ServiceChargeBillId;
            """, connection, transaction);
        command.Parameters.AddWithValue("@FlatId", flatId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var remaining = payment;
        while (remaining > 0 && await reader.ReadAsync(ct))
        {
            var due = reader.GetDecimal(1);
            var applied = Math.Min(remaining, due);
            allocations.Add((reader.GetInt64(0), applied));
            remaining -= applied;
        }

        if (remaining > 0)
            throw new ArgumentException("Payment exceeds the flat's outstanding service-charge bills.");
        return allocations;
    }

    internal static void ValidateAllocationTotal(
        IReadOnlyList<(long BillId, decimal Amount)> allocations,
        decimal paymentAmount)
    {
        if (allocations.Count == 0 || allocations.Any(item => item.Amount <= 0))
            throw new ArgumentException("Payment must be allocated to at least one bill using positive amounts.");
        if (allocations.Sum(item => item.Amount) != paymentAmount)
            throw new ArgumentException("Allocation amounts must equal the recorded payment amount.");
        if (allocations.Select(item => item.BillId).Distinct().Count() != allocations.Count)
            throw new ArgumentException("Each bill may appear only once in a payment allocation.");
    }

    internal static async Task ValidateBillAllocationAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long billId,
        int flatId,
        decimal amount,
        string billTable,
        string allocationTable,
        string billKey,
        CancellationToken ct)
    {
        var query = billTable == "GasBills"
            ? $"""
              SELECT b.FlatId, b.TotalAmount - COALESCE(SUM(CASE WHEN le.IsVoided=0 THEN a.AmountApplied ELSE 0 END), 0)
              FROM dbo.{billTable} AS b WITH (UPDLOCK, HOLDLOCK)
              LEFT JOIN dbo.GasPaymentAllocations AS a ON a.GasBillId=b.GasBillId
              LEFT JOIN dbo.GasPayments AS p ON p.GasPaymentId=a.GasPaymentId
              LEFT JOIN dbo.LedgerEntries AS le ON le.LedgerEntryId=p.LedgerEntryId
              WHERE b.GasBillId=@BillId GROUP BY b.FlatId, b.TotalAmount;
              """
            : $"""
              SELECT b.FlatId, b.AmountBilled - COALESCE(SUM(CASE WHEN le.IsVoided=0 THEN a.AmountApplied ELSE 0 END), 0)
              FROM dbo.{billTable} AS b WITH (UPDLOCK, HOLDLOCK)
              LEFT JOIN dbo.{allocationTable} AS a ON a.{billKey}=b.ServiceChargeBillId
              LEFT JOIN dbo.ServiceChargePayments AS p ON p.ServiceChargePaymentId=a.ServiceChargePaymentId
              LEFT JOIN dbo.LedgerEntries AS le ON le.LedgerEntryId=p.LedgerEntryId
              WHERE b.ServiceChargeBillId=@BillId GROUP BY b.FlatId, b.AmountBilled;
              """;
        await using var command = new SqlCommand(query, connection, transaction);
        command.Parameters.AddWithValue("@BillId", billId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            throw new ArgumentException($"Bill {billId} was not found.");
        if (reader.GetInt32(0) != flatId)
            throw new ArgumentException("A payment may only be allocated to bills belonging to the selected flat.");
        if (amount > reader.GetDecimal(1))
            throw new ArgumentException($"Allocation for bill {billId} exceeds its outstanding amount.");
    }

    internal static string ReceiptNumber(string prefix, DateOnly date) =>
        $"{prefix}-{date:yyyyMMdd}-{Guid.NewGuid():N}"[..(prefix.Length + 18)].ToUpperInvariant();
}
