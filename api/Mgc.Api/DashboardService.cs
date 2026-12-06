using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;

namespace Mgc.Api;

public sealed class DashboardService(IConfiguration configuration)
{
    private const string DashboardQuery = """
        SELECT TOP (1)
            p.BillingPeriodId,
            p.PeriodName,
            s.OpeningBalance,
            s.TotalIncome,
            s.TotalExpenditure,
            s.ClosingBalance,
            COALESCE((
                SELECT SUM(b.AmountBilled)
                FROM dbo.ServiceChargeBills AS b
                WHERE b.BillingPeriodId = p.BillingPeriodId
            ), 0) AS ServiceChargesBilled,
            COALESCE((
                SELECT SUM(b.AmountPaid)
                FROM dbo.vw_ServiceChargeBalances AS b
                WHERE b.BillingPeriodId = p.BillingPeriodId
            ), 0) AS ServiceChargesCollected,
            COALESCE((
                SELECT SUM(b.OutstandingAmount)
                FROM dbo.vw_ServiceChargeBalances AS b
                WHERE b.BillingPeriodId = p.BillingPeriodId
            ), 0) AS ServiceChargeOutstanding,
            (SELECT COUNT(*) FROM dbo.Flats WHERE IsActive = 1) AS ActiveFlats
        FROM dbo.BillingPeriods AS p
        INNER JOIN dbo.vw_PeriodFinancialSummary AS s
            ON s.BillingPeriodId = p.BillingPeriodId
        WHERE @PeriodId IS NULL OR p.BillingPeriodId = @PeriodId
        ORDER BY p.EndDate DESC;

        SELECT TOP (6)
            p.BillingPeriodId,
            p.PeriodName,
            p.StartDate,
            s.TotalIncome,
            s.TotalExpenditure
        FROM dbo.BillingPeriods AS p
        INNER JOIN dbo.vw_PeriodFinancialSummary AS s
            ON s.BillingPeriodId = p.BillingPeriodId
        WHERE p.EndDate <= (
            SELECT EndDate
            FROM dbo.BillingPeriods
            WHERE BillingPeriodId = @PeriodId
        )
           OR (@PeriodId IS NULL AND p.EndDate <= (
                SELECT MAX(EndDate) FROM dbo.BillingPeriods
           ))
        ORDER BY p.EndDate DESC;

        SELECT
            c.CategoryName,
            SUM(e.Amount) AS Amount
        FROM dbo.LedgerEntries AS e
        INNER JOIN dbo.LedgerCategories AS c
            ON c.LedgerCategoryId = e.LedgerCategoryId
        WHERE e.BillingPeriodId = COALESCE(
            @PeriodId,
            (SELECT TOP (1) BillingPeriodId FROM dbo.BillingPeriods ORDER BY EndDate DESC)
        )
          AND e.EntryType = 'EXPENSE'
          AND e.IsVoided = 0
        GROUP BY c.CategoryName
        ORDER BY Amount DESC;

        SELECT TOP (8)
            e.LedgerEntryId,
            e.Description,
            c.CategoryName,
            e.EntryType,
            e.Amount,
            e.TransactionDate,
            f.FlatNumber,
            e.Counterparty
        FROM dbo.LedgerEntries AS e
        INNER JOIN dbo.LedgerCategories AS c
            ON c.LedgerCategoryId = e.LedgerCategoryId
        LEFT JOIN dbo.Flats AS f ON f.FlatId = e.FlatId
        WHERE e.BillingPeriodId = COALESCE(
            @PeriodId,
            (SELECT TOP (1) BillingPeriodId FROM dbo.BillingPeriods ORDER BY EndDate DESC)
        )
          AND e.IsVoided = 0
        ORDER BY e.TransactionDate DESC, e.LedgerEntryId DESC;
        """;

