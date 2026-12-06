# Run MGC with sample data

This guide creates a local SQL Server database, bootstraps the first administrator,
loads illustrative sample records, and starts the React application. Demo data is
for development only; it is not association financial data.

## Requirements

- SQL Server LocalDB or SQL Server
- .NET 10 SDK
- Node.js 20.19 or newer
- PowerShell

## 1. Create the database schema

Open `MGC_Management.sql` in SQL Server Management Studio (SSMS) and execute it.
This creates the `MGC_Management` database and schema. If you have an earlier
schema version, run `MGC_Management_Upgrade.sql` after the main schema script.

The default connection string in `api\Mgc.Api\appsettings.json` is configured
for `(localdb)\MSSQLLocalDB`. If you use another SQL Server, update that
connection string or set `ConnectionStrings__MgcDatabase`.

## 2. Start the API and bootstrap the administrator

In PowerShell terminal 1:

```powershell
cd E:\mgc_management_system\api\Mgc.Api
$env:Bootstrap__Key = "replace-with-a-long-random-one-time-key"
dotnet run
```

In PowerShell terminal 2, bootstrap an admin. Replace the sample password with
a unique password of at least 12 characters:

```powershell
Invoke-RestMethod -Uri "http://localhost:5006/api/health"

$setupKey = "replace-with-a-long-random-one-time-key"
$body = @{
  userName = "association-admin"
  password = "replace-with-a-unique-password"
  fullName = "Association Administrator"
  email = "admin@example.com"
} | ConvertTo-Json

Invoke-RestMethod `
  -Method Post `
  -Uri "http://localhost:5006/api/auth/bootstrap" `
  -Headers @{ "X-MGC-Setup-Key" = $setupKey } `
  -ContentType "application/json" `
  -Body $body
```

Bootstrap works only once, while there are no accounts in the database. Keep
terminal 1 running. The API uses an ephemeral JWT key in Development unless
`Jwt__SigningKey` is configured, so active login sessions expire if the API is
restarted.

If PowerShell reports that the connection was closed, first check that the
health request above succeeds and that terminal 1 still shows the API listening
on `http://localhost:5006`. The `Bootstrap__Key` value set in terminal 1 must
exactly match `$setupKey` in terminal 2. A normal HTTP error response means the
API is reachable:

- `401 Unauthorized`: the setup key is missing or does not match.
- `409 Conflict`: an account already exists, or setup was already completed.
- `503 Database Unavailable`: verify SQL Server is running, the connection
  string is correct, and `MGC_Management.sql` was executed successfully.

Do not post the setup key or administrator password when asking for help.

## 3. Load the sample records

After the administrator is created, execute `MGC_DemoData.sql` in SSMS. It is
safe to rerun and adds a demo building, flats, owner contacts, a November 2026
billing period, service-charge and gas rates, meter readings, staff attendance,
inventory, sample income and expense entries, and audit entries for the sample
ledger records.

The script does not create owner login accounts. To add them, sign in as the
administrator and use **Association → Users & roles**, assign the `FlatOwner`
role, and assign the relevant flat ID. An owner account must have at least one
flat assigned.

## 4. Generate the demo bills

Start the client and sign in as the administrator:

```powershell
cd E:\mgc_management_system\client
npm install
npm run dev
```

Open [http://localhost:5173](http://localhost:5173). In the application:

1. Open **Finance → Service-charge bills & arrears** and generate bills for
   billing period ID shown by the SQL seed script.
2. Open **Gas → Gas bills** and generate bills for the same period. The sample
   readings are 2.561 m³ per flat and the configured demo tariff is Tk 320.29/m³
   with 6% system loss.
3. Use **Finance → Reports** and **Operations** to view the seeded financial,
   inventory, staff and attendance data.
4. To demonstrate payments and receipts, create a payment under **Payments &
   receipts** or **Gas payments** after bills have been generated.

The period ID is also available in **Finance → Periods & rates**. Do not generate
the same period's bills more than once; each flat can have only one bill for a
given period.

## 5. Resetting the demo

For a clean reset, drop the local `MGC_Management` database and rerun
`MGC_Management.sql`, bootstrap the administrator again, then execute
`MGC_DemoData.sql`. Do not use this reset procedure on a database containing
real association data.
