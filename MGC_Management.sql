/*
    Muzaffar Garden City Owners Association Management System
    SQL Server schema generated from BRS_MGC.md

    Run this script in SQL Server Management Studio. It creates the
    MGC_Management database if it does not already exist.

    This script creates an empty schema; it does not import workbook data.
    Application code should validate effective-rate selection, populate audit
    records, and enforce role/flat-level access on every operation.
*/

IF DB_ID(N'MGC_Management') IS NULL
BEGIN
    EXEC(N'CREATE DATABASE [MGC_Management]');
END;
GO

USE [MGC_Management];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE TABLE dbo.Buildings
(
    BuildingId       int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Buildings PRIMARY KEY,
    BuildingCode     nvarchar(30) NOT NULL,
    BuildingName     nvarchar(150) NOT NULL,
    IsActive         bit NOT NULL CONSTRAINT DF_Buildings_IsActive DEFAULT (1),
    CreatedAtUtc     datetime2(0) NOT NULL CONSTRAINT DF_Buildings_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT UQ_Buildings_BuildingCode UNIQUE (BuildingCode)
);
GO

CREATE TABLE dbo.Flats
(
    FlatId           int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Flats PRIMARY KEY,
    BuildingId       int NOT NULL,
    FlatNumber       nvarchar(30) NOT NULL,
    FloorLabel       nvarchar(30) NULL,
    IsActive         bit NOT NULL CONSTRAINT DF_Flats_IsActive DEFAULT (1),
    CreatedAtUtc     datetime2(0) NOT NULL CONSTRAINT DF_Flats_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT FK_Flats_Buildings FOREIGN KEY (BuildingId) REFERENCES dbo.Buildings (BuildingId),
    CONSTRAINT UQ_Flats_Building_FlatNumber UNIQUE (BuildingId, FlatNumber)
);
GO

CREATE TABLE dbo.Contacts
(
    ContactId        int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Contacts PRIMARY KEY,
    FullName         nvarchar(200) NOT NULL,
    Phone            nvarchar(40) NULL,
    Email            nvarchar(254) NULL,
    MailingAddress   nvarchar(500) NULL,
    IsActive         bit NOT NULL CONSTRAINT DF_Contacts_IsActive DEFAULT (1),
    CreatedAtUtc     datetime2(0) NOT NULL CONSTRAINT DF_Contacts_CreatedAtUtc DEFAULT (SYSUTCDATETIME())
);
GO

CREATE TABLE dbo.FlatContacts
(
    FlatContactId    int IDENTITY(1,1) NOT NULL CONSTRAINT PK_FlatContacts PRIMARY KEY,
    FlatId           int NOT NULL,
    ContactId        int NOT NULL,
    RelationshipType nvarchar(30) NOT NULL,
    IsPrimary        bit NOT NULL CONSTRAINT DF_FlatContacts_IsPrimary DEFAULT (0),
    StartDate        date NOT NULL,
    EndDate          date NULL,
    CONSTRAINT FK_FlatContacts_Flats FOREIGN KEY (FlatId) REFERENCES dbo.Flats (FlatId),
    CONSTRAINT FK_FlatContacts_Contacts FOREIGN KEY (ContactId) REFERENCES dbo.Contacts (ContactId),
    CONSTRAINT CK_FlatContacts_Dates CHECK (EndDate IS NULL OR EndDate >= StartDate)
);
GO

CREATE INDEX IX_FlatContacts_Flat_Dates ON dbo.FlatContacts (FlatId, StartDate, EndDate);
GO

CREATE TABLE dbo.Roles
(
    RoleId           int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Roles PRIMARY KEY,
    RoleName         nvarchar(50) NOT NULL,
    Description      nvarchar(250) NULL,
    CONSTRAINT UQ_Roles_RoleName UNIQUE (RoleName)
);
GO

INSERT INTO dbo.Roles (RoleName, Description)
VALUES
    (N'AssociationAdministrator', N'Configure the association and manage records'),
    (N'AccountsStaff', N'Record and review collections, expenses, and reports'),
    (N'FlatOwner', N'Read-only access to information authorized for the owner''s flat'),
    (N'AssociationManagement', N'View association-level summaries and reports');
GO

CREATE TABLE dbo.UserAccounts
(
    UserId           int IDENTITY(1,1) NOT NULL CONSTRAINT PK_UserAccounts PRIMARY KEY,
    ContactId        int NULL,
    UserName         nvarchar(100) NOT NULL,
    PasswordHash     varbinary(512) NULL,
    IsEnabled        bit NOT NULL CONSTRAINT DF_UserAccounts_IsEnabled DEFAULT (1),
    CreatedAtUtc     datetime2(0) NOT NULL CONSTRAINT DF_UserAccounts_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT FK_UserAccounts_Contacts FOREIGN KEY (ContactId) REFERENCES dbo.Contacts (ContactId),
    CONSTRAINT UQ_UserAccounts_UserName UNIQUE (UserName)
);
GO

CREATE UNIQUE INDEX UX_UserAccounts_Contact
    ON dbo.UserAccounts (ContactId)
    WHERE ContactId IS NOT NULL;
GO