    public async Task<DashboardResponse> GetDashboardAsync(
        int? periodId,
        CancellationToken cancellationToken)
    {
        if (configuration.GetValue<bool>("UseDemoData"))
        {
            return DemoDashboard.Create(periodId);
        }

        var connectionString = configuration.GetConnectionString("MgcDatabase");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "UseDemoData is disabled but ConnectionStrings:MgcDatabase is not configured.");
        }

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(DashboardQuery, connection);
        command.Parameters.Add("@PeriodId", SqlDbType.Int).Value =
            periodId.HasValue ? periodId.Value : DBNull.Value;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new KeyNotFoundException("No billing period was found for this dashboard.");
        }

        var selectedPeriodId = reader.GetInt32(0);
        var periodName = reader.GetString(1);
        var openingBalance = reader.GetDecimal(2);
        var totalIncome = reader.GetDecimal(3);
        var totalExpenses = reader.GetDecimal(4);
        var closingBalance = reader.GetDecimal(5);
        var serviceChargesBilled = reader.GetDecimal(6);
        var serviceChargesCollected = reader.GetDecimal(7);
        var serviceChargeOutstanding = reader.GetDecimal(8);
        var activeFlats = reader.GetInt32(9);

        var monthlyTrend = new List<TrendPoint>();
        if (await reader.NextResultAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                monthlyTrend.Add(new TrendPoint(
                    reader.GetInt32(0),
                    reader.GetString(1),
                    reader.GetDateTime(2),
                    reader.GetDecimal(3),
                    reader.GetDecimal(4)));
            }
        }
        monthlyTrend.Reverse();

        var expenseBreakdown = new List<ExpenseCategory>();
        if (await reader.NextResultAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                expenseBreakdown.Add(new ExpenseCategory(
                    reader.GetString(0),
                    reader.GetDecimal(1)));
            }
        }

        var recentTransactions = new List<DashboardTransaction>();
        if (await reader.NextResultAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                recentTransactions.Add(new DashboardTransaction(
                    reader.GetInt64(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetDecimal(4),
                    reader.GetDateTime(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7)));
            }
        }

        return new DashboardResponse(
            false,
            selectedPeriodId,
            periodName,
            openingBalance,
            totalIncome,
            totalExpenses,
            closingBalance,
            serviceChargesBilled,
            serviceChargesCollected,
            serviceChargeOutstanding,
            activeFlats,
            monthlyTrend,
            expenseBreakdown,
            recentTransactions);
    }
}

internal static class DemoDashboard
{
    public static DashboardResponse Create(int? periodId)
    {
        if (periodId.HasValue && periodId.Value != 1)
        {
            throw new KeyNotFoundException($"Billing period {periodId.Value} is not available in preview data.");
        }

        var today = DateTime.UtcNow.Date;
        var firstDayOfCurrentMonth = new DateTime(today.Year, today.Month, 1);
        var months = new (decimal Income, decimal Expenses)[]
        {
            (716000m, 581000m),
            (740000m, 594000m),
            (788000m, 620000m),
            (802000m, 611000m),
            (825000m, 630000m),
            (836500m, 604300m)
        };

        var monthlyTrend = months
            .Select((amounts, index) =>
            {
                var startDate = firstDayOfCurrentMonth.AddMonths(index - (months.Length - 1));
                return new TrendPoint(
                    index + 1,
                    startDate.ToString("MMM yyyy", CultureInfo.InvariantCulture),
                    startDate,
                    amounts.Income,
                    amounts.Expenses);
            })
            .ToArray();

        var expenseBreakdown = new[]
        {
            new ExpenseCategory("Staff salaries", 250000m),
            new ExpenseCategory("Security", 120000m),
            new ExpenseCategory("Utilities", 98000m),
            new ExpenseCategory("Lift maintenance", 84000m),
            new ExpenseCategory("Cleaning & waste", 52300m)
        };

        var recentTransactions = new[]
        {
            new DashboardTransaction(8, "Monthly service charge", "Service charge", "INCOME", 6500m, today.AddDays(-1), "A-302", "Resident payment"),
            new DashboardTransaction(7, "Generator fuel", "Utilities", "EXPENSE", 12800m, today.AddDays(-2), null, "MGC Fuel Station"),
            new DashboardTransaction(6, "Monthly service charge", "Service charge", "INCOME", 6500m, today.AddDays(-3), "B-204", "Resident payment"),
            new DashboardTransaction(5, "Lift maintenance", "Maintenance", "EXPENSE", 18500m, today.AddDays(-4), null, "Elevator Services Ltd."),
            new DashboardTransaction(4, "Gas bill payment", "Gas bill", "INCOME", 2460m, today.AddDays(-5), "A-101", "Resident payment")
        };

        return new DashboardResponse(
            true,
            1,
            today.ToString("MMMM yyyy", CultureInfo.InvariantCulture),
            215000m,
            836500m,
            604300m,
            447200m,
            520000m,
            441500m,
            78500m,
            84,
            monthlyTrend,
            expenseBreakdown,
            recentTransactions);
    }
}
