import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { Button, Input, Spinner } from '@fluentui/react-components'
import type { Field, Module, RecordRow } from '../types'
import { rowId } from '../utils'
import { fetchLookupOptions, optionsForField } from '../lookups'
import { SearchableSelect } from './SearchableSelect'

type RecordDialogProps = {
  module: Module
  initial: RecordRow
  existingRows: RecordRow[]
  token: string
  saving: boolean
  error: string
  onClose: () => void
  onSave: (payload: RecordRow) => void
}

export function RecordDialog({ module, initial, existingRows, token, saving, error, onClose, onSave }: RecordDialogProps) {
  const fields = (module.fields ?? []).filter((field) => !field.createOnly || rowId(initial) == null)
  const [values, setValues] = useState<Record<string, string>>(() =>
    Object.fromEntries(fields.map((field) => [
      field.name,
      initialValue(field, initial),
    ])))
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({})
  const [lookupOptions, setLookupOptions] = useState<Record<string, Awaited<ReturnType<typeof fetchLookupOptions>>>>({})
  const [lookupErrors, setLookupErrors] = useState<Record<string, string>>({})
  const initialRateHasBroadScope = module.id === 'service-rates'
    && rowId(initial) != null
    && initial.flatId == null
  const initialScopeApplied = useRef(false)
  const lookupKey = [...new Set((module.fields ?? []).flatMap((field) => field.lookup ?? []))].sort().join(',')

  useEffect(() => {
    let active = true
    const lookups = lookupKey ? lookupKey.split(',') as NonNullable<Field['lookup']>[] : []

    for (const lookup of lookups) {
      void fetchLookupOptions(lookup, token)
        .then((options) => {
          if (active) setLookupOptions((current) => ({ ...current, [lookup]: options }))
        })
        .catch((failure: unknown) => {
          if (active) setLookupErrors((current) => ({
            ...current,
            [lookup]: failure instanceof Error ? failure.message : `Unable to load ${lookup} options.`,
          }))
        })
    }

    return () => { active = false }
  }, [lookupKey, token])

  useEffect(() => {
    if (!initialRateHasBroadScope || initialScopeApplied.current || !lookupOptions.flats) return
    const flats = lookupOptions.flats.filter((option) =>
      initial.buildingId == null || option.buildingId === String(initial.buildingId))
    setValues((current) => ({ ...current, flatIds: flats.map((flat) => flat.value).join(',') }))
    initialScopeApplied.current = true
  }, [initialRateHasBroadScope, initial.buildingId, lookupOptions.flats])

  const updateValue = (name: string, value: string) => {
    setValues((current) => {
      const next = { ...current, [name]: value }
      if (name === 'roleName' && value !== 'FlatOwner') next.flatIds = ''
      for (const field of fields) {
        if (field.dependsOn === name && current[name] !== value) next[field.name] = ''
      }
      return next
    })
    setFieldErrors((current) => {
      const next = { ...current }
      delete next[name]
      for (const field of module.fields ?? []) {
        if (field.dependsOn === name) delete next[field.name]
      }
      return next
    })
  }

  const isRequired = (field: Field) =>
    field.required
    || (module.id === 'users' && rowId(initial) == null && field.name === 'password')
    || (module.id === 'users' && field.name === 'flatIds' && values.roleName === 'FlatOwner')

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const errors: Record<string, string> = {}
    const payload: RecordRow = {}
    for (const field of module.fields ?? []) {
      const value = values[field.name]?.trim()
      if (!value) {
        if (isRequired(field)) errors[field.name] = `${field.label} is required.`
        continue
      }
      if (field.name === 'flatIds') {
        payload[field.name] = value.split(',').map((part) => part.trim()).filter(Boolean).map((part) => /^\d+$/.test(part) ? Number(part) : part)
      } else if (field.type === 'number') {
        const number = Number(value)
        if (!Number.isFinite(number)) {
          errors[field.name] = `${field.label} must be a valid number.`
          continue
        }
        payload[field.name] = number
      } else if (field.type === 'boolean') {
        if (!['true', 'false'].includes(value.toLowerCase())) {
          errors[field.name] = `${field.label} must be true or false.`
          continue
        }
        payload[field.name] = value.toLowerCase() === 'true'
      } else {
        if (field.type === 'email' && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value)) {
          errors[field.name] = `${field.label} must be a valid email address.`
          continue
        }
        payload[field.name] = value
      }
    }
    if (module.id === 'service-rates' && Array.isArray(payload.flatIds) && payload.flatIds.length > 0) {
      delete payload.buildingId
    }
    if (module.id === 'users' && rowId(initial) == null && values.password && values.password.length < 12) {
      errors.password = 'Initial password must be at least 12 characters.'
    }
    const duplicates = findDuplicates(module.id, payload, initial, existingRows)
    for (const [fieldName, message] of Object.entries(duplicates)) {
      errors[fieldName] = message
    }
    if (initialRateHasBroadScope && Array.isArray(payload.flatIds)) {
      const selected = (payload.flatIds as number[]).map(String).sort()
      const allForScope = (lookupOptions.flats ?? [])
        .filter((option) => initial.buildingId == null || option.buildingId === String(initial.buildingId))
        .map((option) => option.value)
        .sort()
      if (String(payload.buildingId ?? '') === String(initial.buildingId ?? '')
        && selected.length === allForScope.length
        && selected.every((flatId, index) => flatId === allForScope[index])) {
        payload.flatIds = []
      }
    }
    setFieldErrors(errors)
    if (Object.keys(errors).length > 0) return
    onSave(payload)
  }

  return (
    <div className="dialog-backdrop" role="presentation" onMouseDown={(event) => {
      if (event.target === event.currentTarget && !saving) onClose()
    }}>
      <section aria-labelledby="dialog-title" aria-modal="true" className="record-dialog" role="dialog">
        <div className="dialog-heading">
          <div><p className="eyebrow">{module.label.toUpperCase()}</p><h2 id="dialog-title">{rowId(initial) == null ? `Add ${module.label}` : `Edit ${module.label}`}</h2></div>
          <Button appearance="subtle" onClick={onClose} aria-label="Close dialog">×</Button>
        </div>
        {error && <div className="error-banner" role="alert">{error}</div>}
        <form noValidate onSubmit={submit}>
          <div className="form-grid">
            {fields.map((field) => {
              if (module.id === 'users' && field.name === 'flatIds' && values.roleName !== 'FlatOwner') return null
              const options = optionsForField(field, values, field.lookup ? lookupOptions[field.lookup] ?? [] : [])
              const lookupError = field.lookup ? lookupErrors[field.lookup] : undefined
              const lookupLoading = Boolean(field.lookup && !lookupOptions[field.lookup] && !lookupError)
              const isSelect = Boolean(field.lookup || field.options || field.optionsByValue || field.type === 'boolean')
              const fieldError = fieldErrors[field.name]
              const controlId = `field-${module.id}-${field.name}`
              const errorId = `${controlId}-error`
              const lookupErrorId = `${controlId}-lookup-error`
              const describedBy = [fieldError && errorId, lookupError && lookupErrorId].filter(Boolean).join(' ') || undefined

              return (
                <div className={`form-field${field.name === 'description' || field.name === 'notes' ? ' wide-field' : ''}`} key={field.name}>
                  <label className="form-field-label" htmlFor={controlId}>
                    {field.label}{isRequired(field) && <span className="required-mark" aria-hidden="true"> *</span>}
                  </label>
                  {isSelect ? (
                    <SearchableSelect
                      id={controlId}
                      label={field.label}
                      options={options}
                      value={values[field.name] ?? ''}
                      onChange={(nextValue) => updateValue(field.name, nextValue)}
                      disabled={saving || lookupLoading || Boolean(lookupError)}
                      required={isRequired(field)}
                      invalid={Boolean(fieldError)}
                      describedBy={describedBy}
                      multiple={field.multiple}
                      placeholder={lookupLoading ? 'Loading options…' : `Search or select ${field.label.toLowerCase()}`}
                    />
                  ) : (
                    <Input
                      id={controlId}
                      autoComplete="off"
                      type={field.type === 'boolean' ? 'text' : field.type ?? 'text'}
                      placeholder={field.placeholder}
                      aria-invalid={Boolean(fieldError)}
                      aria-required={isRequired(field)}
                      aria-describedby={describedBy}
                      value={values[field.name] ?? ''}
                      onChange={(_, data) => updateValue(field.name, data.value)}
                    />
                  )}
                  {fieldError && <span className="field-error" id={errorId} role="alert">{fieldError}</span>}
                  {lookupError && <span className="field-error" id={lookupErrorId} role="alert">{lookupError}</span>}
                </div>
              )
            })}
          </div>
          <div className="dialog-actions">
            <Button appearance="secondary" onClick={onClose} disabled={saving}>Cancel</Button>
            <Button appearance="primary" type="submit" disabled={saving}>{saving ? <Spinner size="tiny" /> : 'Save record'}</Button>
          </div>
        </form>
      </section>
    </div>
  )
}

