import {
  BoxRegular,
  BuildingRegular,
  CalendarLtrRegular,
  ChartMultipleRegular,
  HomeRegular,
  MoneyRegular,
  PeopleRegular,
  ReceiptRegular,
  SettingsRegular,
  WalletRegular,
} from '@fluentui/react-icons'
import type { Module } from './types'

export const modules: Module[] = [
  { id: 'overview', label: 'Overview', group: 'Workspace', icon: <HomeRegular />, ownerAllowed: true },
  { id: 'buildings', label: 'Buildings', endpoint: '/api/buildings', group: 'Association', icon: <BuildingRegular />, deletable: true, fields: [
    { name: 'buildingCode', rowField: 'code', label: 'Building code', required: true }, { name: 'buildingName', rowField: 'name', label: 'Building name', required: true }, { name: 'isActive', label: 'Active', type: 'boolean' },
  ] },
  { id: 'flats', label: 'Flats', endpoint: '/api/flats', ownerEndpoint: '/api/my/flat', group: 'Association', icon: <BuildingRegular />, ownerAllowed: true, deletable: true, fields: [
    { name: 'buildingId', label: 'Building', type: 'number', lookup: 'buildings', required: true }, { name: 'flatNumber', label: 'Flat number', required: true },
    { name: 'floorLabel', label: 'Floor / level' }, { name: 'isActive', label: 'Active', type: 'boolean' },
  ] },
  { id: 'contacts', label: 'Contacts', endpoint: '/api/contacts', group: 'Association', icon: <PeopleRegular />, deletable: true, fields: [
    { name: 'fullName', label: 'Full name', required: true }, { name: 'phone', label: 'Phone' }, { name: 'email', label: 'Email', type: 'email' },
    { name: 'mailingAddress', label: 'Mailing address' }, { name: 'isActive', label: 'Active', type: 'boolean' },
  ] },
  { id: 'flat-contacts', label: 'Flat contact assignments', endpoint: '/api/flat-contacts', group: 'Association', icon: <PeopleRegular />, action: 'flat-contact', deletable: true, fields: [
    { name: 'flatId', label: 'Flat', type: 'number', lookup: 'flats', required: true }, { name: 'contactId', label: 'Contact', type: 'number', lookup: 'contacts', required: true },
    { name: 'relationshipType', label: 'Relationship', required: true, options: [{ value: 'OWNER', label: 'Owner' }, { value: 'TENANT', label: 'Tenant' }, { value: 'OTHER', label: 'Other' }] }, { name: 'isPrimary', label: 'Primary contact', type: 'boolean', options: [{ value: 'true', label: 'Yes' }, { value: 'false', label: 'No' }] },
    { name: 'startDate', label: 'Start date', type: 'date', required: true }, { name: 'endDate', label: 'End date', type: 'date' },
  ] },
  { id: 'users', label: 'Users & roles', endpoint: '/api/users', group: 'Association', icon: <SettingsRegular />, deletable: true, deleteKind: 'disable', fields: [
    { name: 'userName', label: 'Username', required: true }, { name: 'password', label: 'Initial password (min 12 characters)', type: 'password' },
    { name: 'fullName', label: 'Full name', required: true }, { name: 'email', label: 'Email', type: 'email' },
    { name: 'roleName', label: 'Role', lookup: 'roles', required: true }, { name: 'isEnabled', label: 'Enabled', type: 'boolean', options: [{ value: 'true', label: 'Yes' }, { value: 'false', label: 'No' }] },
    { name: 'newPassword', label: 'New password (leave blank to keep current)', type: 'password' }, { name: 'flatIds', label: 'Assigned flats', lookup: 'flats', multiple: true },
  ] },
  { id: 'periods', label: 'Periods & rates', endpoint: '/api/periods', group: 'Finance', icon: <CalendarLtrRegular />, deletable: true, fields: [
    { name: 'periodName', rowField: 'name', label: 'Period name', required: true }, { name: 'startDate', label: 'Start date', type: 'date', required: true }, { name: 'endDate', label: 'End date', type: 'date', required: true }, { name: 'openingBalance', label: 'Opening balance (Tk)', type: 'number' }, { name: 'isClosed', label: 'Closed', type: 'boolean', options: [{ value: 'true', label: 'Yes' }, { value: 'false', label: 'No' }] },
  ] },
  { id: 'categories', label: 'Income & expense categories', endpoint: '/api/categories', group: 'Finance', icon: <ReceiptRegular />, deletable: true, fields: [
    { name: 'categoryName', rowField: 'name', label: 'Category name', required: true }, { name: 'entryType', label: 'Type', required: true, options: [{ value: 'INCOME', label: 'Income' }, { value: 'EXPENSE', label: 'Expense' }] }, { name: 'isActive', label: 'Active', type: 'boolean', options: [{ value: 'true', label: 'Yes' }, { value: 'false', label: 'No' }] },
  ] },
  { id: 'service-rates', label: 'Service-charge rates', endpoint: '/api/service-charges/rates', group: 'Finance', icon: <MoneyRegular />, deletable: true, fields: [
    { name: 'buildingId', label: 'Building', type: 'number', lookup: 'buildings' }, { name: 'flatIds', rowField: 'flatId', label: 'Flat', type: 'number', lookup: 'flats', multiple: true, dependsOn: 'buildingId' }, { name: 'effectiveFrom', label: 'Effective from', type: 'date', required: true }, { name: 'effectiveTo', label: 'Effective to', type: 'date' }, { name: 'amount', label: 'Amount', type: 'number', required: true }, { name: 'description', label: 'Description' },
  ] },
  { id: 'service-bills', label: 'Service-charge bills & arrears', endpoint: '/api/service-charges/bills', ownerEndpoint: '/api/my/service-charges', group: 'Finance', icon: <ReceiptRegular />, ownerAllowed: true, ownerReadOnly: true, createOnly: true, action: 'generate-service-charges', fields: [
    { name: 'periodId', label: 'Billing period', type: 'number', lookup: 'periods', required: true },
  ] },
  { id: 'service-payments', label: 'Payments & receipts', endpoint: '/api/service-charges/payments', ownerEndpoint: '/api/my/payments', group: 'Finance', icon: <WalletRegular />, ownerAllowed: true, ownerReadOnly: true, createOnly: true, fields: [
    { name: 'flatId', label: 'Flat', type: 'number', lookup: 'flats', required: true }, { name: 'billingPeriodId', label: 'Billing period', type: 'number', lookup: 'periods', required: true }, { name: 'transactionDate', label: 'Payment date', type: 'date', required: true }, { name: 'amount', label: 'Amount received', type: 'number', required: true }, { name: 'receiptNumber', label: 'Receipt number' }, { name: 'referenceNumber', label: 'Reference' }, { name: 'remarks', label: 'Remarks' },
  ] },
  { id: 'ledger', label: 'Income & expense ledger', endpoint: '/api/ledger', group: 'Finance', icon: <MoneyRegular />, createOnly: true, deletable: true, deleteKind: 'void', fields: [
    { name: 'entryType', label: 'Type', required: true, options: [{ value: 'INCOME', label: 'Income' }, { value: 'EXPENSE', label: 'Expense' }] }, { name: 'sourceType', label: 'Source type', required: true, dependsOn: 'entryType', optionsByValue: { INCOME: [{ value: 'OTHER_INCOME', label: 'Other income' }], EXPENSE: [{ value: 'EXPENSE', label: 'Expense' }] } }, { name: 'transactionDate', label: 'Date', type: 'date', required: true },
    { name: 'billingPeriodId', label: 'Billing period', type: 'number', lookup: 'periods', required: true }, { name: 'ledgerCategoryId', label: 'Category', type: 'number', lookup: 'categories', dependsOn: 'entryType', required: true }, { name: 'flatId', label: 'Flat', type: 'number', lookup: 'flats' },
    { name: 'description', label: 'Description', required: true }, { name: 'counterparty', label: 'Paid to / received from' }, { name: 'amount', label: 'Amount', type: 'number', required: true }, { name: 'receiptNumber', label: 'Receipt number' }, { name: 'referenceNumber', label: 'Reference number' }, { name: 'remarks', label: 'Remarks' },
  ] },
  { id: 'gas-meters', label: 'Gas meters', endpoint: '/api/gas/meters', group: 'Gas', icon: <SettingsRegular />, createOnly: true, deletable: true, fields: [
    { name: 'flatId', label: 'Flat', type: 'number', lookup: 'flats', required: true }, { name: 'meterNumber', label: 'Meter number', required: true }, { name: 'activeFrom', label: 'Active from', type: 'date', required: true }, { name: 'activeTo', label: 'Active to', type: 'date' }, { name: 'isActive', label: 'Active', type: 'boolean', options: [{ value: 'true', label: 'Yes' }, { value: 'false', label: 'No' }] },
  ] },
  { id: 'gas-readings', label: 'Gas readings', endpoint: '/api/gas/readings', group: 'Gas', icon: <CalendarLtrRegular />, createOnly: true, fields: [
    { name: 'meterId', label: 'Gas meter', type: 'number', lookup: 'meters', required: true }, { name: 'readingDate', label: 'Reading date', type: 'date', required: true }, { name: 'readingValue', label: 'Meter reading', type: 'number', required: true }, { name: 'remarks', label: 'Remarks' },
  ] },
  { id: 'gas-rates', label: 'Gas rates', endpoint: '/api/gas/rates', group: 'Gas', icon: <MoneyRegular />, createOnly: true, fields: [
    { name: 'effectiveFrom', label: 'Effective from', type: 'date', required: true }, { name: 'effectiveTo', label: 'Effective to', type: 'date' }, { name: 'unitPrice', label: 'Unit price', type: 'number', required: true }, { name: 'systemLossPercent', label: 'System loss %', type: 'number', required: true }, { name: 'description', label: 'Description' },
  ] },
  { id: 'gas-bills', label: 'Gas bills', endpoint: '/api/gas/bills', ownerEndpoint: '/api/my/gas-bills', group: 'Gas', icon: <ReceiptRegular />, ownerAllowed: true, ownerReadOnly: true, createOnly: true, action: 'generate-gas-bills', fields: [
    { name: 'periodId', label: 'Billing period', type: 'number', lookup: 'periods', required: true },
  ] },
  { id: 'gas-payments', label: 'Gas payments', endpoint: '/api/gas/payments', group: 'Gas', icon: <WalletRegular />, createOnly: true, fields: [
    { name: 'flatId', label: 'Flat', type: 'number', lookup: 'flats', required: true }, { name: 'billingPeriodId', label: 'Billing period', type: 'number', lookup: 'periods' }, { name: 'transactionDate', label: 'Payment date', type: 'date', required: true }, { name: 'amount', label: 'Amount paid', type: 'number', required: true }, { name: 'receiptNumber', label: 'Receipt number' }, { name: 'referenceNumber', label: 'Reference' }, { name: 'remarks', label: 'Remarks' },
  ] },
  { id: 'inventory-items', label: 'Inventory items', endpoint: '/api/inventory/items', group: 'Operations', icon: <BoxRegular />, deletable: true, fields: [
    { name: 'itemName', label: 'Item name', required: true }, { name: 'itemIdentifier', label: 'Item identifier' }, { name: 'itemType', label: 'Type', required: true, options: [{ value: 'PERMANENT', label: 'Permanent' }, { value: 'CONSUMABLE', label: 'Consumable' }] }, { name: 'unitOfMeasure', label: 'Unit of measure', required: true }, { name: 'location', label: 'Location' }, { name: 'conditionName', label: 'Condition' }, { name: 'acquiredDate', label: 'Acquired date', type: 'date' }, { name: 'acquisitionCost', label: 'Acquisition cost', type: 'number' }, { name: 'openingQuantity', label: 'Opening stock quantity', type: 'number', createOnly: true },
  ] },
  { id: 'inventory-movements', label: 'Inventory movements', endpoint: '/api/inventory/movements', group: 'Operations', icon: <BoxRegular />, createOnly: true, action: 'inventory-movement', fields: [
    { name: 'inventoryItemId', label: 'Inventory item', type: 'number', lookup: 'inventory', required: true }, { name: 'movementType', label: 'Type', required: true, options: [{ value: 'ADDITION', label: 'Addition' }, { value: 'TRANSFER', label: 'Transfer' }, { value: 'DISPOSAL', label: 'Disposal' }] }, { name: 'quantity', label: 'Quantity', type: 'number', required: true }, { name: 'movementDate', label: 'Date', type: 'date', required: true }, { name: 'responsiblePerson', label: 'Responsible person' }, { name: 'fromLocation', label: 'From location' }, { name: 'toLocation', label: 'To location' }, { name: 'remarks', label: 'Remarks' },
  ] },
  { id: 'staff', label: 'Staff & salaries', endpoint: '/api/staff', group: 'Operations', icon: <PeopleRegular />, deletable: true, fields: [
    { name: 'fullName', label: 'Full name', required: true }, { name: 'position', label: 'Position' }, { name: 'phone', label: 'Phone' }, { name: 'email', label: 'Email', type: 'email' }, { name: 'employmentStatus', label: 'Employment status', required: true, options: [{ value: 'ACTIVE', label: 'Active' }, { value: 'INACTIVE', label: 'Inactive' }, { value: 'ON_LEAVE', label: 'On leave' }] }, { name: 'startDate', label: 'Start date', type: 'date' }, { name: 'endDate', label: 'End date', type: 'date' },
  ] },
  { id: 'attendance', label: 'Staff attendance', endpoint: '/api/staff/attendance', group: 'Operations', icon: <CalendarLtrRegular />, createOnly: true, action: 'attendance', fields: [
    { name: 'staffId', label: 'Staff member', type: 'number', lookup: 'staff', required: true }, { name: 'attendanceDate', label: 'Date', type: 'date', required: true }, { name: 'attendanceStatusCode', label: 'Attendance status', lookup: 'attendanceStatuses', required: true }, { name: 'remarks', label: 'Remarks' },
  ] },
  { id: 'attendance-statuses', label: 'Attendance status codes', endpoint: '/api/staff/attendance/statuses', group: 'Operations', icon: <SettingsRegular />, createOnly: true, deletable: true, fields: [
    { name: 'attendanceStatusCode', label: 'Code', required: true }, { name: 'statusName', label: 'Status name', required: true },
    { name: 'isPresent', label: 'Counts as present', type: 'boolean', options: [{ value: 'true', label: 'Yes' }, { value: 'false', label: 'No' }] }, { name: 'isActive', label: 'Active', type: 'boolean', options: [{ value: 'true', label: 'Yes' }, { value: 'false', label: 'No' }] },
  ] },
  { id: 'salaries', label: 'Staff salaries', endpoint: '/api/staff/salaries', group: 'Operations', icon: <MoneyRegular />, createOnly: true, action: 'salary', fields: [
    { name: 'staffId', label: 'Staff member', type: 'number', lookup: 'staff', required: true }, { name: 'billingPeriodId', label: 'Billing period', type: 'number', lookup: 'periods', required: true }, { name: 'amount', label: 'Amount', type: 'number', required: true }, { name: 'paymentDate', label: 'Payment date', type: 'date', required: true }, { name: 'remarks', label: 'Remarks' }, { name: 'referenceNumber', label: 'Reference number' },
  ] },
  ...([
    ['financial', 'Financial report'],
    ['service-charges', 'Service-charge report'],
    ['ledger', 'Ledger report'],
    ['gas', 'Gas report'],
    ['inventory', 'Inventory report'],
    ['attendance', 'Attendance report'],
    ['salaries', 'Salary report'],
  ] as const).map(([name, label]) => ({
    id: `report-${name}`, label, endpoint: `/api/reports/${name}`, group: 'Reports', icon: <ChartMultipleRegular />, report: true,
    description: 'Filter the report by period and download a CSV export.',
  })),
  { id: 'notifications', label: 'Send notification', endpoint: '/api/notifications', group: 'Workspace', icon: <ReceiptRegular />, createOnly: true, fields: [
    { name: 'flatId', label: 'Flat', type: 'number', lookup: 'flats', required: true }, { name: 'billingPeriodId', label: 'Billing period', type: 'number', lookup: 'periods' },
    { name: 'channel', label: 'Channel', required: true, options: [{ value: 'SMS', label: 'SMS' }, { value: 'EMAIL', label: 'Email' }] }, { name: 'messageType', label: 'Message type', required: true, options: [{ value: 'SERVICE_CHARGE', label: 'Service charge' }, { value: 'GAS_BILL', label: 'Gas bill' }] },
  ], description: 'Send a service-charge or gas-bill reminder and review delivery history.' },
]
