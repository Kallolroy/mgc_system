/*
    Additive upgrade for databases created by earlier MGC_Management.sql
    revisions. Safe to run repeatedly.
*/

USE [MGC_Management];
GO

IF COL_LENGTH(N'dbo.GasReadings', N'IsFlaggedForReview') IS NULL
BEGIN
    ALTER TABLE dbo.GasReadings
        ADD IsFlaggedForReview bit NOT NULL
            CONSTRAINT DF_GasReadings_IsFlaggedForReview DEFAULT (0);
END;
GO

IF COL_LENGTH(N'dbo.GasReadings', N'ReviewNote') IS NULL
BEGIN
    ALTER TABLE dbo.GasReadings ADD ReviewNote nvarchar(500) NULL;
END;
GO

IF COL_LENGTH(N'dbo.NotificationLogs', N'MessageText') IS NULL
BEGIN
    ALTER TABLE dbo.NotificationLogs
        ADD MessageText nvarchar(max) NOT NULL
            CONSTRAINT DF_NotificationLogs_MessageText DEFAULT (N'');
END;
GO

IF NOT EXISTS
(
    SELECT 1 FROM dbo.LedgerCategories
    WHERE CategoryName = N'Service charge' AND EntryType = 'INCOME'
)
    INSERT INTO dbo.LedgerCategories (CategoryName, EntryType)
    VALUES (N'Service charge', 'INCOME');
GO

IF NOT EXISTS
(
    SELECT 1 FROM dbo.LedgerCategories
    WHERE CategoryName = N'Gas bill' AND EntryType = 'INCOME'
)
    INSERT INTO dbo.LedgerCategories (CategoryName, EntryType)
    VALUES (N'Gas bill', 'INCOME');
GO

IF NOT EXISTS
(
    SELECT 1 FROM dbo.LedgerCategories
    WHERE CategoryName = N'Staff salaries' AND EntryType = 'EXPENSE'
)
    INSERT INTO dbo.LedgerCategories (CategoryName, EntryType)
    VALUES (N'Staff salaries', 'EXPENSE');
GO

PRINT N'MGC_Management upgrade applied successfully.';
GO
