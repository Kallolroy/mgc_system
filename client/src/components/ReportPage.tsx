import { useState } from 'react'
import { Button, Card, Input, Spinner } from '@fluentui/react-components'
import type { Module, RecordRow } from '../types'
import { decodeResponse, getRows, messageFrom } from '../utils'
import { DataTable } from './DataTable'

type ReportPageProps = {
  module: Module
  token: string
  isOwner: boolean
}

export function ReportPage({ module, token, isOwner }: ReportPageProps) {
  const [periodId, setPeriodId] = useState('')
  const [year, setYear] = useState('')
  const [month, setMonth] = useState('')
  const [rows, setRows] = useState<RecordRow[]>([])
  const [loaded, setLoaded] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  const buildUrl = (exportCsv: boolean) => {
    const url = new URL(exportCsv ? `${module.endpoint}/export` : module.endpoint ?? '', window.location.origin)
    if (periodId) url.searchParams.set('periodId', periodId)
    if (year) url.searchParams.set('year', year)
    if (month) url.searchParams.set('month', month)
    if (exportCsv) url.searchParams.set('format', 'csv')
    return url
  }

  const load = async () => {
    setBusy(true)
    setError('')
    try {
      const url = buildUrl(false)
      const result = await decodeResponse(await fetch(url.pathname + url.search, { headers: { Authorization: `Bearer ${token}` } }))
      setRows(getRows(result))
      setLoaded(true)
    } catch (failure) {
      setError(messageFrom(failure))
    } finally {
      setBusy(false)
    }
  }

  const download = async () => {
    setBusy(true)
    setError('')
    try {
      const url = buildUrl(true)
      const response = await fetch(url.pathname + url.search, { headers: { Authorization: `Bearer ${token}` } })
      if (!response.ok) await decodeResponse(response)
      const blob = await response.blob()
      const objectUrl = URL.createObjectURL(blob)
      const anchor = document.createElement('a')
      anchor.href = objectUrl
      anchor.download = `${module.id.replace('report-', '')}-${periodId || 'all'}.csv`
      document.body.appendChild(anchor)
      anchor.click()
      anchor.remove()
      URL.revokeObjectURL(objectUrl)
    } catch (failure) {
      setError(messageFrom(failure))
    } finally {
      setBusy(false)
    }
  }

  if (isOwner) return <div className="info-banner">Reports are available to association staff only.</div>

  return (
    <>
      <section className="page-heading">
        <div><p className="eyebrow">REPORTING</p><h1>{module.label}</h1><p className="page-subtitle">{module.description}</p></div>
      </section>
      {error && <div className="error-banner" role="alert">{error}</div>}
      <Card className="panel report-filter">
        {module.id === 'report-attendance' ? (
          <>
            <label>Year <Input type="number" placeholder="All years" value={year} onChange={(_, data) => setYear(data.value)} /></label>
            <label>Month <Input type="number" placeholder="All months" value={month} onChange={(_, data) => setMonth(data.value)} /></label>
          </>
        ) : module.id !== 'report-inventory' && (
          <label>Period ID <Input type="number" placeholder="All periods" value={periodId} onChange={(_, data) => setPeriodId(data.value)} /></label>
        )}
        <div className="report-actions">
          <Button appearance="secondary" onClick={() => void load()} disabled={busy}>{busy ? <Spinner size="tiny" /> : 'View report'}</Button>
          <Button appearance="primary" onClick={() => void download()} disabled={busy}>Export CSV</Button>
        </div>
      </Card>
      {loaded && (
        <Card className="panel resource-panel">
          <div className="resource-toolbar"><strong>{rows.length} report row{rows.length === 1 ? '' : 's'}</strong></div>
          {busy ? <div className="loading-state"><Spinner label="Loading report" /></div> : <DataTable rows={rows} empty="No report data found for these filters." />}
        </Card>
      )}
    </>
  )
}
