import { useCallback, useEffect, useState } from 'react'
import type { ReactNode } from 'react'
import { Badge, Button, Card, Spinner } from '@fluentui/react-components'
import { ArrowClockwiseRegular, MoneyRegular, PeopleRegular, ReceiptRegular, WalletRegular } from '@fluentui/react-icons'
import type { RecordRow } from '../types'
import { currency, decodeResponse, getRows, messageFrom } from '../utils'
import { DataTable } from './DataTable'

type DashboardProps = {
  accessToken: string
  isOwner: boolean
  onNavigate: (id: string) => void
}

export function Dashboard({ accessToken, isOwner, onNavigate }: DashboardProps) {
  const [dashboard, setDashboard] = useState<RecordRow | null>(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(!isOwner)

  const load = useCallback(async () => {
    setBusy(true)
    setError('')
    try {
      const data = await decodeResponse(await fetch('/api/dashboard', { headers: { Authorization: `Bearer ${accessToken}` } }))
      setDashboard(data as RecordRow)
    } catch (failure) {
      setError(messageFrom(failure))
    } finally {
      setBusy(false)
    }
  }, [accessToken])

  useEffect(() => {
    if (isOwner) return
    let active = true
    fetch('/api/dashboard', { headers: { Authorization: `Bearer ${accessToken}` } })
      .then(decodeResponse)
      .then((data) => { if (active) setDashboard(data as RecordRow) })
      .catch((failure: unknown) => { if (active) setError(messageFrom(failure)) })
      .finally(() => { if (active) setBusy(false) })
    return () => { active = false }
  }, [accessToken, isOwner])

  if (isOwner) {
    return (
      <section className="page-heading">
        <div><p className="eyebrow">OWNER PORTAL</p><h1>Your home</h1><p className="page-subtitle">View your assigned flat, bills and payment history.</p></div>
      </section>
    )
  }

  const stats = dashboard ? [
    ['Total income', dashboard.totalIncome, <MoneyRegular key="income" />],
    ['Total expenses', dashboard.totalExpenses, <ReceiptRegular key="expenses" />],
    ['Closing balance', dashboard.closingBalance, <WalletRegular key="balance" />],
    ['Service-charge arrears', dashboard.serviceChargeOutstanding, <PeopleRegular key="arrears" />],
  ] as [string, unknown, ReactNode][] : []
  const trend = getRows(dashboard?.monthlyTrend)
  const transactions = getRows(dashboard?.recentTransactions)
  const expenses = getRows(dashboard?.expenseBreakdown)
  const maxTrend = Math.max(1, ...trend.flatMap((item) => [Number(item.income) || 0, Number(item.expenses) || 0]))
  const collectionRate = Number(dashboard?.serviceChargesBilled) > 0
    ? Math.min(100, Number(dashboard?.serviceChargesCollected) / Number(dashboard?.serviceChargesBilled) * 100)
    : 0

  return (
    <>
      <section className="page-heading">
        <div><p className="eyebrow">ASSOCIATION OVERVIEW</p><h1>Community dashboard</h1><p className="page-subtitle">Financial health and activity at a glance.</p></div>
        <div className="heading-actions">
          {dashboard && <Badge appearance="tint" color={dashboard.isDemo ? 'warning' : 'success'} shape="rounded">{dashboard.isDemo ? 'Preview data' : 'Live database'}</Badge>}
          <Button appearance="secondary" icon={<ArrowClockwiseRegular />} onClick={() => void load()} disabled={busy}>Refresh</Button>
        </div>
      </section>
      {error && <div className="error-banner" role="alert"><div><strong>Dashboard unavailable</strong><span>{error}</span></div><Button appearance="secondary" onClick={() => void load()}>Try again</Button></div>}
      {busy && !dashboard ? <div className="loading-state"><Spinner label="Loading dashboard" /></div> : dashboard ? (
        <>
          <section className="stat-grid" aria-label="Financial summary">
            {stats.map(([label, amount, icon], index) => (
              <Card className="stat-card" key={label}>
                <div className="stat-card-top"><div className={`stat-icon ${['blue', 'orange', 'green', 'purple'][index]}`}>{icon}</div></div>
                <div className="stat-label">{label}</div>
                <div className="stat-value">{currency.format(Number(amount) || 0)}</div>
                <div className="stat-note">{String(dashboard.periodName ?? 'Current period')}</div>
              </Card>
            ))}
          </section>
          <section className="primary-grid">
            <Card className="panel trend-panel">
              <div className="panel-heading"><div><h2>Income & expenses</h2><p>Monthly financial performance</p></div></div>
              <div className="chart-legend"><span><i className="legend-dot income-dot" /> Income</span><span><i className="legend-dot expense-dot" /> Expenses</span><span className="chart-unit">BDT</span></div>
              <div className="bar-chart" role="img" aria-label="Income and expense totals by month">
                {trend.map((point, index) => (
                  <div className="chart-column" key={String(point.periodId ?? index)}>
                    <div className="bar-pair">
                      <div className="chart-bar income-bar" style={{ height: `${Math.max(4, (Number(point.income) / maxTrend) * 100)}%` }} title={`Income: ${currency.format(Number(point.income) || 0)}`} />
                      <div className="chart-bar expense-bar" style={{ height: `${Math.max(4, (Number(point.expenses) / maxTrend) * 100)}%` }} title={`Expenses: ${currency.format(Number(point.expenses) || 0)}`} />
                    </div>
                    <span className="chart-label">{String(point.periodName ?? '')}</span>
                  </div>
                ))}
                {trend.length === 0 && <div className="chart-empty">No monthly activity yet</div>}
              </div>
            </Card>
            <Card className="panel collection-panel">
              <div className="panel-heading"><div><h2>Service-charge collection</h2><p>{String(dashboard.periodName ?? 'Current period')}</p></div><div className="panel-icon"><ReceiptRegular /></div></div>
              <div className="collection-total"><strong>{currency.format(Number(dashboard.serviceChargesCollected) || 0)}</strong><span>of {currency.format(Number(dashboard.serviceChargesBilled) || 0)} billed</span></div>
              <div className="progress-track"><div className="progress-value" style={{ width: `${collectionRate}%` }} /></div>
              <div className="collection-percent"><strong>{collectionRate.toFixed(0)}%</strong><span>collected this period</span></div>
              <div className="collection-divider" />
              <div className="collection-footer"><div className="collection-footer-icon"><WalletRegular /></div><div><span>Outstanding balance</span><strong>{currency.format(Number(dashboard.serviceChargeOutstanding) || 0)}</strong></div></div>
            </Card>
          </section>
          <section className="secondary-grid">
            <Card className="panel transactions-panel">
              <div className="panel-heading"><div><h2>Recent transactions</h2><p>Latest income and expense entries</p></div><Button appearance="subtle" onClick={() => onNavigate('ledger')}>Open ledger →</Button></div>
              <DataTable rows={transactions} empty="No recent transactions." />
            </Card>
            <Card className="panel expense-panel">
              <div className="panel-heading"><div><h2>Expense breakdown</h2><p>Spending by category</p></div></div>
              <div className="expense-list">
                {expenses.map((item, index) => {
                  const total = Number(dashboard.totalExpenses) || 0
                  const amount = Number(item.amount) || 0
                  const share = total ? amount / total * 100 : 0
                  return (
                    <div className="expense-item" key={String(item.name ?? index)}>
                      <div className="expense-info"><span className={`expense-color expense-color-${index % 5}`} /><span>{String(item.name ?? 'Uncategorized')}</span><strong>{currency.format(amount)}</strong></div>
                      <div className="expense-track"><div className={`expense-value expense-value-${index % 5}`} style={{ width: `${Math.min(100, share)}%` }} /></div>
                    </div>
                  )
                })}
                {expenses.length === 0 && <div className="expense-empty">No expenses recorded this period.</div>}
              </div>
              <div className="expense-total"><span>Total expenses</span><strong>{currency.format(Number(dashboard.totalExpenses) || 0)}</strong></div>
            </Card>
          </section>
          {dashboard.isDemo && <p className="demo-footnote">Preview figures are illustrative and supplied by the API.</p>}
        </>
      ) : !error ? <div className="empty-state">Dashboard data is not available.</div> : null}
    </>
  )
}