CREATE TABLE dbo.UserRoles
(
    UserId           int NOT NULL,
    RoleId           int NOT NULL,
    AssignedAtUtc    datetime2(0) NOT NULL CONSTRAINT DF_UserRoles_AssignedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_UserRoles PRIMARY KEY (UserId, RoleId),
    CONSTRAINT FK_UserRoles_UserAccounts FOREIGN KEY (UserId) REFERENCES dbo.UserAccounts (UserId),
    CONSTRAINT FK_UserRoles_Roles FOREIGN KEY (RoleId) REFERENCES dbo.Roles (RoleId)
);
GO

CREATE TABLE dbo.UserFlatAccess
(
    UserId           int NOT NULL,
    FlatId           int NOT NULL,
    GrantedAtUtc     datetime2(0) NOT NULL CONSTRAINT DF_UserFlatAccess_GrantedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_UserFlatAccess PRIMARY KEY (UserId, FlatId),
    CONSTRAINT FK_UserFlatAccess_UserAccounts FOREIGN KEY (UserId) REFERENCES dbo.UserAccounts (UserId),
    CONSTRAINT FK_UserFlatAccess_Flats FOREIGN KEY (FlatId) REFERENCES dbo.Flats (FlatId)
);
GO

CREATE TABLE dbo.BillingPeriods
(
    BillingPeriodId  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_BillingPeriods PRIMARY KEY,
    PeriodName       nvarchar(50) NOT NULL,
    StartDate        date NOT NULL,
    EndDate          date NOT NULL,
    IsClosed         bit NOT NULL CONSTRAINT DF_BillingPeriods_IsClosed DEFAULT (0),
    CreatedAtUtc     datetime2(0) NOT NULL CONSTRAINT DF_BillingPeriods_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT CK_BillingPeriods_Dates CHECK (EndDate >= StartDate),
    CONSTRAINT UQ_BillingPeriods_Name UNIQUE (PeriodName),
    CONSTRAINT UQ_BillingPeriods_Dates UNIQUE (StartDate, EndDate)
);
GO

CREATE TABLE dbo.LedgerCategories
(
    LedgerCategoryId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LedgerCategories PRIMARY KEY,
    CategoryName     nvarchar(100) NOT NULL,
    EntryType        varchar(10) NOT NULL,
    IsActive         bit NOT NULL CONSTRAINT DF_LedgerCategories_IsActive DEFAULT (1),
    CONSTRAINT CK_LedgerCategories_EntryType CHECK (EntryType IN ('INCOME', 'EXPENSE')),
    CONSTRAINT UQ_LedgerCategories_Name_Type UNIQUE (CategoryName, EntryType)
);
GO

INSERT INTO dbo.LedgerCategories (CategoryName, EntryType)
VALUES
    (N'Service charge', 'INCOME'),
    (N'Gas bill', 'INCOME'),
    (N'Staff salaries', 'EXPENSE');
GO

CREATE TABLE dbo.LedgerEntries
(
    LedgerEntryId   bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_LedgerEntries PRIMARY KEY,
    EntryType       varchar(10) NOT NULL,
    SourceType      varchar(30) NOT NULL,
    TransactionDate date NOT NULL,
    BillingPeriodId int NULL,
    LedgerCategoryId int NOT NULL,
    FlatId          int NULL,
    StaffId         int NULL,
    Description     nvarchar(500) NOT NULL,
    Counterparty    nvarchar(200) NULL,
    ServiceStartDate date NULL,
    ServiceEndDate  date NULL,
    Amount          decimal(19,4) NOT NULL,
    ReceiptNumber   nvarchar(50) NULL,
    ReceiptScope    nvarchar(50) NOT NULL CONSTRAINT DF_LedgerEntries_ReceiptScope DEFAULT (N'GENERAL'),
    ReferenceNumber nvarchar(100) NULL,
    Remarks         nvarchar(1000) NULL,
    IsVoided        bit NOT NULL CONSTRAINT DF_LedgerEntries_IsVoided DEFAULT (0),
    VoidedAtUtc     datetime2(0) NULL,
    VoidedByUserId  int NULL,
    CreatedAtUtc    datetime2(0) NOT NULL CONSTRAINT DF_LedgerEntries_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CreatedByUserId int NULL,
    ModifiedAtUtc   datetime2(0) NULL,
    ModifiedByUserId int NULL,
    CONSTRAINT FK_LedgerEntries_Periods FOREIGN KEY (BillingPeriodId) REFERENCES dbo.BillingPeriods (BillingPeriodId),
    CONSTRAINT FK_LedgerEntries_Categories FOREIGN KEY (LedgerCategoryId) REFERENCES dbo.LedgerCategories (LedgerCategoryId),
    CONSTRAINT FK_LedgerEntries_Flats FOREIGN KEY (FlatId) REFERENCES dbo.Flats (FlatId),
    CONSTRAINT FK_LedgerEntries_CreatedBy FOREIGN KEY (CreatedByUserId) REFERENCES dbo.UserAccounts (UserId),
    CONSTRAINT FK_LedgerEntries_ModifiedBy FOREIGN KEY (ModifiedByUserId) REFERENCES dbo.UserAccounts (UserId),
    CONSTRAINT FK_LedgerEntries_VoidedBy FOREIGN KEY (VoidedByUserId) REFERENCES dbo.UserAccounts (UserId),
    CONSTRAINT CK_LedgerEntries_EntryType CHECK (EntryType IN ('INCOME', 'EXPENSE')),
    CONSTRAINT CK_LedgerEntries_SourceType CHECK (SourceType IN
        ('SERVICE_CHARGE', 'GAS_BILL', 'OTHER_INCOME', 'EXPENSE', 'SALARY')),
    CONSTRAINT CK_LedgerEntries_SourceEntryType CHECK
        ((SourceType IN ('SERVICE_CHARGE', 'GAS_BILL', 'OTHER_INCOME') AND EntryType = 'INCOME')
         OR (SourceType IN ('EXPENSE', 'SALARY') AND EntryType = 'EXPENSE')),
    CONSTRAINT CK_LedgerEntries_Amount CHECK (Amount > 0),
    CONSTRAINT CK_LedgerEntries_ServiceDates CHECK
        (ServiceEndDate IS NULL OR ServiceStartDate IS NULL OR ServiceEndDate >= ServiceStartDate),
    CONSTRAINT CK_LedgerEntries_Voided CHECK
        ((IsVoided = 0 AND VoidedAtUtc IS NULL AND VoidedByUserId IS NULL)
         OR (IsVoided = 1 AND VoidedAtUtc IS NOT NULL)),
    CONSTRAINT UQ_LedgerEntries_Id_EntryType UNIQUE (LedgerEntryId, EntryType)
);
GO

