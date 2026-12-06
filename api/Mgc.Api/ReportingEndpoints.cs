using System.Globalization;
using System.Text;
using Mgc.Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Mgc.Api;

public static class ReportingEndpoints
{
    public static void MapReportingEndpoints(this WebApplication app)
    {
        var reports = app.MapGroup("/api/reports")
            .RequireAuthorization("Staff")
            .WithTags("Reports");

        reports.MapGet("/service-charges", async (
            int? periodId,
            int? buildingId,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT b.ServiceChargeBillId AS billId, b.BuildingId AS buildingId,
                    f.FlatNumber AS flatNumber, b.PeriodName AS periodName,
                    b.AmountBilled AS billed, b.AmountPaid AS paid,
                    b.OutstandingAmount AS outstanding
                FROM dbo.vw_ServiceChargeBalances AS b
                INNER JOIN dbo.Flats AS f ON f.FlatId=b.FlatId
                WHERE (@PeriodId IS NULL OR b.BillingPeriodId=@PeriodId)
                  AND (@BuildingId IS NULL OR b.BuildingId=@BuildingId)
                ORDER BY b.BuildingId, f.FlatNumber, b.BillingPeriodId DESC;
                """, ct, null,
                SqlDataAccess.P("@PeriodId", periodId),
                SqlDataAccess.P("@BuildingId", buildingId)))
            .WithName("ServiceChargeReport")
            .WithSummary("View service-charge collection and arrears by flat and period.");

        reports.MapGet("/ledger", async (
            int? periodId,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT e.LedgerEntryId AS id, e.TransactionDate AS transactionDate,
                    e.EntryType AS entryType, c.CategoryName AS category,
                    e.Description AS description, e.Counterparty AS counterparty,
                    e.Amount AS amount, e.ReceiptNumber AS receiptNumber,
                    e.ReferenceNumber AS referenceNumber, e.IsVoided AS isVoided
                FROM dbo.LedgerEntries AS e
                INNER JOIN dbo.LedgerCategories AS c ON c.LedgerCategoryId=e.LedgerCategoryId
                WHERE @PeriodId IS NULL OR e.BillingPeriodId=@PeriodId
                ORDER BY e.TransactionDate, e.LedgerEntryId;
                """, ct, null, SqlDataAccess.P("@PeriodId", periodId)))
            .WithName("LedgerReport")
            .WithSummary("View traceable income and expense ledger entries.");

        reports.MapGet("/{reportName}", async (
            string reportName,
            int? periodId,
            int? year,
            int? month,
            int? buildingId,
            SqlDataAccess db,
            CancellationToken ct) =>
        {
            var (query, parameters) = OnScreenQuery(reportName, periodId, year, month, buildingId);
            if (query is null)
                return Results.BadRequest("Unknown report.");
            return Results.Ok(await db.QueryAsync(query, ct, null, parameters));
        })
        .WithName("ViewReport")
        .WithSummary("View supported period-based reports on screen.");

        reports.MapGet("/{reportName}/export", async Task<Results<FileContentHttpResult, BadRequest<string>>> (
            string reportName,
            int? periodId,
            int? year,
            int? month,
            int? buildingId,
            SqlDataAccess db,
            CancellationToken ct) =>
        {
            var (query, parameters, fileName) = ExportQuery(reportName, periodId, year, month, buildingId);
            if (query is null)
                return TypedResults.BadRequest("Unknown report. Choose financial, service-charges, ledger, gas, inventory, attendance, or salaries.");

            var rows = await db.QueryAsync(query, ct, null, parameters);
            var content = BuildCsv(rows);
            return TypedResults.File(
                Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(content)).ToArray(),
                "text/csv; charset=utf-8",
                fileName);
        })
        .WithName("ExportReport")
        .WithSummary("Download a period report as CSV.");
    }

    private static (string? Query, Microsoft.Data.SqlClient.SqlParameter[] Parameters) OnScreenQuery(
        string reportName,
        int? periodId,
        int? year,
        int? month,
        int? buildingId)
    {
        return reportName.ToLowerInvariant() switch
        {
            "financial" => (
                """
                SELECT BillingPeriodId AS periodId, PeriodName AS periodName, StartDate AS startDate,
                    EndDate AS endDate, OpeningBalance AS openingBalance, TotalIncome AS totalIncome,
                    TotalExpenditure AS totalExpenses, ClosingBalance AS closingBalance
                FROM dbo.vw_PeriodFinancialSummary
                WHERE @PeriodId IS NULL OR BillingPeriodId=@PeriodId
                ORDER BY StartDate DESC;
                """,
                [SqlDataAccess.P("@PeriodId", periodId)]),
            "service-charges" => (
                """
                SELECT b.BuildingId AS buildingId, f.FlatNumber AS flatNumber, b.PeriodName AS periodName,
                    b.AmountBilled AS billed, b.AmountPaid AS paid, b.OutstandingAmount AS outstanding
                FROM dbo.vw_ServiceChargeBalances AS b
                INNER JOIN dbo.Flats AS f ON f.FlatId=b.FlatId
                WHERE (@PeriodId IS NULL OR b.BillingPeriodId=@PeriodId)
                  AND (@BuildingId IS NULL OR b.BuildingId=@BuildingId)
                ORDER BY b.BuildingId, f.FlatNumber;
                """,
                [SqlDataAccess.P("@PeriodId", periodId), SqlDataAccess.P("@BuildingId", buildingId)]),
            "ledger" => (
                """
                SELECT e.TransactionDate AS transactionDate, e.EntryType AS entryType,
                    c.CategoryName AS category, e.Description AS description,
                    e.Counterparty AS counterparty, e.Amount AS amount,
                    e.ReceiptNumber AS receiptNumber, e.ReferenceNumber AS referenceNumber,
                    e.IsVoided AS isVoided
                FROM dbo.LedgerEntries AS e
                INNER JOIN dbo.LedgerCategories AS c ON c.LedgerCategoryId=e.LedgerCategoryId
                WHERE @PeriodId IS NULL OR e.BillingPeriodId=@PeriodId
                ORDER BY e.TransactionDate DESC, e.LedgerEntryId DESC;
                """,
                [SqlDataAccess.P("@PeriodId", periodId)]),
            "gas" => (
                """
                SELECT BuildingId AS buildingId, FlatId AS flatId, PeriodName AS periodName,
                    PreviousReading AS previousReading, CurrentReading AS currentReading,
                    ConsumptionM3 AS consumptionM3, UnitPrice AS unitPrice,
                    SystemLossPercent AS systemLossPercent, GasCharge AS gasCharge,
                    SystemLossCharge AS additionalCharge, TotalAmount AS totalAmount,
                    AmountPaid AS amountPaid, OutstandingAmount AS outstandingAmount
                FROM dbo.vw_GasBillBalances
                WHERE @PeriodId IS NULL OR BillingPeriodId=@PeriodId
                ORDER BY BuildingId, FlatId;
                """,
                [SqlDataAccess.P("@PeriodId", periodId)]),
            "inventory" => (
                """
                SELECT InventoryItemId AS id, ItemName AS itemName, ItemIdentifier AS itemIdentifier,
                    ItemType AS itemType, UnitOfMeasure AS unitOfMeasure, Location AS location,
                    CurrentQuantity AS currentQuantity
                FROM dbo.vw_InventoryCurrentStock ORDER BY ItemName;
                """,
                []),
            "attendance" => (
                """
                SELECT StaffId AS staffId, FullName AS staffName,
                    AttendanceYear AS year, AttendanceMonth AS month,
                    RecordedDays AS recordedDays, PresentDays AS presentDays, NonPresentDays AS nonPresentDays
                FROM dbo.vw_StaffAttendanceSummary
                WHERE (@Year IS NULL OR AttendanceYear=@Year)
                  AND (@Month IS NULL OR AttendanceMonth=@Month)
                ORDER BY AttendanceYear DESC, AttendanceMonth DESC, FullName;
                """,
                [SqlDataAccess.P("@Year", year), SqlDataAccess.P("@Month", month)]),
            "salaries" => (
                """
                SELECT s.FullName AS staffName, p.PeriodName AS periodName,
                    e.TransactionDate AS paymentDate, e.Amount AS amount,
                    e.ReferenceNumber AS referenceNumber
                FROM dbo.SalaryPayments AS sp
                INNER JOIN dbo.Staff AS s ON s.StaffId=sp.StaffId
                INNER JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId=sp.BillingPeriodId
                INNER JOIN dbo.LedgerEntries AS e ON e.LedgerEntryId=sp.LedgerEntryId
                WHERE (@PeriodId IS NULL OR sp.BillingPeriodId=@PeriodId) AND e.IsVoided=0
                ORDER BY p.StartDate DESC, s.FullName;
                """,
                [SqlDataAccess.P("@PeriodId", periodId)]),
            _ => (null, [])
        };
    }

    private static (string? Query, Microsoft.Data.SqlClient.SqlParameter[] Parameters, string FileName) ExportQuery(
        string reportName,
        int? periodId,
        int? year,
        int? month,
        int? buildingId)
    {
        return reportName.ToLowerInvariant() switch
        {
            "financial" => (
                """
                SELECT BillingPeriodId AS periodId, PeriodName AS periodName, StartDate AS startDate,
                    EndDate AS endDate, OpeningBalance AS openingBalance, TotalIncome AS totalIncome,
                    TotalExpenditure AS totalExpenses, ClosingBalance AS closingBalance
                FROM dbo.vw_PeriodFinancialSummary WHERE @PeriodId IS NULL OR BillingPeriodId=@PeriodId;
                """,
                [SqlDataAccess.P("@PeriodId", periodId)],
                "financial-report.csv"),
            "service-charges" => (
                """
                SELECT b.BuildingId AS buildingId, f.FlatNumber AS flatNumber, b.PeriodName AS periodName,
                    b.AmountBilled AS billed, b.AmountPaid AS paid, b.OutstandingAmount AS outstanding
                FROM dbo.vw_ServiceChargeBalances AS b
                INNER JOIN dbo.Flats AS f ON f.FlatId=b.FlatId
                WHERE (@PeriodId IS NULL OR b.BillingPeriodId=@PeriodId)
                  AND (@BuildingId IS NULL OR b.BuildingId=@BuildingId)
                ORDER BY b.BuildingId, f.FlatNumber;
                """,
                [SqlDataAccess.P("@PeriodId", periodId), SqlDataAccess.P("@BuildingId", buildingId)],
                "service-charge-report.csv"),
            "ledger" => (
                """
                SELECT e.TransactionDate AS transactionDate, e.EntryType AS entryType,
                    c.CategoryName AS category, e.Description AS description,
                    e.Counterparty AS counterparty, e.Amount AS amount,
                    e.ReceiptNumber AS receiptNumber, e.ReferenceNumber AS referenceNumber,
                    e.IsVoided AS isVoided
                FROM dbo.LedgerEntries AS e
                INNER JOIN dbo.LedgerCategories AS c ON c.LedgerCategoryId=e.LedgerCategoryId
                WHERE @PeriodId IS NULL OR e.BillingPeriodId=@PeriodId
                ORDER BY e.TransactionDate, e.LedgerEntryId;
                """,
                [SqlDataAccess.P("@PeriodId", periodId)],
                "ledger-report.csv"),
            "gas" => (
                """
                SELECT BuildingId AS buildingId, FlatId AS flatId, PeriodName AS periodName,
                    PreviousReading AS previousReading, CurrentReading AS currentReading,
                    ConsumptionM3 AS consumptionM3, UnitPrice AS unitPrice,
                    SystemLossPercent AS systemLossPercent, GasCharge AS gasCharge,
                    SystemLossCharge AS additionalCharge, TotalAmount AS totalAmount,
                    AmountPaid AS amountPaid, OutstandingAmount AS outstandingAmount
                FROM dbo.vw_GasBillBalances
                WHERE @PeriodId IS NULL OR BillingPeriodId=@PeriodId
                ORDER BY BuildingId, FlatId;
                """,
                [SqlDataAccess.P("@PeriodId", periodId)],
                "gas-billing-report.csv"),
            "inventory" => (
                """
                SELECT InventoryItemId AS id, ItemName AS itemName, ItemIdentifier AS itemIdentifier,
                    ItemType AS itemType, UnitOfMeasure AS unitOfMeasure, Location AS location,
                    CurrentQuantity AS currentQuantity
                FROM dbo.vw_InventoryCurrentStock ORDER BY ItemName;
                """,
                [],
                "inventory-report.csv"),
            "attendance" when year.HasValue && year.Value >= 2000
                && month.HasValue && month.Value is >= 1 and <= 12 => (
                """
                SELECT StaffId AS staffId, FullName AS staffName,
                    AttendanceYear AS year, AttendanceMonth AS month,
                    RecordedDays AS recordedDays, PresentDays AS presentDays, NonPresentDays AS nonPresentDays
                FROM dbo.vw_StaffAttendanceSummary
                WHERE AttendanceYear=@Year AND AttendanceMonth=@Month ORDER BY FullName;
                """,
                [SqlDataAccess.P("@Year", year), SqlDataAccess.P("@Month", month)],
                "attendance-report.csv"),
            "salaries" => (
                """
                SELECT s.FullName AS staffName, p.PeriodName AS periodName,
                    e.TransactionDate AS paymentDate, e.Amount AS amount,
                    e.ReferenceNumber AS referenceNumber
                FROM dbo.SalaryPayments AS sp
                INNER JOIN dbo.Staff AS s ON s.StaffId=sp.StaffId
                INNER JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId=sp.BillingPeriodId
                INNER JOIN dbo.LedgerEntries AS e ON e.LedgerEntryId=sp.LedgerEntryId
                WHERE (@PeriodId IS NULL OR sp.BillingPeriodId=@PeriodId) AND e.IsVoided=0
                ORDER BY p.StartDate, s.FullName;
                """,
                [SqlDataAccess.P("@PeriodId", periodId)],
                "salary-report.csv"),
            _ => (null, [], "report.csv")
        };
    }

    private static string BuildCsv(IReadOnlyList<Dictionary<string, object?>> rows)
    {
        if (rows.Count == 0) return "No records\r\n";

        var columns = rows[0].Keys.ToArray();
        var output = new StringBuilder();
        output.AppendLine(string.Join(",", columns.Select(EscapeCsv)));
        foreach (var row in rows)
        {
            output.AppendLine(string.Join(",", columns.Select(column =>
                EscapeCsv(FormatValue(row.TryGetValue(column, out var value) ? value : null)))));
        }

        return output.ToString();
    }

    private static string FormatValue(object? value) => value switch
    {
        null or DBNull => "",
        DateTime dateTime => dateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        decimal amount => amount.ToString("0.00", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };

    private static string EscapeCsv(string value) =>
        $"\"{value.Replace("\"", "\"\"")}\"";
}
