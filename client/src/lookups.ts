import type { Field, RecordRow } from './types'
import { decodeResponse, getRows } from './utils'

export type LookupOption = {
  value: string
  label: string
  groupValue?: string
  buildingId?: string
}

type LookupDefinition = {
  endpoint: string
  value: (row: RecordRow) => string
  label: (row: RecordRow) => string
  groupValue?: (row: RecordRow) => string
  buildingId?: (row: RecordRow) => string
}

const lookupDefinitions: Record<NonNullable<Field['lookup']>, LookupDefinition> = {
  buildings: {
    endpoint: '/api/buildings',
    value: (row) => String(row.id),
    label: (row) => `${row.code} — ${row.name}`,
  },
  flats: {
    endpoint: '/api/flats',
    value: (row) => String(row.id),
    label: (row) => `${row.buildingCode} · Flat ${row.flatNumber}${row.floorLabel ? ` · Floor ${row.floorLabel}` : ''}`,
    buildingId: (row) => String(row.buildingId),
  },
  contacts: {
    endpoint: '/api/contacts',
    value: (row) => String(row.id),
    label: (row) => `${row.fullName}${row.phone ? ` · ${row.phone}` : row.email ? ` · ${row.email}` : ''}`,
  },
  periods: {
    endpoint: '/api/periods',
    value: (row) => String(row.id),
    label: (row) => `${row.name} (${row.startDate} – ${row.endDate})`,
  },
  categories: {
    endpoint: '/api/categories',
    value: (row) => String(row.id),
    label: (row) => `${row.name} (${row.entryType})`,
    groupValue: (row) => String(row.entryType),
  },
  meters: {
    endpoint: '/api/gas/meters',
    value: (row) => String(row.id),
    label: (row) => `${row.buildingName} · Flat ${row.flatNumber} · ${row.meterNumber}`,
  },
  staff: {
    endpoint: '/api/staff',
    value: (row) => String(row.id),
    label: (row) => `${row.fullName}${row.position ? ` · ${row.position}` : ''}`,
  },
  inventory: {
    endpoint: '/api/inventory/items',
    value: (row) => String(row.id),
    label: (row) => `${row.itemName}${row.itemIdentifier ? ` · ${row.itemIdentifier}` : ''}`,
  },
  roles: {
    endpoint: '/api/users/roles',
    value: (row) => String(row.name),
    label: (row) => String(row.name),
  },
  attendanceStatuses: {
    endpoint: '/api/staff/attendance/statuses',
    value: (row) => String(row.code),
    label: (row) => `${row.code} — ${row.name}`,
  },
}

export async function fetchLookupOptions(
  lookup: NonNullable<Field['lookup']>,
  token: string,
): Promise<LookupOption[]> {
  const definition = lookupDefinitions[lookup]
  const response = await fetch(definition.endpoint, {
    headers: { Authorization: `Bearer ${token}` },
  })
  const rows = getRows(await decodeResponse(response))
  return rows.map((row) => ({
    value: definition.value(row),
    label: definition.label(row),
    groupValue: definition.groupValue?.(row),
    buildingId: definition.buildingId?.(row),
  }))
}

export function optionsForField(
  field: Field,
  values: Record<string, string>,
  lookupOptions: LookupOption[],
): LookupOption[] {
  if (field.dependsOn && !values[field.dependsOn] && (field.optionsByValue || field.lookup === 'categories')) {
    return []
  }
  const configured = field.optionsByValue?.[values[field.dependsOn ?? ''] ?? ''] ?? field.options
  const options: LookupOption[] = configured ?? (field.type === 'boolean'
    ? [{ value: 'true', label: 'Yes' }, { value: 'false', label: 'No' }]
    : lookupOptions)
  if (field.lookup === 'categories' && field.dependsOn && values[field.dependsOn]) {
    return options.filter((option) => option.groupValue === values[field.dependsOn!])
  }
  if (field.lookup === 'flats' && field.dependsOn === 'buildingId' && values.buildingId) {
    const buildingOptions = options.filter((option) => option.buildingId === values.buildingId)
    return buildingOptions.length > 0 ? buildingOptions : options
  }
  return options
}