CREATE INDEX IX_LedgerEntries_Period_Type_Date
    ON dbo.LedgerEntries (BillingPeriodId, EntryType, TransactionDate)
    INCLUDE (Amount, IsVoided, LedgerCategoryId);
GO

CREATE UNIQUE INDEX UX_LedgerEntries_Receipt
    ON dbo.LedgerEntries (ReceiptScope, ReceiptNumber)
    WHERE ReceiptNumber IS NOT NULL;
GO

CREATE TABLE dbo.ServiceChargeRates
(
    ServiceChargeRateId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ServiceChargeRates PRIMARY KEY,
    BuildingId       int NULL,
    FlatId           int NULL,
    EffectiveFrom    date NOT NULL,
    EffectiveTo      date NULL,
    Amount           decimal(19,4) NOT NULL,
    Description      nvarchar(250) NULL,
    CreatedAtUtc     datetime2(0) NOT NULL CONSTRAINT DF_ServiceChargeRates_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT FK_ServiceChargeRates_Buildings FOREIGN KEY (BuildingId) REFERENCES dbo.Buildings (BuildingId),
    CONSTRAINT FK_ServiceChargeRates_Flats FOREIGN KEY (FlatId) REFERENCES dbo.Flats (FlatId),
    CONSTRAINT CK_ServiceChargeRates_Scope CHECK (BuildingId IS NULL OR FlatId IS NULL),
    CONSTRAINT CK_ServiceChargeRates_Dates CHECK (EffectiveTo IS NULL OR EffectiveTo >= EffectiveFrom),
    CONSTRAINT CK_ServiceChargeRates_Amount CHECK (Amount >= 0)
);
GO

CREATE INDEX IX_ServiceChargeRates_Effective
    ON dbo.ServiceChargeRates (EffectiveFrom, EffectiveTo, BuildingId, FlatId);
GO

CREATE TABLE dbo.ServiceChargeBills
(
    ServiceChargeBillId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ServiceChargeBills PRIMARY KEY,
    FlatId           int NOT NULL,
    BillingPeriodId  int NOT NULL,
    ServiceChargeRateId int NULL,
    AmountBilled     decimal(19,4) NOT NULL,
    IssuedAtUtc      datetime2(0) NOT NULL CONSTRAINT DF_ServiceChargeBills_IssuedAtUtc DEFAULT (SYSUTCDATETIME()),
    IssuedByUserId   int NULL,
    Remarks          nvarchar(500) NULL,
    CONSTRAINT FK_ServiceChargeBills_Flats FOREIGN KEY (FlatId) REFERENCES dbo.Flats (FlatId),
    CONSTRAINT FK_ServiceChargeBills_Periods FOREIGN KEY (BillingPeriodId) REFERENCES dbo.BillingPeriods (BillingPeriodId),
    CONSTRAINT FK_ServiceChargeBills_Rates FOREIGN KEY (ServiceChargeRateId) REFERENCES dbo.ServiceChargeRates (ServiceChargeRateId),
    CONSTRAINT FK_ServiceChargeBills_IssuedBy FOREIGN KEY (IssuedByUserId) REFERENCES dbo.UserAccounts (UserId),
    CONSTRAINT CK_ServiceChargeBills_Amount CHECK (AmountBilled >= 0),
    CONSTRAINT UQ_ServiceChargeBills_Flat_Period UNIQUE (FlatId, BillingPeriodId)
);
GO

CREATE TABLE dbo.ServiceChargePayments
(
    ServiceChargePaymentId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ServiceChargePayments PRIMARY KEY,
    LedgerEntryId   bigint NOT NULL,
    EntryType       varchar(10) NOT NULL CONSTRAINT DF_ServiceChargePayments_EntryType DEFAULT ('INCOME'),
    CONSTRAINT FK_ServiceChargePayments_LedgerEntry FOREIGN KEY (LedgerEntryId, EntryType)
        REFERENCES dbo.LedgerEntries (LedgerEntryId, EntryType),
    CONSTRAINT CK_ServiceChargePayments_EntryType CHECK (EntryType = 'INCOME'),
    CONSTRAINT UQ_ServiceChargePayments_LedgerEntry UNIQUE (LedgerEntryId)
);
GO

