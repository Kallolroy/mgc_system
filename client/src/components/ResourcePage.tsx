import { useCallback, useEffect, useMemo, useState } from 'react'
import { AddRegular, ArrowClockwiseRegular, SearchRegular } from '@fluentui/react-icons'
import { Button, Card, Input, Spinner } from '@fluentui/react-components'
import type { Module, RecordRow } from '../types'
import { decodeResponse, displayValue, getRows, messageFrom, rowId, rowIdField } from '../utils'
import { printReceipt } from '../printReceipt'
import { DataTable } from './DataTable'
import { RecordDialog } from './RecordDialog'

const listColumns: Record<string, string[]> = {
  buildings: ['code', 'name', 'isActive'],
  flats: ['buildingCode', 'flatNumber', 'floorLabel', 'isActive'],
  contacts: ['fullName', 'phone', 'email', 'mailingAddress', 'isActive'],
  'flat-contacts': ['flatNumber', 'fullName', 'relationshipType', 'isPrimary', 'startDate', 'endDate'],
  users: ['userName', 'fullName', 'email', 'roleName', 'flatIds', 'isEnabled'],
  periods: ['name', 'startDate', 'endDate', 'openingBalance', 'isClosed'],
  categories: ['name', 'entryType', 'isActive'],
  'service-rates': ['buildingName', 'flatNumber', 'effectiveFrom', 'effectiveTo', 'amount', 'description'],
  'service-bills': ['flatNumber', 'periodName', 'amountBilled', 'amountPaid', 'outstandingAmount'],
  'service-payments': ['flatNumber', 'periodName', 'amount', 'transactionDate', 'receiptNumber', 'referenceNumber', 'remarks', 'isVoided'],
  ledger: ['entryType', 'sourceType', 'transactionDate', 'periodName', 'categoryName', 'flatNumber', 'description', 'counterparty', 'amount', 'receiptNumber', 'referenceNumber', 'remarks', 'isVoided'],
  'gas-meters': ['buildingName', 'flatNumber', 'meterNumber', 'activeFrom', 'activeTo', 'isActive'],
  'gas-readings': ['meterNumber', 'flatNumber', 'readingDate', 'readingValue', 'isFlaggedForReview', 'reviewNote', 'remarks'],
  'gas-rates': ['effectiveFrom', 'effectiveTo', 'unitPrice', 'systemLossPercent', 'description'],
  'gas-bills': ['flatNumber', 'periodName', 'previousReading', 'currentReading', 'consumptionM3', 'unitPrice', 'systemLossPercent', 'gasCharge', 'additionalCharge', 'totalAmount', 'amountPaid', 'outstandingAmount'],
  'gas-payments': ['flatNumber', 'periodName', 'amount', 'transactionDate', 'receiptNumber', 'referenceNumber', 'isVoided'],
  'inventory-items': ['itemName', 'itemIdentifier', 'itemType', 'unitOfMeasure', 'location', 'conditionName', 'acquiredDate', 'acquisitionCost', 'currentQuantity', 'isActive'],
  'inventory-movements': ['itemName', 'movementDate', 'movementType', 'quantity', 'responsiblePerson', 'fromLocation', 'toLocation', 'remarks'],
  staff: ['fullName', 'position', 'phone', 'email', 'employmentStatus', 'startDate', 'endDate'],
  attendance: ['staffName', 'attendanceDate', 'statusName', 'isPresent', 'remarks'],
  'attendance-statuses': ['code', 'name', 'isPresent', 'isActive'],
  salaries: ['staffName', 'periodName', 'paymentDate', 'amount', 'referenceNumber', 'remarks', 'isVoided'],
  notifications: ['flatNumber', 'periodId', 'channel', 'recipient', 'messageType', 'message', 'deliveryStatus', 'providerReference', 'failureReason', 'sentAt', 'createdAt'],
}

type ResourcePageProps = {
  module: Module
  token: string
  isOwner: boolean
  notify: (message: string) => void
}

