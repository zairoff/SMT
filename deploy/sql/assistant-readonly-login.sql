-- Read-only SQL login for the AI data assistant's run_sql tool.
--
-- The assistant runs model-written SELECTs through this login, never through the app's own
-- connection. It can only read (db_datareader), cannot run procedures, and is DENYed the
-- personal-data tables/columns - keep these in sync with DatabaseSchema.HiddenTables/HiddenColumns
-- in src/SMT.Agents/DataAssistant/Sql/DatabaseSchema.cs.
--
-- Run as a sysadmin with sqlcmd, passing the password as a variable (never commit it):
--   sqlcmd -S <server> -E -C -v DB="smt04102022" PASSWORD="<random>" -i assistant-readonly-login.sql
-- Re-running is safe: it resets the password and re-applies the permissions.

SET NOCOUNT ON;

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'smt_assistant_ro')
    CREATE LOGIN smt_assistant_ro WITH PASSWORD = N'$(PASSWORD)', DEFAULT_DATABASE = [$(DB)], CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
ELSE
    ALTER LOGIN smt_assistant_ro WITH PASSWORD = N'$(PASSWORD)';
GO

USE [$(DB)];
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'smt_assistant_ro')
    CREATE USER smt_assistant_ro FOR LOGIN smt_assistant_ro;
ALTER ROLE db_datareader ADD MEMBER smt_assistant_ro;

-- No stored procedures / functions with side effects.
DENY EXECUTE TO smt_assistant_ro;

-- Personal data: whole tables.
IF OBJECT_ID(N'dbo.Vacations') IS NOT NULL         DENY SELECT ON dbo.Vacations TO smt_assistant_ro;
IF OBJECT_ID(N'dbo.EmployeeCareers') IS NOT NULL   DENY SELECT ON dbo.EmployeeCareers TO smt_assistant_ro;
IF OBJECT_ID(N'dbo.EmployeeHistories') IS NOT NULL DENY SELECT ON dbo.EmployeeHistories TO smt_assistant_ro;

-- Personal data: columns (names and everything else in these tables stay readable).
IF OBJECT_ID(N'dbo.Employees') IS NOT NULL
    DENY SELECT ON dbo.Employees (Phone, Birthday, Details, ImagePath) TO smt_assistant_ro;
IF OBJECT_ID(N'dbo.ServiceCenterRequestSenders') IS NOT NULL
    DENY SELECT ON dbo.ServiceCenterRequestSenders (Phone) TO smt_assistant_ro;
IF OBJECT_ID(N'dbo.ServiceCenterRepairers') IS NOT NULL
    DENY SELECT ON dbo.ServiceCenterRepairers (PhoneNumber) TO smt_assistant_ro;
GO

PRINT 'smt_assistant_ro ready on $(DB)';
