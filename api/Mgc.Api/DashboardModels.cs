namespace Mgc.Api;

public sealed record DashboardResponse(
    bool IsDemo,
    int PeriodId,
    string PeriodName,
    decimal OpeningBalance,
    decimal TotalIncome,
    decimal TotalExpenses,
    decimal ClosingBalance,
    decimal ServiceChargesBilled,
    decimal ServiceChargesCollected,
    decimal ServiceChargeOutstanding,
    int ActiveFlats,
    IReadOnlyList<TrendPoint> MonthlyTrend,
    IReadOnlyList<ExpenseCategory> ExpenseBreakdown,
    IReadOnlyList<DashboardTransaction> RecentTransactions);

public sealed record TrendPoint(
    int PeriodId,
    string PeriodName,
    DateTime StartDate,
    decimal Income,
    decimal Expenses);

public sealed record ExpenseCategory(string Name, decimal Amount);

public sealed record DashboardTransaction(
    long Id,
    string Description,
    string Category,
    string EntryType,
    decimal Amount,
    DateTime TransactionDate,
    string? FlatNumber,
    string? Counterparty);