export function ResourcePage({ module, token, isOwner, notify }: ResourcePageProps) {
  const [rows, setRows] = useState<RecordRow[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [query, setQuery] = useState('')
  const [editing, setEditing] = useState<RecordRow | null>(null)
  const [saving, setSaving] = useState(false)
  const [pendingDeletion, setPendingDeletion] = useState<RecordRow | null>(null)
  const [deleting, setDeleting] = useState(false)
  const endpoint = isOwner ? module.ownerEndpoint ?? module.endpoint ?? '' : module.endpoint ?? ''
  const readOnly = module.readOnly || (isOwner && module.ownerReadOnly)

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const result = await decodeResponse(await fetch(endpoint, { headers: { Authorization: `Bearer ${token}` } }))
      setRows(getRows(result))
    } catch (failure) {
      setError(messageFrom(failure))
    } finally {
      setLoading(false)
    }
  }, [endpoint, token])

  useEffect(() => {
    let active = true
    fetch(endpoint, { headers: { Authorization: `Bearer ${token}` } })
      .then(decodeResponse)
      .then((result) => { if (active) setRows(getRows(result)) })
      .catch((failure: unknown) => { if (active) setError(messageFrom(failure)) })
      .finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [endpoint, token])

  const filtered = rows.filter((row) =>
    !query || Object.values(row).map(displayValue).join(' ').toLowerCase().includes(query.toLowerCase()))

  const submit = async (payload: RecordRow) => {
    setSaving(true)
    setError('')
    try {
      const id = editing ? rowId(editing) : undefined
      let url = id == null ? endpoint : `${endpoint}/${encodeURIComponent(String(id))}`
      const method = id == null ? 'POST' : 'PUT'
      let body: string | undefined = JSON.stringify(payload)

      if (module.action === 'generate-service-charges' || module.action === 'generate-gas-bills') {
        url = `${endpoint}/generate?periodId=${encodeURIComponent(String(payload.periodId))}`
        body = undefined
      } else if (module.action === 'flat-contact') {
        const request = { ...payload }
        delete request.flatId
        url = id == null
          ? `${endpoint}?flatId=${encodeURIComponent(String(payload.flatId))}`
          : `${endpoint}/${encodeURIComponent(String(id))}?flatId=${encodeURIComponent(String(payload.flatId))}`
        body = JSON.stringify(request)
      } else if (module.action === 'inventory-movement') {
        url = endpoint.replace('/movements', `/items/${encodeURIComponent(String(payload.inventoryItemId))}/movements`)
      } else if (module.action === 'attendance') {
        url = endpoint.replace('/attendance', `/${encodeURIComponent(String(payload.staffId))}/attendance`)
      } else if (module.action === 'salary') {
        url = endpoint.replace('/salaries', `/${encodeURIComponent(String(payload.staffId))}/salaries`)
      }

      if (module.id === 'users') {
        const request = { ...payload }
        if (id == null) {
          delete request.newPassword
          delete request.isEnabled
        } else {
          delete request.password
        }
        body = JSON.stringify(request)
      }

      await decodeResponse(await fetch(url, {
        method,
        headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` },
        body,
      }))
      setEditing(null)
      await load()
      notify(`${module.label} ${id == null ? 'created' : 'updated'} successfully.`)
    } catch (failure) {
      setError(messageFrom(failure))
    } finally {
      setSaving(false)
    }
  }

  const confirmRemove = async () => {
    if (!pendingDeletion) return
    const id = rowId(pendingDeletion)
    const deleteKind = module.deleteKind ?? 'delete'
    if (id == null) {
      setError('This record has no identifier and cannot be changed.')
      return
    }
    setDeleting(true)
    setError('')
    try {
      await decodeResponse(await fetch(`${endpoint}/${encodeURIComponent(String(id))}`, {
        method: 'DELETE',
        headers: { Authorization: `Bearer ${token}` },
      }))
      setPendingDeletion(null)
      await load()
      notify(`${module.label} record ${deleteKind === 'void' ? 'voided' : deleteKind === 'disable' ? 'disabled' : 'deleted'} successfully.`)
    } catch (failure) {
      setError(messageFrom(failure))
    } finally {
      setDeleting(false)
    }
  }

  const columns = useMemo(() => {
    const configured = listColumns[module.id]
    if (configured) return configured.filter((key) => rows.some((row) => key in row))
    const known = (module.fields ?? [])
      .map((field) => field.rowField ?? field.name)
      .filter((name) => rows.some((row) => name in row))
    const identifier = rows[0] ? rowIdField(rows[0]) : undefined
    return known.length
      ? [identifier, ...known].filter((key): key is string => Boolean(key)).filter((key, index, list) => list.indexOf(key) === index).slice(0, 7)
      : []
  }, [module, rows])

  return (
    <>
      <section className="page-heading">
        <div>
          <p className="eyebrow">{module.group.toUpperCase()}</p>
          <h1>{module.label}</h1>
          <p className="page-subtitle">{module.description ?? `Manage ${module.label.toLowerCase()} records and keep association information up to date.`}</p>
        </div>
        <div className="heading-actions">
          <Button appearance="secondary" icon={<ArrowClockwiseRegular />} onClick={() => { setLoading(true); void load() }} disabled={loading}>
            {module.id === 'notifications' ? 'Refresh history' : 'Refresh'}
          </Button>
          {!readOnly && !isOwner && (
            <Button appearance="primary" icon={<AddRegular />} onClick={() => setEditing({})}>
              {module.action?.startsWith('generate-') ? 'Generate bills' : module.id === 'notifications' ? 'Send notification' : 'Add record'}
            </Button>
          )}
        </div>
      </section>
      {isOwner && <div className="info-banner">Results are restricted by the server to your assigned flat(s).</div>}
      {error && <div className="error-banner" role="alert"><span>{error}</span><Button appearance="secondary" onClick={() => void load()}>Try again</Button></div>}
      {pendingDeletion && (
        <div className="inline-confirm" role="group" aria-label="Confirm record action">
          <span>
            {(module.deleteKind ?? 'delete') === 'void' ? 'Void' : (module.deleteKind ?? 'delete') === 'disable' ? 'Disable' : 'Delete'} this {module.label.toLowerCase()} record?
          </span>
          <div>
            <Button appearance="secondary" onClick={() => setPendingDeletion(null)} disabled={deleting}>Cancel</Button>
            <Button appearance="primary" onClick={() => void confirmRemove()} disabled={deleting}>
              {deleting ? <Spinner size="tiny" /> : (module.deleteKind ?? 'delete') === 'void' ? 'Confirm void' : (module.deleteKind ?? 'delete') === 'disable' ? 'Confirm disable' : 'Confirm delete'}
            </Button>
          </div>
        </div>
      )}
      <Card className="panel resource-panel">
        <div className="resource-toolbar">
          <div><strong>{filtered.length}</strong><span> {filtered.length === 1 ? 'record' : 'records'}</span></div>
          <Input aria-label={`Search ${module.label}`} contentBefore={<SearchRegular />} placeholder={`Search ${module.label.toLowerCase()}`} value={query} onChange={(_, data) => setQuery(data.value)} />
        </div>
        {loading ? (
          <div className="loading-state"><Spinner label={`Loading ${module.label.toLowerCase()}`} /></div>
        ) : (
          <DataTable
            rows={filtered}
            columns={columns}
            onEdit={!readOnly && !module.createOnly && !isOwner ? setEditing : undefined}
            onDelete={module.deletable && !isOwner ? setPendingDeletion : undefined}
            deleteLabel={(module.deleteKind ?? 'delete') === 'void' ? 'Void' : (module.deleteKind ?? 'delete') === 'disable' ? 'Disable' : 'Delete'}
            onReceipt={module.id === 'service-payments' || module.id === 'gas-payments' ? printReceipt : undefined}
            empty={`No ${module.label.toLowerCase()} found.`}
          />
        )}
      </Card>
      {editing && (
        <RecordDialog
          module={module}
          initial={editing}
          existingRows={rows}
          token={token}
          saving={saving}
          error={error}
          onClose={() => { setEditing(null); setError('') }}
          onSave={(payload) => void submit(payload)}
        />
      )}
      {isOwner && rows.length === 0 && !loading && !error && <div className="owner-empty">No records are currently available for your flat.</div>}
    </>
  )
}
