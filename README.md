# MGC Management System

A Fluent UI React application with an ASP.NET Core minimal API and SQL Server
storage for association setup, accounts, service charges, payments and receipts,
the ledger, gas meters/readings/bills, inventory, staff attendance and salaries,
reports, and notification history.

## Requirements

- Node.js 20.19 or newer
- .NET 10 SDK
- SQL Server or SQL Server LocalDB

## Database setup

1. In SSMS, run `MGC_Management.sql` to create the database schema and starter
   roles/status codes.
2. If upgrading a database created from an earlier version of the script, run
   `MGC_Management_Upgrade.sql`. It is additive and safe to rerun.
3. Configure the API connection string in
   `api\Mgc.Api\appsettings.json` or set `ConnectionStrings__MgcDatabase`.
4. Set `UseDemoData` to `false` for the SQL-backed application.

The starter scripts create schema, not association-specific buildings, flats,
contacts, billing periods, tariffs, or imported financial records. Add those
using the application after the first administrator has been bootstrapped.

For a complete local walkthrough with illustrative records, see
[`RUN_DEMO.md`](./RUN_DEMO.md) and run `MGC_DemoData.sql` after bootstrapping
the first administrator.

## Start locally

In PowerShell terminal 1:

```powershell
cd api\Mgc.Api
dotnet run
```

In terminal 2:

```powershell
cd client
npm install
npm run dev
```

Open `http://localhost:5173`. Vite proxies `/api` requests to the API at
`http://localhost:5006`. The API OpenAPI document is available at
`http://localhost:5006/openapi/v1.json` in Development.

## Initial administrator

The first account is created through a one-time bootstrap route. Set a strong
setup key before starting the API:

```powershell
$env:Bootstrap__Key = "use-a-long-random-one-time-setup-key"
```

Call the endpoint once, replacing the values:

```powershell
$setupKey = $env:Bootstrap__Key
$body = @{
  userName = "association-admin"
  password = "replace-with-a-unique-password-of-at-least-12-characters"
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

Bootstrap is allowed only while there are no accounts and requires the
`Bootstrap:Key` / `Bootstrap__Key` secret. Remove the setup key after successful
bootstrap. Development generates a temporary JWT signing key when none is set;
outside Development, configure a persistent secret of at least 32 bytes using
`Jwt__SigningKey`. Never commit setup, signing, or notification provider keys.

## Access and features

- Association administrators manage accounts and configuration.
- Accounts and association staff use the operational and finance modules
  according to the API's role policies.
- Flat owners receive read-only data from server-scoped `/api/my/...` endpoints;
  the API does not depend on client-side filtering for owner privacy.
- Bill generation uses the selected billing period and configured effective
  service-charge rates or approved gas readings and tariffs.
- Payments create ledger entries and receipts; service-charge and gas payments
  are allocated against oldest outstanding bills unless allocations are
  explicitly supplied through the API.
- Ledger entries are voided rather than deleted. Account disablement preserves
  the account record and its audit history.
- CSV exports are available for the supported reports.
- Notifications are recorded even when delivery is not configured. Configure
  `Notifications:Endpoint` / `Notifications__Endpoint` to an HTTPS provider
  accepting `{ "channel", "recipient", "message" }`; optionally configure
  `Notifications:ApiKey` / `Notifications__ApiKey` for bearer authentication.
  Delivery success or failure is recorded in notification history.

An online payment gateway is not included because no provider or payment flow
was specified. The notification endpoint is a generic integration point and
requires an association-approved provider.