function findDuplicates(
  moduleId: string,
  payload: RecordRow,
  initial: RecordRow,
  existingRows: RecordRow[],
) {
  const errors: Record<string, string> = {}
  const initialId = rowId(initial)
  const others = existingRows.filter((row) => rowId(row) !== initialId)
  const text = (value: unknown) => String(value ?? '').trim().toLowerCase()
  const has = (fieldName: string, value: unknown, message: string) => {
    const normalized = text(value)
    if (normalized && others.some((row) => text(row[fieldName]) === normalized)) errors[fieldName] = message
  }

  if (moduleId === 'buildings') {
    has('code', payload.buildingCode, 'A building with this code already exists.')
  } else if (moduleId === 'flats') {
    const flatNumber = text(payload.flatNumber)
    if (flatNumber && others.some((row) =>
      String(row.buildingId ?? '') === String(payload.buildingId)
      && text(row.flatNumber) === flatNumber)) {
      errors.flatNumber = 'A flat with this number already exists in the selected building.'
    }
  } else if (moduleId === 'flat-contacts') {
    const flatId = text(payload.flatId)
    const contactId = text(payload.contactId)
    if (flatId && contactId && others.some((row) =>
      text(row.flatId) === flatId
      && text(row.contactId) === contactId)) {
      errors.contactId = 'This contact is already assigned to the selected flat.'
    }
  } else if (moduleId === 'contacts') {
    if (payload.email) has('email', payload.email, 'A contact with this email already exists.')
    if (payload.phone) has('phone', payload.phone, 'A contact with this phone number already exists.')
  } else if (moduleId === 'users') {
    has('userName', payload.userName, 'A user with this username already exists.')
    if (payload.email) has('email', payload.email, 'A user with this email already exists.')
  } else if (moduleId === 'periods') {
    has('name', payload.periodName, 'A billing period with this name already exists.')
  } else if (moduleId === 'categories') {
    const name = text(payload.categoryName)
    if (name && others.some((row) =>
      text(row.name) === name
      && text(row.entryType) === text(payload.entryType))) {
      errors.categoryName = 'A category with this name and type already exists.'
    }
  } else if (moduleId === 'gas-meters') {
    has('meterNumber', payload.meterNumber, 'A gas meter with this meter number already exists.')
  } else if (moduleId === 'inventory-items') {
    if (payload.itemIdentifier) has('itemIdentifier', payload.itemIdentifier, 'An inventory item with this identifier already exists.')
  } else if (moduleId === 'staff') {
    if (payload.email) has('email', payload.email, 'A staff member with this email already exists.')
    if (payload.phone) has('phone', payload.phone, 'A staff member with this phone number already exists.')
  } else if (moduleId === 'attendance-statuses') {
    has('code', payload.attendanceStatusCode, 'An attendance status with this code already exists.')
  }
  return errors
}

function initialValue(field: Field, initial: RecordRow) {
  const fieldValue = field.multiple ? initial[field.name] : undefined
  const value = fieldValue ?? initial[field.rowField ?? field.name]
  if (Array.isArray(value)) return value.join(',')
  const stringValue = String(value ?? '')
  return field.type === 'date' ? stringValue.match(/^\d{4}-\d{2}-\d{2}/)?.[0] ?? stringValue : stringValue
}
