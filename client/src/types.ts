import type { ReactNode } from 'react'

export type Field = {
  name: string
  rowField?: string
  label: string
  type?: 'text' | 'number' | 'date' | 'email' | 'password' | 'boolean'
  required?: boolean
  placeholder?: string
  lookup?: 'buildings' | 'flats' | 'contacts' | 'periods' | 'categories' | 'meters' | 'staff' | 'inventory' | 'roles' | 'attendanceStatuses'
  options?: Array<{ value: string; label: string }>
  optionsByValue?: Record<string, Array<{ value: string; label: string }>>
  dependsOn?: string
  multiple?: boolean
  createOnly?: boolean
}

export type Module = {
  id: string
  label: string
  endpoint?: string
  group: string
  icon: ReactNode
  fields?: Field[]
  readOnly?: boolean
  createOnly?: boolean
  deletable?: boolean
  deleteKind?: 'delete' | 'disable' | 'void'
  report?: boolean
  ownerAllowed?: boolean
  ownerEndpoint?: string
  ownerReadOnly?: boolean
  action?: 'generate-service-charges' | 'generate-gas-bills' | 'flat-contact' | 'inventory-movement' | 'attendance' | 'salary'
  description?: string
}

export type Session = {
  accessToken: string
  userId: string | number
  userName: string
  roles: string[]
  flatIds: Array<string | number>
}

export type RecordRow = Record<string, unknown>
