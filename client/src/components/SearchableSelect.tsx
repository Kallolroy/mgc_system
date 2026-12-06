import { useEffect, useState } from 'react'
import { Button, Combobox, Option } from '@fluentui/react-components'

type SelectOption = {
  value: string
  label: string
}

type SearchableSelectProps = {
  id: string
  label: string
  options: SelectOption[]
  value: string
  onChange: (value: string) => void
  disabled?: boolean
  required?: boolean
  invalid?: boolean
  describedBy?: string
  multiple?: boolean
  placeholder?: string
}

export function SearchableSelect({
  id,
  label,
  options,
  value,
  onChange,
  disabled,
  required,
  invalid,
  describedBy,
  multiple,
  placeholder,
}: SearchableSelectProps) {
  const selectedValues = value.split(',').map((item) => item.trim()).filter(Boolean)
  const [query, setQuery] = useState('')
  const [searching, setSearching] = useState(false)

  useEffect(() => {
    setSearching(false)
  }, [value])

  const selectedLabel = options.find((option) => option.value === value)?.label ?? ''

  const normalizedQuery = query.trim().toLowerCase()
  const filteredOptions = normalizedQuery
    ? options.filter((option) =>
      option.label.toLowerCase().includes(normalizedQuery)
      || option.value.toLowerCase().includes(normalizedQuery))
    : options
  const allSelected = options.length > 0 && options.every((option) => selectedValues.includes(option.value))
  const selectedLabels = options
    .filter((option) => selectedValues.includes(option.value))
    .map((option) => option.label)
    .join(', ')

  return (
    <div className="searchable-select-container">
      {multiple && (
        <div className="searchable-select-actions">
          <Button
            appearance="subtle"
            size="small"
            type="button"
            disabled={disabled || options.length === 0 || allSelected}
            aria-label={`Select all ${label}`}
            onMouseDown={(event) => event.preventDefault()}
            onClick={() => onChange(options.map((option) => option.value).join(','))}
          >
            Select all
          </Button>
          <Button
            appearance="subtle"
            size="small"
            type="button"
            disabled={disabled || selectedValues.length === 0}
            aria-label={`Clear all ${label}`}
            onMouseDown={(event) => event.preventDefault()}
            onClick={() => onChange('')}
          >
            Clear all
          </Button>
        </div>
      )}
    <Combobox
      id={id}
      className="searchable-select"
      aria-label={label}
      aria-invalid={invalid}
      aria-required={required}
      aria-describedby={describedBy}
      appearance="outline"
      autoComplete="off"
      freeform
      disabled={disabled}
      placeholder={placeholder}
      multiselect={multiple}
      selectedOptions={multiple ? selectedValues : [value].filter(Boolean)}
      value={multiple ? (searching ? query : selectedLabels) : searching ? query : selectedLabel}
      onChange={(event) => {
        setSearching(true)
        setQuery(event.currentTarget.value)
      }}
      onOptionSelect={(_, data) => {
        if (multiple) {
          onChange((data.selectedOptions ?? []).join(','))
          setQuery('')
          return
        }
        onChange(data.optionValue ?? '')
        setSearching(false)
        setQuery('')
      }}
      onFocus={() => {
        setSearching(true)
        setQuery('')
      }}
      onBlur={() => {
        setSearching(false)
        setQuery('')
      }}
    >
      {filteredOptions.map((option) => (
        <Option key={option.value} value={option.value} text={option.label}>
          {option.label}
        </Option>
      ))}
      {filteredOptions.length === 0 && (
        <Option disabled value="__no_matches" text="No matching options">
          No matching options
        </Option>
      )}
    </Combobox>
    </div>
  )
}