CREATE TABLE dbo.ServiceChargePaymentAllocations
(
    ServiceChargePaymentId bigint NOT NULL,
    ServiceChargeBillId bigint NOT NULL,
    AmountApplied    decimal(19,4) NOT NULL,
    CONSTRAINT PK_ServiceChargePaymentAllocations PRIMARY KEY (ServiceChargePaymentId, ServiceChargeBillId),
    CONSTRAINT FK_ServiceChargePaymentAllocations_Payments FOREIGN KEY (ServiceChargePaymentId)
        REFERENCES dbo.ServiceChargePayments (ServiceChargePaymentId),
    CONSTRAINT FK_ServiceChargePaymentAllocations_Bills FOREIGN KEY (ServiceChargeBillId)
        REFERENCES dbo.ServiceChargeBills (ServiceChargeBillId),
    CONSTRAINT CK_ServiceChargePaymentAllocations_Amount CHECK (AmountApplied > 0)
);
GO

CREATE TABLE dbo.GasMeters
(
    GasMeterId       int IDENTITY(1,1) NOT NULL CONSTRAINT PK_GasMeters PRIMARY KEY,
    FlatId           int NOT NULL,
    MeterNumber      nvarchar(50) NOT NULL,
    ActiveFrom       date NOT NULL,
    ActiveTo         date NULL,
    IsActive         bit NOT NULL CONSTRAINT DF_GasMeters_IsActive DEFAULT (1),
    CONSTRAINT FK_GasMeters_Flats FOREIGN KEY (FlatId) REFERENCES dbo.Flats (FlatId),
    CONSTRAINT CK_GasMeters_Dates CHECK (ActiveTo IS NULL OR ActiveTo >= ActiveFrom),
    CONSTRAINT UQ_GasMeters_MeterNumber UNIQUE (MeterNumber),
    CONSTRAINT UQ_GasMeters_Meter_Flat UNIQUE (GasMeterId, FlatId)
);
GO

CREATE TABLE dbo.GasReadings
(
    GasReadingId    bigint IDENTITY(1,1) NOT NULL,
    GasMeterId      int NOT NULL,
    ReadingDate     date NOT NULL,
    ReadingValue    decimal(19,3) NOT NULL,
    IsFlaggedForReview bit NOT NULL CONSTRAINT DF_GasReadings_IsFlaggedForReview DEFAULT (0),
    ReviewNote      nvarchar(500) NULL,
    RecordedAtUtc   datetime2(0) NOT NULL CONSTRAINT DF_GasReadings_RecordedAtUtc DEFAULT (SYSUTCDATETIME()),
    RecordedByUserId int NULL,
    Remarks         nvarchar(500) NULL,
    CONSTRAINT PK_GasReadings PRIMARY KEY (GasReadingId),
    CONSTRAINT FK_GasReadings_Meters FOREIGN KEY (GasMeterId) REFERENCES dbo.GasMeters (GasMeterId),
    CONSTRAINT FK_GasReadings_RecordedBy FOREIGN KEY (RecordedByUserId) REFERENCES dbo.UserAccounts (UserId),
    CONSTRAINT CK_GasReadings_ReadingValue CHECK (ReadingValue >= 0),
    CONSTRAINT UQ_GasReadings_Meter_Reading UNIQUE (GasMeterId, GasReadingId),
    CONSTRAINT UQ_GasReadings_Meter_Date UNIQUE (GasMeterId, ReadingDate)
);
GO

CREATE TABLE dbo.GasBillingRates
(
    GasBillingRateId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_GasBillingRates PRIMARY KEY,
    EffectiveFrom    date NOT NULL,
    EffectiveTo      date NULL,
    UnitPrice        decimal(19,4) NOT NULL,
    SystemLossPercent decimal(9,4) NOT NULL,
    Description      nvarchar(250) NULL,
    CreatedAtUtc     datetime2(0) NOT NULL CONSTRAINT DF_GasBillingRates_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT CK_GasBillingRates_Dates CHECK (EffectiveTo IS NULL OR EffectiveTo >= EffectiveFrom),
    CONSTRAINT CK_GasBillingRates_UnitPrice CHECK (UnitPrice >= 0),
    CONSTRAINT CK_GasBillingRates_SystemLossPercent CHECK (SystemLossPercent >= 0 AND SystemLossPercent <= 100)
);
GO

CREATE INDEX IX_GasBillingRates_Effective ON dbo.GasBillingRates (EffectiveFrom, EffectiveTo);
GO

