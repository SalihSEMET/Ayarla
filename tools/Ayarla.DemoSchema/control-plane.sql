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
    [ExpiresAtUtc] datetime2 NOT NULL,
    [HardExpiresAtUtc] datetime2 NOT NULL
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
/*POOL_CONTROL*/
/*VISIT_LIFECYCLE*/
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
    IF OBJECT_ID(N'demo.CreateVisit',N'P') IS NULL OR OBJECT_ID(N'demo.MaintainPool',N'P') IS NULL
        OR OBJECT_ID(N'demo.RenewVisit',N'P') IS NULL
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
