using System.Security.Claims;
using Mgc.Api.Data;
using Microsoft.Data.SqlClient;

namespace Mgc.Api;

public static class GasEndpoints
{
    public static void MapGasEndpoints(this WebApplication app)
    {
        var staff = app.MapGroup("/api/gas").RequireAuthorization("Staff");

        staff.MapGet("/meters", async (int? flatId, SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT m.GasMeterId AS id, m.FlatId AS flatId, f.FlatNumber AS flatNumber,
                    b.BuildingName AS buildingName, m.MeterNumber AS meterNumber,
                    m.ActiveFrom AS activeFrom, m.ActiveTo AS activeTo, m.IsActive AS isActive
                FROM dbo.GasMeters AS m
                INNER JOIN dbo.Flats AS f ON f.FlatId=m.FlatId
                INNER JOIN dbo.Buildings AS b ON b.BuildingId=f.BuildingId
                WHERE @FlatId IS NULL OR m.FlatId=@FlatId
                ORDER BY b.BuildingName, f.FlatNumber, m.ActiveFrom DESC;
                """, ct, null, SqlDataAccess.P("@FlatId", flatId)))
            .WithName("ListGasMeters")
            .WithSummary("List gas meters and their assigned flats.");

        staff.MapPost("/meters", async Task<IResult> (
            GasMeterRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            if (request.ActiveTo < request.ActiveFrom)
                throw new ArgumentException("Meter active-to date cannot be before active-from date.");

            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await using (var overlap = new SqlCommand("""
                SELECT COUNT(*) FROM dbo.GasMeters WITH (UPDLOCK, HOLDLOCK)
                WHERE FlatId=@FlatId AND IsActive=1
                  AND (@ActiveTo IS NULL OR ActiveFrom <= @ActiveTo)
                  AND (ActiveTo IS NULL OR ActiveTo >= @ActiveFrom);
                """, connection, transaction))
            {
                overlap.Parameters.AddRange([
                    SqlDataAccess.P("@FlatId", request.FlatId),
                    SqlDataAccess.P("@ActiveFrom", request.ActiveFrom.ToDateTime(TimeOnly.MinValue)),
                    SqlDataAccess.P("@ActiveTo", request.ActiveTo?.ToDateTime(TimeOnly.MinValue))
                ]);
                if (Convert.ToInt32(await overlap.ExecuteScalarAsync(ct)) != 0)
                    throw new InvalidOperationException("The flat already has a gas meter active during these dates.");
            }

            await using var command = new SqlCommand("""
                INSERT INTO dbo.GasMeters (FlatId, MeterNumber, ActiveFrom, ActiveTo, IsActive)
                OUTPUT INSERTED.GasMeterId
                VALUES (@FlatId, @MeterNumber, @ActiveFrom, @ActiveTo, @IsActive);
                """, connection, transaction);
            command.Parameters.AddRange([
                SqlDataAccess.P("@FlatId", request.FlatId),
                SqlDataAccess.Text("@MeterNumber", request.MeterNumber.Trim(), 50),
                SqlDataAccess.P("@ActiveFrom", request.ActiveFrom.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@ActiveTo", request.ActiveTo?.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@IsActive", request.IsActive)
            ]);
            var id = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "GasMeters", id.ToString(),
                "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/gas/meters/{id}", new { id });
        })
        .WithName("CreateGasMeter")
        .WithSummary("Assign a unique gas meter to a flat.");

        staff.MapDelete("/meters/{id:int}", async Task<IResult> (
            int id, ClaimsPrincipal user, ISqlConnectionFactory connections, SqlDataAccess db,
            IAuditLogService audit, CancellationToken ct) =>
        {
            var old = await CoreEndpoints.FindAsync(db,
                "SELECT GasMeterId AS id, MeterNumber AS meterNumber, FlatId AS flatId FROM dbo.GasMeters WHERE GasMeterId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var dependent = await CoreEndpoints.ExecuteScalarAsync(connection, transaction, """
                SELECT (SELECT COUNT(*) FROM dbo.GasReadings WHERE GasMeterId=@Id)
                     + (SELECT COUNT(*) FROM dbo.GasBills WHERE GasMeterId=@Id);
                """, ct, SqlDataAccess.P("@Id", id));
            if (dependent != 0)
                throw new InvalidOperationException("This gas meter cannot be deleted because readings or bills depend on it.");
            await CoreEndpoints.ExecuteAsync(connection, transaction,
                "DELETE FROM dbo.GasMeters WHERE GasMeterId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "GasMeters", id.ToString(),
                "DELETE", old, null, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        });

        staff.MapGet("/meters/{meterId:int}/readings", async (
            int meterId,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT GasReadingId AS id, GasMeterId AS meterId, ReadingDate AS readingDate,
                    ReadingValue AS readingValue, IsFlaggedForReview AS isFlaggedForReview,
                    ReviewNote AS reviewNote, Remarks AS remarks, RecordedAtUtc AS recordedAt
                FROM dbo.GasReadings WHERE GasMeterId=@MeterId ORDER BY ReadingDate DESC;
                """, ct, null, SqlDataAccess.P("@MeterId", meterId)))
            .WithName("ListGasReadings")
            .WithSummary("List meter readings and review flags.");

        staff.MapGet("/readings", async (int? meterId, SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT r.GasReadingId AS id, r.GasMeterId AS meterId, m.MeterNumber AS meterNumber,
                    m.FlatId AS flatId, f.FlatNumber AS flatNumber, r.ReadingDate AS readingDate,
                    r.ReadingValue AS readingValue, r.IsFlaggedForReview AS isFlaggedForReview,
                    r.ReviewNote AS reviewNote, r.Remarks AS remarks
                FROM dbo.GasReadings AS r
                INNER JOIN dbo.GasMeters AS m ON m.GasMeterId=r.GasMeterId
                INNER JOIN dbo.Flats AS f ON f.FlatId=m.FlatId
                WHERE @MeterId IS NULL OR r.GasMeterId=@MeterId
                ORDER BY r.ReadingDate DESC, f.FlatNumber;
                """, ct, null, SqlDataAccess.P("@MeterId", meterId)))
            .WithName("ListAllGasReadings")
            .WithSummary("List readings across gas meters.");

        staff.MapPost("/readings", async Task<IResult> (
            GasReadingRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
            await RecordReadingAsync(request.MeterId, request, user, connections, audit, ct))
        .WithName("RecordGasReadingFromForm")
        .WithSummary("Record a gas reading and flag a decrease from the prior reading for review.");

        staff.MapPost("/meters/{meterId:int}/readings", async Task<IResult> (
            int meterId,
            GasReadingRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
            await RecordReadingAsync(meterId, request, user, connections, audit, ct))
        .WithName("RecordGasReading")
        .WithSummary("Record a gas reading and flag a decrease from the prior reading for review.");

        staff.MapGet("/rates", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT GasBillingRateId AS id, EffectiveFrom AS effectiveFrom, EffectiveTo AS effectiveTo,
                    UnitPrice AS unitPrice, SystemLossPercent AS systemLossPercent, Description AS description
                FROM dbo.GasBillingRates ORDER BY EffectiveFrom DESC;
                """, ct))
            .WithName("ListGasRates")
            .WithSummary("List effective-dated gas unit prices and loss percentages.");

        staff.MapPost("/rates", async Task<IResult> (
            GasBillingRateRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            if (request.EffectiveTo < request.EffectiveFrom)
                throw new ArgumentException("Gas rate end date cannot be before its effective start date.");
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await using (var overlap = new SqlCommand("""
                SELECT COUNT(*) FROM dbo.GasBillingRates WITH (UPDLOCK, HOLDLOCK)
                WHERE (@EndDate IS NULL OR EffectiveFrom <= @EndDate)
                  AND (EffectiveTo IS NULL OR EffectiveTo >= @StartDate);
                """, connection, transaction))
            {
                overlap.Parameters.AddRange([
                    SqlDataAccess.P("@StartDate", request.EffectiveFrom.ToDateTime(TimeOnly.MinValue)),
                    SqlDataAccess.P("@EndDate", request.EffectiveTo?.ToDateTime(TimeOnly.MinValue))
                ]);
                if (Convert.ToInt32(await overlap.ExecuteScalarAsync(ct)) != 0)
                    throw new InvalidOperationException("Gas billing rate effective dates cannot overlap.");
            }

            await using var command = new SqlCommand("""
                INSERT INTO dbo.GasBillingRates
                    (EffectiveFrom, EffectiveTo, UnitPrice, SystemLossPercent, Description)
                OUTPUT INSERTED.GasBillingRateId
                VALUES (@From, @To, @UnitPrice, @Percent, @Description);
                """, connection, transaction);
            command.Parameters.AddRange([
                SqlDataAccess.P("@From", request.EffectiveFrom.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@To", request.EffectiveTo?.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.Decimal("@UnitPrice", request.UnitPrice),
                SqlDataAccess.Decimal("@Percent", request.SystemLossPercent, 9, 4),
                SqlDataAccess.Text("@Description", request.Description, 250)
            ]);
            var id = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "GasBillingRates", id.ToString(),
                "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/gas/rates/{id}", new { id });
        })
        .WithName("CreateGasRate")
        .WithSummary("Create a gas tariff rate; overlapping effective dates are rejected.");

        staff.MapGet("/bills", async (
            int? periodId,
            int? flatId,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT b.GasBillId AS id, b.FlatId AS flatId, f.FlatNumber AS flatNumber,
                    b.BuildingId AS buildingId, b.BillingPeriodId AS periodId, b.PeriodName AS periodName,
                    b.PreviousReading AS previousReading, b.CurrentReading AS currentReading,
                    b.ConsumptionM3 AS consumptionM3, b.UnitPrice AS unitPrice,
                    b.SystemLossPercent AS systemLossPercent, b.GasCharge AS gasCharge,
                    b.SystemLossCharge AS additionalCharge, b.TotalAmount AS totalAmount,
                    b.AmountPaid AS amountPaid, b.OutstandingAmount AS outstandingAmount
                FROM dbo.vw_GasBillBalances AS b
                INNER JOIN dbo.Flats AS f ON f.FlatId=b.FlatId
                WHERE (@PeriodId IS NULL OR b.BillingPeriodId=@PeriodId)
                  AND (@FlatId IS NULL OR b.FlatId=@FlatId)
                ORDER BY b.BillingPeriodId DESC, b.BuildingId, b.FlatId;
                """, ct, null,
                SqlDataAccess.P("@PeriodId", periodId),
                SqlDataAccess.P("@FlatId", flatId)))
            .WithName("ListGasBills")
            .WithSummary("List gas bill calculations, reading consumption, and payment balances.");

        staff.MapPost("/bills/generate", async Task<IResult> (
            int periodId,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await FinancialEndpoints.EnsureOpenPeriodAsync(connection, transaction, periodId, ct);
            await using var periodCommand = new SqlCommand("""
                SELECT StartDate, EndDate FROM dbo.BillingPeriods WHERE BillingPeriodId=@Id;
                """, connection, transaction);
            periodCommand.Parameters.AddWithValue("@Id", periodId);
            DateTime periodStart;
            DateTime periodEnd;
            await using (var reader = await periodCommand.ExecuteReaderAsync(ct))
            {
                if (!await reader.ReadAsync(ct)) throw new KeyNotFoundException("Billing period was not found.");
                periodStart = reader.GetDateTime(0);
                periodEnd = reader.GetDateTime(1);
            }

            var flats = new List<int>();
            await using (var meterCommand = new SqlCommand("""
                SELECT DISTINCT m.FlatId
                FROM dbo.GasMeters AS m
                WHERE m.IsActive=1 AND m.ActiveFrom <= @EndDate
                  AND (m.ActiveTo IS NULL OR m.ActiveTo >= @StartDate)
                  AND NOT EXISTS (
                    SELECT 1 FROM dbo.GasBills AS existing
                    WHERE existing.FlatId=m.FlatId AND existing.BillingPeriodId=@PeriodId);
                """, connection, transaction))
            {
                meterCommand.Parameters.AddRange([
                    SqlDataAccess.P("@StartDate", periodStart),
                    SqlDataAccess.P("@EndDate", periodEnd),
                    SqlDataAccess.P("@PeriodId", periodId)
                ]);
                await using var reader = await meterCommand.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct)) flats.Add(reader.GetInt32(0));
            }

            var billInputs = new List<(int FlatId, int MeterId, long PreviousId, long CurrentId, decimal Previous, decimal Current, int RateId, decimal UnitPrice, decimal Percent)>();
            var missing = new List<int>();
            foreach (var flatId in flats)
            {
                await using var inputs = new SqlCommand("""
                    SELECT TOP (1)
                        m.GasMeterId,
                        previous.GasReadingId, previous.ReadingValue,
                        current.GasReadingId, current.ReadingValue,
                        rate.GasBillingRateId, rate.UnitPrice, rate.SystemLossPercent
                    FROM dbo.GasMeters AS m
                    OUTER APPLY (
                        SELECT TOP (1) r.GasReadingId, r.ReadingValue, r.ReadingDate
                        FROM dbo.GasReadings AS r
                        WHERE r.GasMeterId=m.GasMeterId AND r.ReadingDate < @StartDate
                        ORDER BY r.ReadingDate DESC
                    ) AS previous
                    OUTER APPLY (
                        SELECT TOP (1) r.GasReadingId, r.ReadingValue, r.ReadingDate
                        FROM dbo.GasReadings AS r
                        WHERE r.GasMeterId=m.GasMeterId
                          AND r.ReadingDate >= @StartDate AND r.ReadingDate <= @EndDate
                        ORDER BY r.ReadingDate DESC
                    ) AS current
                    OUTER APPLY (
                        SELECT TOP (1) r.GasBillingRateId, r.UnitPrice, r.SystemLossPercent
                        FROM dbo.GasBillingRates AS r
                        WHERE r.EffectiveFrom <= @StartDate
                          AND (r.EffectiveTo IS NULL OR r.EffectiveTo >= @EndDate)
                        ORDER BY r.EffectiveFrom DESC, r.GasBillingRateId DESC
                    ) AS rate
                    WHERE m.FlatId=@FlatId AND m.IsActive=1
                      AND m.ActiveFrom <= @EndDate AND (m.ActiveTo IS NULL OR m.ActiveTo >= @StartDate)
                      AND NOT EXISTS (
                        SELECT 1 FROM dbo.GasReadings AS flagged
                        WHERE flagged.GasMeterId=m.GasMeterId AND flagged.IsFlaggedForReview=1
                          AND flagged.ReadingDate >= @StartDate AND flagged.ReadingDate <= @EndDate)
                    ORDER BY m.ActiveFrom DESC;
                    """, connection, transaction);
                inputs.Parameters.AddRange([
                    SqlDataAccess.P("@StartDate", periodStart),
                    SqlDataAccess.P("@EndDate", periodEnd),
                    SqlDataAccess.P("@FlatId", flatId)
                ]);
                await using var inputReader = await inputs.ExecuteReaderAsync(ct);
                if (await inputReader.ReadAsync(ct)
                    && !inputReader.IsDBNull(1) && !inputReader.IsDBNull(3)
                    && !inputReader.IsDBNull(5))
                {
                    var previousValue = inputReader.GetDecimal(2);
                    var currentValue = inputReader.GetDecimal(4);
                    if (currentValue < previousValue)
                    {
                        missing.Add(flatId);
                        continue;
                    }

                    billInputs.Add((
                        flatId,
                        inputReader.GetInt32(0),
                        inputReader.GetInt64(1),
                        inputReader.GetInt64(3),
                        previousValue,
                        currentValue,
                        inputReader.GetInt32(5),
                        inputReader.GetDecimal(6),
                        inputReader.GetDecimal(7)));
                }
                else
                {
                    missing.Add(flatId);
                }
            }

            if (missing.Count > 0)
                throw new InvalidOperationException(
                    $"Gas bills could not be generated because readings or an effective rate are missing/flagged for flat IDs: {string.Join(", ", missing)}.");

            foreach (var bill in billInputs)
            {
                await using var insert = new SqlCommand("""
                    INSERT INTO dbo.GasBills
                        (FlatId, GasMeterId, BillingPeriodId, PreviousReadingId, CurrentReadingId,
                         PreviousReading, CurrentReading, GasBillingRateId, UnitPrice, SystemLossPercent, IssuedByUserId)
                    OUTPUT INSERTED.GasBillId, INSERTED.TotalAmount
                    VALUES (@FlatId, @MeterId, @PeriodId, @PreviousId, @CurrentId,
                        @Previous, @Current, @RateId, @UnitPrice, @Percent, @UserId);
                    """, connection, transaction);
                insert.Parameters.AddRange([
                    SqlDataAccess.P("@FlatId", bill.FlatId),
                    SqlDataAccess.P("@MeterId", bill.MeterId),
                    SqlDataAccess.P("@PeriodId", periodId),
                    SqlDataAccess.P("@PreviousId", bill.PreviousId),
                    SqlDataAccess.P("@CurrentId", bill.CurrentId),
                    SqlDataAccess.Decimal("@Previous", bill.Previous, 19, 3),
                    SqlDataAccess.Decimal("@Current", bill.Current, 19, 3),
                    SqlDataAccess.P("@RateId", bill.RateId),
                    SqlDataAccess.Decimal("@UnitPrice", bill.UnitPrice),
                    SqlDataAccess.Decimal("@Percent", bill.Percent, 9, 4),
                    SqlDataAccess.P("@UserId", CoreEndpoints.UserId(user))
                ]);
                long billId;
                decimal total;
                await using (var result = await insert.ExecuteReaderAsync(ct))
                {
                    await result.ReadAsync(ct);
                    billId = result.GetInt64(0);
                    total = result.GetDecimal(1);
                }
                await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "GasBills", billId.ToString(),
                    "INSERT", null, new
                    {
                        bill.FlatId,
                        periodId,
                        consumption = bill.Current - bill.Previous,
                        bill.UnitPrice,
                        bill.Percent,
                        total
                    }, ct);
            }

            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { periodId, billsCreated = billInputs.Count });
        })
        .WithName("GenerateGasBills")
        .WithSummary("Generate flat-level gas bills from approved period readings and effective tariff rates.");

        staff.MapGet("/payments", async (
            int? periodId,
            int? flatId,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT le.LedgerEntryId AS id, le.FlatId AS flatId, f.FlatNumber AS flatNumber,
                    le.BillingPeriodId AS periodId, p.PeriodName AS periodName,
                    le.TransactionDate AS transactionDate, le.Amount AS amount,
                    le.ReceiptNumber AS receiptNumber, le.ReferenceNumber AS referenceNumber,
                    le.IsVoided AS isVoided
                FROM dbo.GasPayments AS gp
                INNER JOIN dbo.LedgerEntries AS le ON le.LedgerEntryId=gp.LedgerEntryId
                LEFT JOIN dbo.Flats AS f ON f.FlatId=le.FlatId
                LEFT JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId=le.BillingPeriodId
                WHERE (@PeriodId IS NULL OR le.BillingPeriodId=@PeriodId)
                  AND (@FlatId IS NULL OR le.FlatId=@FlatId)
                ORDER BY le.TransactionDate DESC;
                """, ct, null,
                SqlDataAccess.P("@PeriodId", periodId),
                SqlDataAccess.P("@FlatId", flatId)))
            .WithName("ListGasPayments")
            .WithSummary("List gas-bill payments and receipts.");

        staff.MapPost("/payments", async Task<IResult> (
            GasPaymentRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var periodId = await FindPeriodForDateAsync(connection, transaction, request.TransactionDate, ct);
            if (request.BillingPeriodId.HasValue && request.BillingPeriodId.Value != periodId)
                throw new ArgumentException("Payment date does not belong to the selected billing period.");
            await FinancialEndpoints.EnsureOpenPeriodAsync(connection, transaction, periodId, ct);
            await FinancialEndpoints.EnsureReceiptCategoryAsync(connection, transaction, "Gas bill", "INCOME", ct);
            var categoryId = await FinancialEndpoints.GetCategoryIdAsync(connection, transaction, "Gas bill", "INCOME", ct);
            var receipt = string.IsNullOrWhiteSpace(request.ReceiptNumber)
                ? FinancialEndpoints.ReceiptNumber("GAS", request.TransactionDate)
                : request.ReceiptNumber.Trim();
            var ledgerId = await FinancialEndpoints.InsertLedgerEntryAsync(connection, transaction,
                "INCOME", "GAS_BILL", request.TransactionDate, periodId, categoryId,
                request.FlatId, null, "Gas bill payment", null, request.Amount,
                receipt, "GAS_BILL", request.ReferenceNumber, request.Remarks, CoreEndpoints.UserId(user), ct);
            var paymentId = await InsertGasPaymentAsync(connection, transaction, ledgerId, ct);
            var allocations = request.Allocations is { Count: > 0 }
                ? request.Allocations.Select(item => (item.BillId, item.Amount)).ToList()
                : await AllocateOldestGasBillsAsync(connection, transaction, request.FlatId, request.Amount, ct);
            FinancialEndpoints.ValidateAllocationTotal(allocations, request.Amount);

            foreach (var allocation in allocations)
            {
                await FinancialEndpoints.ValidateBillAllocationAsync(connection, transaction, allocation.BillId,
                    request.FlatId, allocation.Amount, "GasBills", "GasPaymentAllocations", "GasBillId", ct);
                await CoreEndpoints.ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.GasPaymentAllocations (GasPaymentId, GasBillId, AmountApplied)
                    VALUES (@PaymentId, @BillId, @Amount);
                    """, ct,
                    SqlDataAccess.P("@PaymentId", paymentId),
                    SqlDataAccess.P("@BillId", allocation.BillId),
                    SqlDataAccess.Decimal("@Amount", allocation.Amount));
            }

            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "LedgerEntries", ledgerId.ToString(),
                "INSERT", null, request with { ReceiptNumber = receipt }, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/gas/payments/{paymentId}",
                new { id = paymentId, ledgerEntryId = ledgerId, receiptNumber = receipt });
        })
        .WithName("RecordGasPayment")
        .WithSummary("Record a gas payment, allocate it to bills, and create a unique receipt.");

        staff.MapGet("/reports", async (int periodId, SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT GasBillId AS id, FlatId AS flatId, BuildingId AS buildingId,
                    PeriodName AS periodName, PreviousReading AS previousReading,
                    CurrentReading AS currentReading, ConsumptionM3 AS consumptionM3,
                    UnitPrice AS unitPrice, SystemLossPercent AS systemLossPercent,
                    GasCharge AS gasCharge, SystemLossCharge AS additionalCharge,
                    TotalAmount AS totalAmount, AmountPaid AS amountPaid, OutstandingAmount AS outstandingAmount
                FROM dbo.vw_GasBillBalances WHERE BillingPeriodId=@PeriodId
                ORDER BY BuildingId, FlatId;
                """, ct, null, SqlDataAccess.P("@PeriodId", periodId)))
            .WithName("GasPeriodReport")
            .WithSummary("View gas billing summary for a billing period.");
    }

    private static async Task<int> FindPeriodForDateAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        DateOnly date,
        CancellationToken ct)
    {
        await using var command = new SqlCommand("""
            SELECT BillingPeriodId FROM dbo.BillingPeriods
            WHERE @Date >= StartDate AND @Date <= EndDate;
            """, connection, transaction);
        command.Parameters.AddWithValue("@Date", date.ToDateTime(TimeOnly.MinValue));
        var value = await command.ExecuteScalarAsync(ct);
        if (value is null) throw new ArgumentException("No billing period contains the gas payment date.");
        return Convert.ToInt32(value);
    }

    private static async Task<long> InsertGasPaymentAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long ledgerId,
        CancellationToken ct)
    {
        await using var command = new SqlCommand("""
            INSERT INTO dbo.GasPayments (LedgerEntryId) OUTPUT INSERTED.GasPaymentId
            VALUES (@LedgerEntryId);
            """, connection, transaction);
        command.Parameters.AddWithValue("@LedgerEntryId", ledgerId);
        return Convert.ToInt64(await command.ExecuteScalarAsync(ct));
    }

    private static async Task<List<(long BillId, decimal Amount)>> AllocateOldestGasBillsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int flatId,
        decimal payment,
        CancellationToken ct)
    {
        var allocations = new List<(long BillId, decimal Amount)>();
        await using var command = new SqlCommand("""
            SELECT b.GasBillId, b.OutstandingAmount
            FROM dbo.vw_GasBillBalances AS b
            INNER JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId=b.BillingPeriodId
            WHERE b.FlatId=@FlatId AND b.OutstandingAmount > 0
            ORDER BY p.StartDate, b.GasBillId;
            """, connection, transaction);
        command.Parameters.AddWithValue("@FlatId", flatId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var remaining = payment;
        while (remaining > 0 && await reader.ReadAsync(ct))
        {
            var applied = Math.Min(remaining, reader.GetDecimal(1));
            allocations.Add((reader.GetInt64(0), applied));
            remaining -= applied;
        }

        if (remaining > 0) throw new ArgumentException("Payment exceeds outstanding gas bills for the flat.");
        return allocations;
    }

    private static async Task<IResult> RecordReadingAsync(
        int meterId,
        GasReadingRequest request,
        ClaimsPrincipal user,
        ISqlConnectionFactory connections,
        IAuditLogService audit,
        CancellationToken ct)
    {
        if (request.MeterId != meterId)
            throw new ArgumentException("Meter ID in the request does not match the selected meter.");

        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, ct);
        decimal? previousValue = null;
        DateTime? previousDate = null;
        await using (var previous = new SqlCommand("""
            SELECT TOP (1) ReadingDate, ReadingValue
            FROM dbo.GasReadings WITH (UPDLOCK, HOLDLOCK)
            WHERE GasMeterId=@MeterId AND ReadingDate < @ReadingDate
            ORDER BY ReadingDate DESC;
            """, connection, transaction))
        {
            previous.Parameters.AddRange([
                SqlDataAccess.P("@MeterId", meterId),
                SqlDataAccess.P("@ReadingDate", request.ReadingDate.ToDateTime(TimeOnly.MinValue))
            ]);
            await using var reader = await previous.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                previousDate = reader.GetDateTime(0);
                previousValue = reader.GetDecimal(1);
            }
        }

        var flagged = previousValue.HasValue && request.ReadingValue < previousValue.Value;
        var reviewNote = flagged
            ? $"Reading {request.ReadingValue:0.000} is below the prior reading {previousValue:0.000} dated {previousDate:yyyy-MM-dd}."
            : null;
        await using var insert = new SqlCommand("""
            INSERT INTO dbo.GasReadings
                (GasMeterId, ReadingDate, ReadingValue, IsFlaggedForReview, ReviewNote, Remarks, RecordedByUserId)
            OUTPUT INSERTED.GasReadingId
            VALUES (@MeterId, @ReadingDate, @ReadingValue, @Flagged, @ReviewNote, @Remarks, @UserId);
            """, connection, transaction);
        insert.Parameters.AddRange([
            SqlDataAccess.P("@MeterId", meterId),
            SqlDataAccess.P("@ReadingDate", request.ReadingDate.ToDateTime(TimeOnly.MinValue)),
            SqlDataAccess.Decimal("@ReadingValue", request.ReadingValue, 19, 3),
            SqlDataAccess.P("@Flagged", flagged),
            SqlDataAccess.Text("@ReviewNote", reviewNote, 500),
            SqlDataAccess.Text("@Remarks", request.Remarks, 500),
            SqlDataAccess.P("@UserId", CoreEndpoints.UserId(user))
        ]);
        var id = Convert.ToInt64(await insert.ExecuteScalarAsync(ct));
        await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "GasReadings", id.ToString(),
            "INSERT", null, new { request.MeterId, request.ReadingDate, request.ReadingValue, flagged, reviewNote }, ct);
        await transaction.CommitAsync(ct);
        return TypedResults.Created($"/api/gas/meters/{meterId}/readings/{id}",
            new { id, isFlaggedForReview = flagged, reviewNote });
    }
}