CREATE TABLE dbo.GasBills
(
    GasBillId        bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_GasBills PRIMARY KEY,
    FlatId           int NOT NULL,
    GasMeterId       int NOT NULL,
    BillingPeriodId  int NOT NULL,
    PreviousReadingId bigint NOT NULL,
    CurrentReadingId bigint NOT NULL,
    PreviousReading  decimal(19,3) NOT NULL,
    CurrentReading   decimal(19,3) NOT NULL,
    ConsumptionM3    AS CONVERT(decimal(19,3), CurrentReading - PreviousReading) PERSISTED,
    GasBillingRateId int NULL,
    UnitPrice        decimal(19,4) NOT NULL,
    SystemLossPercent decimal(9,4) NOT NULL,
    GasCharge        AS CONVERT(decimal(19,4), (CurrentReading - PreviousReading) * UnitPrice) PERSISTED,
    SystemLossCharge AS CONVERT(decimal(19,4),
        ((CurrentReading - PreviousReading) * UnitPrice) * (SystemLossPercent / 100.0)) PERSISTED,
    TotalAmount      AS CONVERT(decimal(19,4),
        ((CurrentReading - PreviousReading) * UnitPrice)
        + (((CurrentReading - PreviousReading) * UnitPrice) * (SystemLossPercent / 100.0))) PERSISTED,
    IssuedAtUtc      datetime2(0) NOT NULL CONSTRAINT DF_GasBills_IssuedAtUtc DEFAULT (SYSUTCDATETIME()),
    IssuedByUserId   int NULL,
    Remarks          nvarchar(500) NULL,
    CONSTRAINT FK_GasBills_Flats FOREIGN KEY (FlatId) REFERENCES dbo.Flats (FlatId),
    CONSTRAINT FK_GasBills_Meter_Flat FOREIGN KEY (GasMeterId, FlatId) REFERENCES dbo.GasMeters (GasMeterId, FlatId),
    CONSTRAINT FK_GasBills_Periods FOREIGN KEY (BillingPeriodId) REFERENCES dbo.BillingPeriods (BillingPeriodId),
    CONSTRAINT FK_GasBills_PreviousReading FOREIGN KEY (GasMeterId, PreviousReadingId)
        REFERENCES dbo.GasReadings (GasMeterId, GasReadingId),
    CONSTRAINT FK_GasBills_CurrentReading FOREIGN KEY (GasMeterId, CurrentReadingId)
        REFERENCES dbo.GasReadings (GasMeterId, GasReadingId),
    CONSTRAINT FK_GasBills_Rates FOREIGN KEY (GasBillingRateId) REFERENCES dbo.GasBillingRates (GasBillingRateId),
    CONSTRAINT FK_GasBills_IssuedBy FOREIGN KEY (IssuedByUserId) REFERENCES dbo.UserAccounts (UserId),
    CONSTRAINT CK_GasBills_Readings CHECK (CurrentReading >= PreviousReading),
    CONSTRAINT CK_GasBills_DifferentReadings CHECK (CurrentReadingId <> PreviousReadingId),
    CONSTRAINT CK_GasBills_UnitPrice CHECK (UnitPrice >= 0),
    CONSTRAINT CK_GasBills_SystemLossPercent CHECK (SystemLossPercent >= 0 AND SystemLossPercent <= 100),
    CONSTRAINT UQ_GasBills_Flat_Period UNIQUE (FlatId, BillingPeriodId)
);
GO

CREATE TABLE dbo.GasPayments
(
    GasPaymentId     bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_GasPayments PRIMARY KEY,
    LedgerEntryId    bigint NOT NULL,
    EntryType        varchar(10) NOT NULL CONSTRAINT DF_GasPayments_EntryType DEFAULT ('INCOME'),
    CONSTRAINT FK_GasPayments_LedgerEntry FOREIGN KEY (LedgerEntryId, EntryType)
        REFERENCES dbo.LedgerEntries (LedgerEntryId, EntryType),
    CONSTRAINT CK_GasPayments_EntryType CHECK (EntryType = 'INCOME'),
    CONSTRAINT UQ_GasPayments_LedgerEntry UNIQUE (LedgerEntryId)
);
GO

CREATE TABLE dbo.GasPaymentAllocations
(
    GasPaymentId     bigint NOT NULL,
    GasBillId        bigint NOT NULL,
    AmountApplied    decimal(19,4) NOT NULL,
    CONSTRAINT PK_GasPaymentAllocations PRIMARY KEY (GasPaymentId, GasBillId),
    CONSTRAINT FK_GasPaymentAllocations_Payments FOREIGN KEY (GasPaymentId) REFERENCES dbo.GasPayments (GasPaymentId),
    CONSTRAINT FK_GasPaymentAllocations_Bills FOREIGN KEY (GasBillId) REFERENCES dbo.GasBills (GasBillId),
    CONSTRAINT CK_GasPaymentAllocations_Amount CHECK (AmountApplied > 0)
);
GO

CREATE TABLE dbo.PeriodOpeningBalances
(
    BillingPeriodId  int NOT NULL CONSTRAINT PK_PeriodOpeningBalances PRIMARY KEY,
    OpeningBalance  decimal(19,4) NOT NULL,
    RecordedAtUtc   datetime2(0) NOT NULL CONSTRAINT DF_PeriodOpeningBalances_RecordedAtUtc DEFAULT (SYSUTCDATETIME()),
    RecordedByUserId int NULL,
    Remarks         nvarchar(500) NULL,
    CONSTRAINT FK_PeriodOpeningBalances_Periods FOREIGN KEY (BillingPeriodId) REFERENCES dbo.BillingPeriods (BillingPeriodId),
    CONSTRAINT FK_PeriodOpeningBalances_RecordedBy FOREIGN KEY (RecordedByUserId) REFERENCES dbo.UserAccounts (UserId)
);
GO

