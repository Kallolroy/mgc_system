/*
    MGC sample/demo data.

    Run after MGC_Management.sql and after bootstrapping the first administrator.
    Safe to rerun: demo rows are identified by their stable business keys.
    This is illustrative data only; do not use it as migrated association data.
*/

USE [MGC_Management];
GO

SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @AdminUserId int =
    (
        SELECT TOP (1) u.UserId
        FROM dbo.UserAccounts AS u
        INNER JOIN dbo.UserRoles AS ur ON ur.UserId = u.UserId
        INNER JOIN dbo.Roles AS r ON r.RoleId = ur.RoleId
        WHERE u.IsEnabled = 1 AND r.RoleName = N'AssociationAdministrator'
        ORDER BY u.UserId
    );

    IF @AdminUserId IS NULL
        THROW 51000, 'Bootstrap an AssociationAdministrator account before loading demo data.', 1;

    DECLARE @BuildingId int;
    IF NOT EXISTS (SELECT 1 FROM dbo.Buildings WHERE BuildingCode = N'DEMO-A')
        INSERT dbo.Buildings (BuildingCode, BuildingName) VALUES (N'DEMO-A', N'Demo Building A');
    SELECT @BuildingId = BuildingId FROM dbo.Buildings WHERE BuildingCode = N'DEMO-A';

    DECLARE @Flat1Id int, @Flat2Id int;
    IF NOT EXISTS (SELECT 1 FROM dbo.Flats WHERE BuildingId = @BuildingId AND FlatNumber = N'101')
        INSERT dbo.Flats (BuildingId, FlatNumber, FloorLabel) VALUES (@BuildingId, N'101', N'1');
    IF NOT EXISTS (SELECT 1 FROM dbo.Flats WHERE BuildingId = @BuildingId AND FlatNumber = N'102')
        INSERT dbo.Flats (BuildingId, FlatNumber, FloorLabel) VALUES (@BuildingId, N'102', N'1');
    SELECT @Flat1Id = FlatId FROM dbo.Flats WHERE BuildingId = @BuildingId AND FlatNumber = N'101';
    SELECT @Flat2Id = FlatId FROM dbo.Flats WHERE BuildingId = @BuildingId AND FlatNumber = N'102';

    DECLARE @Contact1Id int, @Contact2Id int;
    SELECT @Contact1Id = ContactId FROM dbo.Contacts WHERE Email = N'demo.owner101@example.test';
    IF @Contact1Id IS NULL
    BEGIN
        INSERT dbo.Contacts (FullName, Phone, Email, MailingAddress)
        VALUES (N'Demo Owner One', N'+8801000000101', N'demo.owner101@example.test', N'Demo Building A, Flat 101');
        SET @Contact1Id = CONVERT(int, SCOPE_IDENTITY());
    END;
    SELECT @Contact2Id = ContactId FROM dbo.Contacts WHERE Email = N'demo.owner102@example.test';
    IF @Contact2Id IS NULL
    BEGIN
        INSERT dbo.Contacts (FullName, Phone, Email, MailingAddress)
        VALUES (N'Demo Owner Two', N'+8801000000102', N'demo.owner102@example.test', N'Demo Building A, Flat 102');
        SET @Contact2Id = CONVERT(int, SCOPE_IDENTITY());
    END;

    IF NOT EXISTS (SELECT 1 FROM dbo.FlatContacts WHERE FlatId = @Flat1Id AND ContactId = @Contact1Id AND StartDate = '2026-01-01')
        INSERT dbo.FlatContacts (FlatId, ContactId, RelationshipType, IsPrimary, StartDate)
        VALUES (@Flat1Id, @Contact1Id, N'OWNER', 1, '2026-01-01');
    IF NOT EXISTS (SELECT 1 FROM dbo.FlatContacts WHERE FlatId = @Flat2Id AND ContactId = @Contact2Id AND StartDate = '2026-01-01')
        INSERT dbo.FlatContacts (FlatId, ContactId, RelationshipType, IsPrimary, StartDate)
        VALUES (@Flat2Id, @Contact2Id, N'OWNER', 1, '2026-01-01');

    DECLARE @PeriodId int;
    IF NOT EXISTS (SELECT 1 FROM dbo.BillingPeriods WHERE PeriodName = N'Demo November 2026')
        INSERT dbo.BillingPeriods (PeriodName, StartDate, EndDate)
        VALUES (N'Demo November 2026', '2026-11-01', '2026-11-30');
    SELECT @PeriodId = BillingPeriodId FROM dbo.BillingPeriods WHERE PeriodName = N'Demo November 2026';

    IF NOT EXISTS (SELECT 1 FROM dbo.PeriodOpeningBalances WHERE BillingPeriodId = @PeriodId)
        INSERT dbo.PeriodOpeningBalances (BillingPeriodId, OpeningBalance, RecordedByUserId, Remarks)
        VALUES (@PeriodId, 250000.00, @AdminUserId, N'Demo opening balance');
    ELSE
        UPDATE dbo.PeriodOpeningBalances SET OpeningBalance = 250000.00, RecordedByUserId = @AdminUserId,
            Remarks = N'Demo opening balance'
        WHERE BillingPeriodId = @PeriodId
          AND NOT EXISTS (SELECT 1 FROM dbo.LedgerEntries WHERE BillingPeriodId = @PeriodId AND ReceiptNumber = N'DEMO-EXP-001');

    IF NOT EXISTS (SELECT 1 FROM dbo.ServiceChargeRates WHERE BuildingId = @BuildingId AND FlatId IS NULL AND EffectiveFrom = '2026-01-01')
        INSERT dbo.ServiceChargeRates (BuildingId, EffectiveFrom, Amount, Description)
        VALUES (@BuildingId, '2026-01-01', 5000.00, N'Demo monthly service charge');

    IF NOT EXISTS (SELECT 1 FROM dbo.GasBillingRates WHERE EffectiveFrom = '2026-01-01' AND Description = N'Demo tariff')
        INSERT dbo.GasBillingRates (EffectiveFrom, UnitPrice, SystemLossPercent, Description)
        VALUES ('2026-01-01', 320.29, 6.00, N'Demo tariff');

    DECLARE @GasRateId int =
    (
        SELECT TOP (1) GasBillingRateId FROM dbo.GasBillingRates
        WHERE EffectiveFrom = '2026-01-01' AND Description = N'Demo tariff'
        ORDER BY GasBillingRateId
    );
    DECLARE @Meter1Id int, @Meter2Id int;
    IF NOT EXISTS (SELECT 1 FROM dbo.GasMeters WHERE MeterNumber = N'DEMO-METER-101')
        INSERT dbo.GasMeters (FlatId, MeterNumber, ActiveFrom) VALUES (@Flat1Id, N'DEMO-METER-101', '2026-01-01');
    IF NOT EXISTS (SELECT 1 FROM dbo.GasMeters WHERE MeterNumber = N'DEMO-METER-102')
        INSERT dbo.GasMeters (FlatId, MeterNumber, ActiveFrom) VALUES (@Flat2Id, N'DEMO-METER-102', '2026-01-01');
    SELECT @Meter1Id = GasMeterId FROM dbo.GasMeters WHERE MeterNumber = N'DEMO-METER-101';
    SELECT @Meter2Id = GasMeterId FROM dbo.GasMeters WHERE MeterNumber = N'DEMO-METER-102';

    IF NOT EXISTS (SELECT 1 FROM dbo.GasReadings WHERE GasMeterId = @Meter1Id AND ReadingDate = '2026-10-31')
        INSERT dbo.GasReadings (GasMeterId, ReadingDate, ReadingValue, RecordedByUserId, Remarks)
        VALUES (@Meter1Id, '2026-10-31', 100.000, @AdminUserId, N'Demo previous reading');
    IF NOT EXISTS (SELECT 1 FROM dbo.GasReadings WHERE GasMeterId = @Meter1Id AND ReadingDate = '2026-11-30')
        INSERT dbo.GasReadings (GasMeterId, ReadingDate, ReadingValue, RecordedByUserId, Remarks)
        VALUES (@Meter1Id, '2026-11-30', 102.561, @AdminUserId, N'Demo current reading');
    IF NOT EXISTS (SELECT 1 FROM dbo.GasReadings WHERE GasMeterId = @Meter2Id AND ReadingDate = '2026-10-31')
        INSERT dbo.GasReadings (GasMeterId, ReadingDate, ReadingValue, RecordedByUserId, Remarks)
        VALUES (@Meter2Id, '2026-10-31', 50.000, @AdminUserId, N'Demo previous reading');
    IF NOT EXISTS (SELECT 1 FROM dbo.GasReadings WHERE GasMeterId = @Meter2Id AND ReadingDate = '2026-11-30')
        INSERT dbo.GasReadings (GasMeterId, ReadingDate, ReadingValue, RecordedByUserId, Remarks)
        VALUES (@Meter2Id, '2026-11-30', 52.561, @AdminUserId, N'Demo current reading');

    IF NOT EXISTS (SELECT 1 FROM dbo.Staff WHERE FullName = N'Demo Security Officer')
        INSERT dbo.Staff (FullName, Position, Phone, EmploymentStatus, StartDate)
        VALUES (N'Demo Security Officer', N'Security', N'+8801000000201', 'ACTIVE', '2025-01-01');
    IF NOT EXISTS (SELECT 1 FROM dbo.Staff WHERE FullName = N'Demo Cleaner')
        INSERT dbo.Staff (FullName, Position, Phone, EmploymentStatus, StartDate)
        VALUES (N'Demo Cleaner', N'Cleaner', N'+8801000000202', 'ACTIVE', '2025-01-01');

    DECLARE @Staff1Id int = (SELECT TOP (1) StaffId FROM dbo.Staff WHERE FullName = N'Demo Security Officer' ORDER BY StaffId);
    DECLARE @Staff2Id int = (SELECT TOP (1) StaffId FROM dbo.Staff WHERE FullName = N'Demo Cleaner' ORDER BY StaffId);
    IF NOT EXISTS (SELECT 1 FROM dbo.StaffAttendance WHERE StaffId = @Staff1Id AND AttendanceDate = '2026-11-01')
        INSERT dbo.StaffAttendance (StaffId, AttendanceDate, AttendanceStatusCode, RecordedByUserId, Remarks)
        VALUES (@Staff1Id, '2026-11-01', 'P', @AdminUserId, N'Demo attendance');
    IF NOT EXISTS (SELECT 1 FROM dbo.StaffAttendance WHERE StaffId = @Staff1Id AND AttendanceDate = '2026-11-02')
        INSERT dbo.StaffAttendance (StaffId, AttendanceDate, AttendanceStatusCode, RecordedByUserId, Remarks)
        VALUES (@Staff1Id, '2026-11-02', 'P', @AdminUserId, N'Demo attendance');
    IF NOT EXISTS (SELECT 1 FROM dbo.StaffAttendance WHERE StaffId = @Staff2Id AND AttendanceDate = '2026-11-01')
        INSERT dbo.StaffAttendance (StaffId, AttendanceDate, AttendanceStatusCode, RecordedByUserId, Remarks)
        VALUES (@Staff2Id, '2026-11-01', 'A', @AdminUserId, N'Demo attendance');

    IF NOT EXISTS (SELECT 1 FROM dbo.InventoryItems WHERE ItemIdentifier = N'DEMO-GEN-001')
    BEGIN
        DECLARE @GeneratorId int;
        INSERT dbo.InventoryItems (ItemName, ItemIdentifier, ItemType, UnitOfMeasure, Location, ConditionName, AcquiredDate, AcquisitionCost)
        VALUES (N'Backup generator', N'DEMO-GEN-001', 'PERMANENT', N'unit', N'Utility room', N'GOOD', '2025-06-01', 180000.00);
        SET @GeneratorId = CONVERT(int, SCOPE_IDENTITY());
        INSERT dbo.InventoryMovements (InventoryItemId, MovementDate, MovementType, Quantity, ResponsiblePerson, ToLocation, Remarks, RecordedByUserId)
        VALUES (@GeneratorId, '2025-06-01', 'OPENING', 1, N'Demo administrator', N'Utility room', N'Demo opening stock', @AdminUserId);
    END;

    IF NOT EXISTS (SELECT 1 FROM dbo.LedgerCategories WHERE CategoryName = N'Demo battery sale' AND EntryType = 'INCOME')
        INSERT dbo.LedgerCategories (CategoryName, EntryType) VALUES (N'Demo battery sale', 'INCOME');
    IF NOT EXISTS (SELECT 1 FROM dbo.LedgerCategories WHERE CategoryName = N'Demo lift maintenance' AND EntryType = 'EXPENSE')
        INSERT dbo.LedgerCategories (CategoryName, EntryType) VALUES (N'Demo lift maintenance', 'EXPENSE');

    DECLARE @IncomeCategoryId int = (SELECT LedgerCategoryId FROM dbo.LedgerCategories WHERE CategoryName = N'Demo battery sale' AND EntryType = 'INCOME');
    DECLARE @ExpenseCategoryId int = (SELECT LedgerCategoryId FROM dbo.LedgerCategories WHERE CategoryName = N'Demo lift maintenance' AND EntryType = 'EXPENSE');

    IF NOT EXISTS (SELECT 1 FROM dbo.LedgerEntries WHERE ReceiptScope = N'DEMO' AND ReceiptNumber = N'DEMO-INC-001')
    BEGIN
        INSERT dbo.LedgerEntries
            (EntryType, SourceType, TransactionDate, BillingPeriodId, LedgerCategoryId, Description,
             Amount, ReceiptNumber, ReceiptScope, ReferenceNumber, CreatedByUserId)
        VALUES ('INCOME', 'OTHER_INCOME', '2026-11-10', @PeriodId, @IncomeCategoryId, N'Demo battery sale',
             5000.00, N'DEMO-INC-001', N'DEMO', N'DEMO-BATTERY', @AdminUserId);
        DECLARE @IncomeId bigint = CONVERT(bigint, SCOPE_IDENTITY());
        INSERT dbo.AuditLog (EntityName, EntityKey, ActionName, ChangedByUserId, NewValuesJson)
        VALUES (N'LedgerEntries', CONVERT(nvarchar(200), @IncomeId), 'INSERT', @AdminUserId,
            N'{"description":"Demo battery sale","amount":5000.00,"demo":true}');
    END;
    IF NOT EXISTS (SELECT 1 FROM dbo.LedgerEntries WHERE ReceiptScope = N'DEMO' AND ReceiptNumber = N'DEMO-EXP-001')
    BEGIN
        INSERT dbo.LedgerEntries
            (EntryType, SourceType, TransactionDate, BillingPeriodId, LedgerCategoryId, Description,
             Counterparty, Amount, ReceiptNumber, ReceiptScope, ReferenceNumber, CreatedByUserId)
        VALUES ('EXPENSE', 'EXPENSE', '2026-11-15', @PeriodId, @ExpenseCategoryId, N'Demo lift maintenance',
             N'Demo Lift Services', 12000.00, N'DEMO-EXP-001', N'DEMO', N'DEMO-LIFT', @AdminUserId);
        DECLARE @ExpenseId bigint = CONVERT(bigint, SCOPE_IDENTITY());
        INSERT dbo.AuditLog (EntityName, EntityKey, ActionName, ChangedByUserId, NewValuesJson)
        VALUES (N'LedgerEntries', CONVERT(nvarchar(200), @ExpenseId), 'INSERT', @AdminUserId,
            N'{"description":"Demo lift maintenance","amount":12000.00,"demo":true}');
    END;

    COMMIT TRANSACTION;

    SELECT N'Demo Building A' AS seededBuilding,
        N'Demo November 2026' AS seededPeriod,
        @BuildingId AS buildingId,
        @PeriodId AS billingPeriodId,
        @Flat1Id AS flat101Id,
        @Flat2Id AS flat102Id,
        @GasRateId AS gasRateId;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO
