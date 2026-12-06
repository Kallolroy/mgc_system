import { Button, Tooltip } from '@fluentui/react-components'
import { DeleteRegular, EditRegular, PrintRegular } from '@fluentui/react-icons'
import type { RecordRow } from '../types'
import { displayValue, rowId } from '../utils'

type DataTableProps = {
  rows: RecordRow[]
  columns?: string[]
  onEdit?: (row: RecordRow) => void
  onDelete?: (row: RecordRow) => void
  onReceipt?: (row: RecordRow) => void
  deleteLabel?: string
  empty: string
}

export function DataTable({
  rows,
  columns,
  onEdit,
  onDelete,
  onReceipt,
  deleteLabel = 'Delete',
  empty,
}: DataTableProps) {
  const keys = columns?.length
    ? columns
    : [...new Set(rows.flatMap((row) => Object.keys(row)))].filter((key) => !/password|token|secret/i.test(key))
  const visibleKeys = keys.filter((key) => !/password|token|secret/i.test(key))
  const hasActions = Boolean(onEdit || onDelete || onReceipt)

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            {visibleKeys.map((key) => (
              <th key={key}>{key.replace(/([A-Z])/g, ' $1').replace(/^./, (letter) => letter.toUpperCase())}</th>
            ))}
            {hasActions && <th className="actions-heading">ACTIONS</th>}
          </tr>
        </thead>
        <tbody>
          {rows.map((row, index) => (
            <tr key={String(rowId(row) ?? index)}>
              {visibleKeys.map((key) => (
                <td key={key}>{displayValue(row[key])}</td>
              ))}
              {hasActions && (
                <td className="row-actions">
                  {onReceipt && (
                    <Tooltip content="Print receipt" relationship="label">
                      <Button
                        size="small"
                        appearance="subtle"
                        icon={<PrintRegular />}
                        aria-label="Print receipt"
                        onClick={() => onReceipt(row)}
                      />
                    </Tooltip>
                  )}
                  {onEdit && (
                    <Tooltip content="Edit" relationship="label">
                      <Button
                        size="small"
                        appearance="subtle"
                        icon={<EditRegular />}
                        aria-label="Edit"
                        onClick={() => onEdit(row)}
                      />
                    </Tooltip>
                  )}
                  {onDelete && (
                    <Tooltip content={deleteLabel} relationship="label">
                      <Button
                        size="small"
                        appearance="subtle"
                        icon={<DeleteRegular />}
                        aria-label={deleteLabel}
                        onClick={() => onDelete(row)}
                      />
                    </Tooltip>
                  )}
                </td>
              )}
            </tr>
          ))}
          {rows.length === 0 && (
            <tr>
              <td className="table-empty" colSpan={Math.max(1, visibleKeys.length + (hasActions ? 1 : 0))}>{empty}</td>
            </tr>
          )}
        </tbody>
      </table>
    </div>
  )
}