CREATE TABLE dbo.Staff
(
    StaffId          int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Staff PRIMARY KEY,
    FullName         nvarchar(200) NOT NULL,
    Position         nvarchar(100) NULL,
    Phone            nvarchar(40) NULL,
    Email            nvarchar(254) NULL,
    EmploymentStatus varchar(20) NOT NULL CONSTRAINT DF_Staff_EmploymentStatus DEFAULT ('ACTIVE'),
    StartDate        date NULL,
    EndDate          date NULL,
    CreatedAtUtc     datetime2(0) NOT NULL CONSTRAINT DF_Staff_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT CK_Staff_EmploymentStatus CHECK (EmploymentStatus IN ('ACTIVE', 'INACTIVE', 'ON_LEAVE')),
    CONSTRAINT CK_Staff_Dates CHECK (EndDate IS NULL OR StartDate IS NULL OR EndDate >= StartDate)
);
GO

ALTER TABLE dbo.LedgerEntries
    ADD CONSTRAINT FK_LedgerEntries_Staff FOREIGN KEY (StaffId) REFERENCES dbo.Staff (StaffId);
GO

CREATE TABLE dbo.AttendanceStatuses
(
    AttendanceStatusCode varchar(10) NOT NULL CONSTRAINT PK_AttendanceStatuses PRIMARY KEY,
    StatusName       nvarchar(50) NOT NULL,
    IsPresent        bit NOT NULL,
    IsActive         bit NOT NULL CONSTRAINT DF_AttendanceStatuses_IsActive DEFAULT (1),
    CONSTRAINT UQ_AttendanceStatuses_StatusName UNIQUE (StatusName)
);
GO

INSERT INTO dbo.AttendanceStatuses (AttendanceStatusCode, StatusName, IsPresent)
VALUES ('P', N'Present', 1), ('A', N'Absent', 0);
GO

CREATE TABLE dbo.StaffAttendance
(
    StaffAttendanceId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_StaffAttendance PRIMARY KEY,
    StaffId          int NOT NULL,
    AttendanceDate   date NOT NULL,
    AttendanceStatusCode varchar(10) NOT NULL,
    Remarks          nvarchar(500) NULL,
    RecordedAtUtc    datetime2(0) NOT NULL CONSTRAINT DF_StaffAttendance_RecordedAtUtc DEFAULT (SYSUTCDATETIME()),
    RecordedByUserId int NULL,
    CONSTRAINT FK_StaffAttendance_Staff FOREIGN KEY (StaffId) REFERENCES dbo.Staff (StaffId),
    CONSTRAINT FK_StaffAttendance_Status FOREIGN KEY (AttendanceStatusCode)
        REFERENCES dbo.AttendanceStatuses (AttendanceStatusCode),
    CONSTRAINT FK_StaffAttendance_RecordedBy FOREIGN KEY (RecordedByUserId) REFERENCES dbo.UserAccounts (UserId),
    CONSTRAINT UQ_StaffAttendance_Staff_Date UNIQUE (StaffId, AttendanceDate)
);
GO

CREATE TABLE dbo.SalaryPayments
(
    SalaryPaymentId  bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_SalaryPayments PRIMARY KEY,
    StaffId          int NOT NULL,
    BillingPeriodId  int NOT NULL,
    LedgerEntryId    bigint NOT NULL,
    EntryType        varchar(10) NOT NULL CONSTRAINT DF_SalaryPayments_EntryType DEFAULT ('EXPENSE'),
    CONSTRAINT FK_SalaryPayments_Staff FOREIGN KEY (StaffId) REFERENCES dbo.Staff (StaffId),
    CONSTRAINT FK_SalaryPayments_Periods FOREIGN KEY (BillingPeriodId) REFERENCES dbo.BillingPeriods (BillingPeriodId),
    CONSTRAINT FK_SalaryPayments_LedgerEntry FOREIGN KEY (LedgerEntryId, EntryType)
        REFERENCES dbo.LedgerEntries (LedgerEntryId, EntryType),
    CONSTRAINT CK_SalaryPayments_EntryType CHECK (EntryType = 'EXPENSE'),
    CONSTRAINT UQ_SalaryPayments_LedgerEntry UNIQUE (LedgerEntryId)
);
GO

CREATE TABLE dbo.InventoryItems
(
    InventoryItemId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_InventoryItems PRIMARY KEY,
    ItemName         nvarchar(200) NOT NULL,
    ItemIdentifier   nvarchar(100) NULL,
    ItemType         varchar(20) NOT NULL,
    UnitOfMeasure    nvarchar(30) NOT NULL CONSTRAINT DF_InventoryItems_UnitOfMeasure DEFAULT (N'unit'),
    Location         nvarchar(200) NULL,
    ConditionName    nvarchar(50) NULL,
    AcquiredDate     date NULL,
    AcquisitionCost  decimal(19,4) NULL,
    IsActive         bit NOT NULL CONSTRAINT DF_InventoryItems_IsActive DEFAULT (1),
    CreatedAtUtc     datetime2(0) NOT NULL CONSTRAINT DF_InventoryItems_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT CK_InventoryItems_ItemType CHECK (ItemType IN ('PERMANENT', 'CONSUMABLE')),
    CONSTRAINT CK_InventoryItems_AcquisitionCost CHECK (AcquisitionCost IS NULL OR AcquisitionCost >= 0)
);
GO

CREATE UNIQUE INDEX UX_InventoryItems_ItemIdentifier
    ON dbo.InventoryItems (ItemIdentifier)
    WHERE ItemIdentifier IS NOT NULL;
GO

