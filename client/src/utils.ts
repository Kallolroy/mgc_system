import type { RecordRow } from './types'

export const currency = new Intl.NumberFormat('en-BD', {
  style: 'currency',
  currency: 'BDT',
  maximumFractionDigits: 2,
})

export function messageFrom(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

export async function decodeResponse(response: Response) {
  if (response.status === 204) return null
  const text = await response.text()
  let data: unknown
  try {
    data = text ? JSON.parse(text) : null
  } catch {
    data = text
  }
  if (!response.ok) {
    const body = data as Record<string, unknown> | null
    throw new Error(String(body?.detail ?? body?.message ?? body?.title ?? data ?? `Request failed (${response.status})`))
  }
  return data
}

export function getRows(value: unknown): RecordRow[] {
  if (Array.isArray(value)) return value.filter((row): row is RecordRow => Boolean(row) && typeof row === 'object')
  if (value && typeof value === 'object') {
    const result = value as Record<string, unknown>
    for (const key of ['items', 'data', 'results', 'records', 'value']) {
      if (Array.isArray(result[key])) return getRows(result[key])
    }
    return [result]
  }
  return []
}

export function displayValue(value: unknown) {
  if (value == null || value === '') return '—'
  if (typeof value === 'object') return JSON.stringify(value)
  return String(value)
}

export function rowId(row: RecordRow) {
  const field = rowIdField(row)
  return field ? row[field] : undefined
}

export function rowIdField(row: RecordRow) {
  const candidates = [
    'id', 'serviceChargePaymentId', 'serviceChargeBillId', 'serviceChargeRateId', 'gasPaymentId', 'gasBillId', 'gasMeterId',
    'gasReadingId', 'gasBillingRateId', 'inventoryMovementId', 'inventoryItemId', 'staffAttendanceId', 'salaryPaymentId',
    'ledgerEntryId', 'ledgerCategoryId', 'notificationLogId', 'userId', 'buildingId', 'flatId', 'contactId', 'staffId', 'billingPeriodId',
    'code', 'attendanceStatusCode',
  ]
  return candidates.find((key) => row[key] != null) ?? Object.keys(row).find((key) => /^(id|[a-z]+Id)$/i.test(key) && row[key] != null)
}
