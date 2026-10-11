-- GENERATOR INPUT, not directly executable. Apply reviewed generated SQL only
-- to the separately imported portfolio DB, never the original local Ayarla.
IF DB_NAME() NOT LIKE N'%Portfolio' OR DB_NAME() = N'Ayarla'
    THROW 51000, 'Separate *Portfolio database required; baseline source is forbidden.', 1;
IF SCHEMA_ID(N'demo') IS NOT NULL THROW 51000,'Demo setup already exists; do not overwrite it.',1;
IF EXISTS(SELECT 1 FROM [dbo].[Users] WHERE [Email] NOT LIKE N'%@%.test'
    OR [ProtectedMfaSecret] IS NOT NULL OR [ProtectedPendingMfaSecret] IS NOT NULL)
    THROW 51000,'Only fictional .test accounts without copied MFA secrets are supported.',1;
GO
CREATE SCHEMA [demo] AUTHORIZATION [dbo];
GO
CREATE ROLE [ayarla_demo_runtime];
CREATE TABLE [demo].[Visits] (
    [Id] uniqueidentifier NOT NULL PRIMARY KEY,
    [Slot] int NOT NULL UNIQUE CHECK ([Slot] BETWEEN 1 AND 8),
    [TokenHash] binary(32) NOT NULL UNIQUE,
    [ExpiresAtUtc] datetime2 NOT NULL
);
CREATE TABLE [demo].[Templates] ([Id] int NOT NULL PRIMARY KEY, [CreateSql] nvarchar(max) NOT NULL, [CleanupSql] nvarchar(max) NOT NULL);
INSERT [demo].[Templates] VALUES (1,N'/*CREATE_TEMPLATE*/',N'/*CLEANUP_TEMPLATE*/');
CREATE TABLE [demo].[MediaBlobs] ([Id] uniqueidentifier NOT NULL PRIMARY KEY, [Content] varbinary(max) NOT NULL);
INSERT [demo].[MediaBlobs] SELECT [Id],[Content] FROM [dbo].[MarketplaceMedia];
GRANT SELECT ON [demo].[MediaBlobs] TO [ayarla_demo_runtime];
DENY INSERT,UPDATE,DELETE ON [demo].[MediaBlobs] TO [ayarla_demo_runtime];
DENY SELECT,INSERT,UPDATE,DELETE,EXECUTE ON SCHEMA::[dbo] TO [ayarla_demo_runtime];
DENY SELECT,INSERT,UPDATE,DELETE,EXECUTE ON SCHEMA::[ops] TO [ayarla_demo_runtime];
GO
CREATE FUNCTION [demo].[AllowSlot](@Slot int) RETURNS TABLE WITH SCHEMABINDING AS
RETURN SELECT 1 AS Allowed WHERE USER_NAME()=N'dbo' OR EXISTS (
    SELECT 1 FROM [demo].[Visits] AS v WHERE v.[Slot]=@Slot
    AND v.[Id]=TRY_CONVERT(uniqueidentifier,SESSION_CONTEXT(N'demo_workspace_id'))
    AND v.[ExpiresAtUtc]>SYSUTCDATETIME()
);
GO
CREATE PROCEDURE [demo].[FindVisit] @TokenHash binary(32) WITH EXECUTE AS OWNER AS
SELECT [Id],[Slot],[ExpiresAtUtc] FROM [demo].[Visits] WHERE [TokenHash]=@TokenHash AND [ExpiresAtUtc]>SYSUTCDATETIME();
GO
CREATE PROCEDURE [demo].[FindTrustedVisit] @Id uniqueidentifier WITH EXECUTE AS OWNER AS
SELECT [Id],[Slot],[ExpiresAtUtc] FROM [demo].[Visits] WHERE [Id]=@Id AND [ExpiresAtUtc]>SYSUTCDATETIME();
GO
CREATE PROCEDURE [demo].[ActiveVisits] WITH EXECUTE AS OWNER AS
SELECT [Id],[Slot],[ExpiresAtUtc] FROM [demo].[Visits] WHERE [ExpiresAtUtc]>SYSUTCDATETIME();
GO
CREATE PROCEDURE [demo].[EndVisit] @TokenHash binary(32) WITH EXECUTE AS OWNER AS
UPDATE [demo].[Visits] SET [ExpiresAtUtc]=SYSUTCDATETIME() WHERE [TokenHash]=@TokenHash;
GO
CREATE PROCEDURE [demo].[CreateVisit] @TokenHash binary(32) WITH EXECUTE AS OWNER AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @lock int;
    EXEC @lock=sys.sp_getapplock @Resource=N'Ayarla.Demo.Allocate',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=10000;
    IF @lock<0 THROW 51001,'Demo busy',1;
    DECLARE @slot int,@prefix nvarchar(30),@sql nvarchar(max);
    DECLARE expired CURSOR LOCAL FAST_FORWARD FOR SELECT [Slot] FROM [demo].[Visits] WHERE [ExpiresAtUtc]<=SYSUTCDATETIME();
    OPEN expired; FETCH NEXT FROM expired INTO @slot;
    WHILE @@FETCH_STATUS=0
    BEGIN
        SET @prefix=N'demo_s'+RIGHT(N'0'+CONVERT(nvarchar(2),@slot),2);
        SELECT @sql=REPLACE([CleanupSql],N'__SLOT__',@prefix) FROM [demo].[Templates] WHERE [Id]=1;
        EXEC sys.sp_executesql @sql;
        DELETE [demo].[Visits] WHERE [Slot]=@slot;
        FETCH NEXT FROM expired INTO @slot;
    END;
    CLOSE expired; DEALLOCATE expired;
    SET @slot=NULL;
    SELECT TOP(1) @slot=n FROM (VALUES(1),(2),(3),(4),(5),(6),(7),(8)) AS slots(n)
        WHERE NOT EXISTS(SELECT 1 FROM [demo].[Visits] WHERE [Slot]=n) ORDER BY n;
    IF @slot IS NULL THROW 51001,'Demo capacity reached',1;
    DECLARE @id uniqueidentifier=NEWID(),@expires datetime2=DATEADD(hour,2,SYSUTCDATETIME());
    INSERT [demo].[Visits] VALUES (@id,@slot,@TokenHash,@expires);
    SET @prefix=N'demo_s'+RIGHT(N'0'+CONVERT(nvarchar(2),@slot),2);
    SELECT @sql=REPLACE(REPLACE([CreateSql],N'__SLOT__',@prefix),N'__SLOT_NUMBER__',CONVERT(nvarchar(2),@slot)) FROM [demo].[Templates] WHERE [Id]=1;
    EXEC sys.sp_executesql @sql;
    COMMIT;
    SELECT @id,@slot,@expires;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO
-- Intentionally CALLER, not OWNER: inspect the API's actual SQL permissions.
CREATE PROCEDURE [demo].[CheckRuntime] AS
BEGIN
    SET NOCOUNT ON;
    IF DB_NAME() NOT LIKE N'%Portfolio' OR USER_NAME()=N'dbo'
        OR COALESCE(IS_ROLEMEMBER(N'ayarla_demo_runtime'),0)<>1
        OR IS_ROLEMEMBER(N'db_owner')=1
        OR HAS_PERMS_BY_NAME(DB_NAME(),N'DATABASE',N'CONTROL')=1
        OR HAS_PERMS_BY_NAME(DB_NAME(),N'DATABASE',N'ALTER ANY SCHEMA')=1
        OR HAS_PERMS_BY_NAME(N'dbo',N'SCHEMA',N'SELECT')=1
        OR HAS_PERMS_BY_NAME(N'dbo',N'SCHEMA',N'INSERT')=1
        OR HAS_PERMS_BY_NAME(N'dbo',N'SCHEMA',N'UPDATE')=1
        OR HAS_PERMS_BY_NAME(N'dbo',N'SCHEMA',N'DELETE')=1
        OR HAS_PERMS_BY_NAME(N'dbo',N'SCHEMA',N'EXECUTE')=1
        OR HAS_PERMS_BY_NAME(N'ops',N'SCHEMA',N'SELECT')=1
        OR HAS_PERMS_BY_NAME(N'ops',N'SCHEMA',N'INSERT')=1
        OR HAS_PERMS_BY_NAME(N'ops',N'SCHEMA',N'UPDATE')=1
        OR HAS_PERMS_BY_NAME(N'ops',N'SCHEMA',N'DELETE')=1
        OR HAS_PERMS_BY_NAME(N'ops',N'SCHEMA',N'EXECUTE')=1
        THROW 51004,'Dedicated restricted demo SQL user required.',1;
    IF OBJECT_ID(N'demo.CreateVisit',N'P') IS NULL
        THROW 51004,'Reviewed demo setup required.',1;
END;
GO
GRANT EXECUTE ON [demo].[CreateVisit] TO [ayarla_demo_runtime];
GRANT EXECUTE ON [demo].[FindVisit] TO [ayarla_demo_runtime];
GRANT EXECUTE ON [demo].[FindTrustedVisit] TO [ayarla_demo_runtime];
GRANT EXECUTE ON [demo].[ActiveVisits] TO [ayarla_demo_runtime];
GRANT EXECUTE ON [demo].[EndVisit] TO [ayarla_demo_runtime];
GRANT EXECUTE ON [demo].[CheckRuntime] TO [ayarla_demo_runtime];
-- Provision a dedicated SQL user separately, then ALTER ROLE ... ADD MEMBER.
-- Never use dbo, db_owner, db_datareader/writer or an administrator for the API.