CREATE TABLE dbo.InventoryMovements
(
    InventoryMovementId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_InventoryMovements PRIMARY KEY,
    InventoryItemId int NOT NULL,
    MovementDate     date NOT NULL,
    MovementType     varchar(20) NOT NULL,
    Quantity         decimal(19,3) NOT NULL,
    ResponsiblePerson nvarchar(200) NULL,
    FromLocation     nvarchar(200) NULL,
    ToLocation       nvarchar(200) NULL,
    Remarks          nvarchar(1000) NULL,
    RecordedAtUtc    datetime2(0) NOT NULL CONSTRAINT DF_InventoryMovements_RecordedAtUtc DEFAULT (SYSUTCDATETIME()),
    RecordedByUserId int NULL,
    CONSTRAINT FK_InventoryMovements_Items FOREIGN KEY (InventoryItemId) REFERENCES dbo.InventoryItems (InventoryItemId),
    CONSTRAINT FK_InventoryMovements_RecordedBy FOREIGN KEY (RecordedByUserId) REFERENCES dbo.UserAccounts (UserId),
    CONSTRAINT CK_InventoryMovements_Type CHECK (MovementType IN ('OPENING', 'ADDITION', 'TRANSFER', 'DISPOSAL')),
    CONSTRAINT CK_InventoryMovements_Quantity CHECK (Quantity > 0)
);
GO

CREATE TABLE dbo.NotificationLogs
(
    NotificationLogId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_NotificationLogs PRIMARY KEY,
    FlatId           int NULL,
    ContactId        int NULL,
    BillingPeriodId  int NULL,
    Channel          varchar(20) NOT NULL,
    Recipient        nvarchar(254) NOT NULL,
    MessageType      nvarchar(50) NOT NULL,
    MessageText      nvarchar(max) NOT NULL,
    DeliveryStatus   varchar(20) NOT NULL,
    ProviderReference nvarchar(150) NULL,
    FailureReason    nvarchar(1000) NULL,
    SentAtUtc        datetime2(0) NULL,
    CreatedAtUtc     datetime2(0) NOT NULL CONSTRAINT DF_NotificationLogs_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CreatedByUserId int NULL,
    CONSTRAINT FK_NotificationLogs_Flats FOREIGN KEY (FlatId) REFERENCES dbo.Flats (FlatId),
    CONSTRAINT FK_NotificationLogs_Contacts FOREIGN KEY (ContactId) REFERENCES dbo.Contacts (ContactId),
    CONSTRAINT FK_NotificationLogs_Periods FOREIGN KEY (BillingPeriodId) REFERENCES dbo.BillingPeriods (BillingPeriodId),
    CONSTRAINT FK_NotificationLogs_CreatedBy FOREIGN KEY (CreatedByUserId) REFERENCES dbo.UserAccounts (UserId),
    CONSTRAINT CK_NotificationLogs_Channel CHECK (Channel IN ('SMS', 'EMAIL', 'OTHER')),
    CONSTRAINT CK_NotificationLogs_DeliveryStatus CHECK (DeliveryStatus IN ('PENDING', 'SENT', 'FAILED'))
);
GO

CREATE TABLE dbo.AuditLog
(
    AuditLogId       bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_AuditLog PRIMARY KEY,
    EntityName       sysname NOT NULL,
    EntityKey        nvarchar(200) NOT NULL,
    ActionName       varchar(10) NOT NULL,
    ChangedAtUtc     datetime2(0) NOT NULL CONSTRAINT DF_AuditLog_ChangedAtUtc DEFAULT (SYSUTCDATETIME()),
    ChangedByUserId  int NULL,
    OldValuesJson    nvarchar(max) NULL,
    NewValuesJson    nvarchar(max) NULL,
    CONSTRAINT FK_AuditLog_ChangedBy FOREIGN KEY (ChangedByUserId) REFERENCES dbo.UserAccounts (UserId),
    CONSTRAINT CK_AuditLog_ActionName CHECK (ActionName IN ('INSERT', 'UPDATE', 'VOID', 'DELETE')),
    CONSTRAINT CK_AuditLog_OldJson CHECK (OldValuesJson IS NULL OR ISJSON(OldValuesJson) = 1),
    CONSTRAINT CK_AuditLog_NewJson CHECK (NewValuesJson IS NULL OR ISJSON(NewValuesJson) = 1)
);
GO

CREATE INDEX IX_AuditLog_Entity_ChangedAt ON dbo.AuditLog (EntityName, EntityKey, ChangedAtUtc);
GO

CREATE VIEW dbo.vw_ServiceChargeBalances
AS
    SELECT
        b.ServiceChargeBillId,
        b.FlatId,
        f.BuildingId,
        b.BillingPeriodId,
        p.PeriodName,
        b.AmountBilled,
        COALESCE(SUM(CASE WHEN le.IsVoided = 0 THEN a.AmountApplied ELSE 0 END), 0) AS AmountPaid,
        b.AmountBilled - COALESCE(SUM(CASE WHEN le.IsVoided = 0 THEN a.AmountApplied ELSE 0 END), 0) AS OutstandingAmount
    FROM dbo.ServiceChargeBills AS b
    INNER JOIN dbo.Flats AS f ON f.FlatId = b.FlatId
    INNER JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId = b.BillingPeriodId
    LEFT JOIN dbo.ServiceChargePaymentAllocations AS a ON a.ServiceChargeBillId = b.ServiceChargeBillId
    LEFT JOIN dbo.ServiceChargePayments AS sp ON sp.ServiceChargePaymentId = a.ServiceChargePaymentId
    LEFT JOIN dbo.LedgerEntries AS le ON le.LedgerEntryId = sp.LedgerEntryId
    GROUP BY b.ServiceChargeBillId, b.FlatId, f.BuildingId, b.BillingPeriodId, p.PeriodName, b.AmountBilled;
GO

CREATE VIEW dbo.vw_GasBillBalances
AS
    SELECT
        b.GasBillId,
        b.FlatId,
        f.BuildingId,
        b.BillingPeriodId,
        p.PeriodName,
        b.PreviousReading,
        b.CurrentReading,
        b.ConsumptionM3,
        b.GasCharge,
        b.SystemLossCharge,
        b.TotalAmount,
        COALESCE(SUM(CASE WHEN le.IsVoided = 0 THEN a.AmountApplied ELSE 0 END), 0) AS AmountPaid,
        b.TotalAmount - COALESCE(SUM(CASE WHEN le.IsVoided = 0 THEN a.AmountApplied ELSE 0 END), 0) AS OutstandingAmount
    FROM dbo.GasBills AS b
    INNER JOIN dbo.Flats AS f ON f.FlatId = b.FlatId
    INNER JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId = b.BillingPeriodId
    LEFT JOIN dbo.GasPaymentAllocations AS a ON a.GasBillId = b.GasBillId
    LEFT JOIN dbo.GasPayments AS gp ON gp.GasPaymentId = a.GasPaymentId
    LEFT JOIN dbo.LedgerEntries AS le ON le.LedgerEntryId = gp.LedgerEntryId
    GROUP BY b.GasBillId, b.FlatId, f.BuildingId, b.BillingPeriodId, p.PeriodName,
        b.PreviousReading, b.CurrentReading, b.ConsumptionM3, b.GasCharge,
        b.SystemLossCharge, b.TotalAmount;
GO

CREATE VIEW dbo.vw_PeriodFinancialSummary
AS
    SELECT
        p.BillingPeriodId,
        p.PeriodName,
        p.StartDate,
        p.EndDate,
        COALESCE(ob.OpeningBalance, 0) AS OpeningBalance,
        COALESCE(SUM(CASE WHEN le.EntryType = 'INCOME' AND le.IsVoided = 0 THEN le.Amount ELSE 0 END), 0) AS TotalIncome,
        COALESCE(SUM(CASE WHEN le.EntryType = 'EXPENSE' AND le.IsVoided = 0 THEN le.Amount ELSE 0 END), 0) AS TotalExpenditure,
        COALESCE(ob.OpeningBalance, 0)
          + COALESCE(SUM(CASE WHEN le.EntryType = 'INCOME' AND le.IsVoided = 0 THEN le.Amount ELSE 0 END), 0)
          - COALESCE(SUM(CASE WHEN le.EntryType = 'EXPENSE' AND le.IsVoided = 0 THEN le.Amount ELSE 0 END), 0) AS ClosingBalance
    FROM dbo.BillingPeriods AS p
    LEFT JOIN dbo.PeriodOpeningBalances AS ob ON ob.BillingPeriodId = p.BillingPeriodId
    LEFT JOIN dbo.LedgerEntries AS le ON le.BillingPeriodId = p.BillingPeriodId
    GROUP BY p.BillingPeriodId, p.PeriodName, p.StartDate, p.EndDate, ob.OpeningBalance;
GO

CREATE VIEW dbo.vw_InventoryCurrentStock
AS
    SELECT
        i.InventoryItemId,
        i.ItemName,
        i.ItemIdentifier,
        i.ItemType,
        i.UnitOfMeasure,
        i.Location,
        i.ConditionName,
        COALESCE(SUM(CASE
            WHEN m.MovementType IN ('OPENING', 'ADDITION') THEN m.Quantity
            WHEN m.MovementType = 'DISPOSAL' THEN -m.Quantity
            ELSE 0
        END), 0) AS CurrentQuantity
    FROM dbo.InventoryItems AS i
    LEFT JOIN dbo.InventoryMovements AS m ON m.InventoryItemId = i.InventoryItemId
    GROUP BY i.InventoryItemId, i.ItemName, i.ItemIdentifier, i.ItemType,
        i.UnitOfMeasure, i.Location, i.ConditionName;
GO

CREATE VIEW dbo.vw_StaffAttendanceSummary
AS
    SELECT
        a.StaffId,
        s.FullName,
        YEAR(a.AttendanceDate) AS AttendanceYear,
        MONTH(a.AttendanceDate) AS AttendanceMonth,
        COUNT_BIG(*) AS RecordedDays,
        SUM(CASE WHEN st.IsPresent = 1 THEN CONVERT(bigint, 1) ELSE CONVERT(bigint, 0) END) AS PresentDays,
        SUM(CASE WHEN st.IsPresent = 0 THEN CONVERT(bigint, 1) ELSE CONVERT(bigint, 0) END) AS NonPresentDays
    FROM dbo.StaffAttendance AS a
    INNER JOIN dbo.Staff AS s ON s.StaffId = a.StaffId
    INNER JOIN dbo.AttendanceStatuses AS st ON st.AttendanceStatusCode = a.AttendanceStatusCode
    GROUP BY a.StaffId, s.FullName, YEAR(a.AttendanceDate), MONTH(a.AttendanceDate);
GO

PRINT N'MGC_Management schema created successfully.';
GO
