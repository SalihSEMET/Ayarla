-- Included by the generator; also installed separately by the guarded pool upgrade.
-- No imported dbo/ops rows are changed. Existing active visits stay in place.
IF OBJECT_ID(N'demo.PoolSlots',N'U') IS NOT NULL
    THROW 51000,'Pool already installed; do not overwrite its state.',1;
CREATE TABLE [demo].[PoolSlots] (
    [Slot] int NOT NULL PRIMARY KEY CHECK ([Slot] BETWEEN 1 AND 8),
    [Ready] bit NOT NULL DEFAULT(0),
    [PreparedWeek] int NULL,
    [PreparedAtUtc] datetime2 NULL
);
INSERT [demo].[PoolSlots]([Slot]) VALUES(1),(2),(3),(4),(5),(6),(7),(8);
DENY SELECT,INSERT,UPDATE,DELETE ON [demo].[PoolSlots] TO [ayarla_demo_runtime];
GO
CREATE OR ALTER PROCEDURE [demo].[CreateVisit] @TokenHash binary(32) WITH EXECUTE AS OWNER AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @lock int;
        EXEC @lock=sys.sp_getapplock @Resource=N'Ayarla.Demo.Allocate',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=3000;
        IF @lock<0 THROW 51005,'Demo pool preparing',1;
        DECLARE @week int=DATEDIFF(day,CONVERT(date,'/*BASELINE_DATE*/',23),CONVERT(date,SYSDATETIMEOFFSET() AT TIME ZONE N'Turkey Standard Time'))/7;
        IF @week<0 SET @week=0;
        DECLARE @slot int;
        SELECT TOP(1) @slot=p.[Slot] FROM [demo].[PoolSlots] p
        WHERE p.[Ready]=1 AND p.[PreparedWeek]=@week
            AND NOT EXISTS(SELECT 1 FROM [demo].[Visits] v WHERE v.[Slot]=p.[Slot])
        ORDER BY p.[Slot];
        IF @slot IS NULL
        BEGIN
            IF (SELECT COUNT(*) FROM [demo].[Visits] WHERE [ExpiresAtUtc]>SYSUTCDATETIME())>=8
                THROW 51001,'Demo capacity reached',1;
            THROW 51005,'Demo pool preparing',1;
        END;
        DECLARE @id uniqueidentifier=NEWID(),@now datetime2=SYSUTCDATETIME();
        DECLARE @expires datetime2=DATEADD(minute,10,@now),@hardExpires datetime2=DATEADD(hour,2,@now);
        UPDATE [demo].[PoolSlots] SET [Ready]=0 WHERE [Slot]=@slot;
        INSERT [demo].[Visits]([Id],[Slot],[TokenHash],[ExpiresAtUtc],[HardExpiresAtUtc])
            VALUES(@id,@slot,@TokenHash,@expires,@hardExpires);
        COMMIT;
        SELECT @id,@slot,@expires;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO
CREATE OR ALTER PROCEDURE [demo].[MaintainPool] WITH EXECUTE AS OWNER AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    -- A session lock spans the short claim and heavy transaction, NOT allocation.
    -- The worker uses an unpooled connection: cancellation/crash closes the
    -- physical session, releases the lock and rolls back unfinished DDL.
    DECLARE @workerLock int,@claimLock int,@slot int,@prefix nvarchar(30),@sql nvarchar(max),@released int;
    EXEC @workerLock=sys.sp_getapplock @Resource=N'Ayarla.Demo.PoolMaintenance',@LockMode=N'Exclusive',@LockOwner=N'Session',@LockTimeout=0;
    IF @workerLock<0 BEGIN SELECT CAST(0 AS bit); RETURN; END;
    BEGIN TRY
        DECLARE @week int=DATEDIFF(day,CONVERT(date,'/*BASELINE_DATE*/',23),CONVERT(date,SYSDATETIMEOFFSET() AT TIME ZONE N'Turkey Standard Time'))/7;
        IF @week<0 SET @week=0;
        BEGIN TRANSACTION;
        EXEC @claimLock=sys.sp_getapplock @Resource=N'Ayarla.Demo.Allocate',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=3000;
        IF @claimLock<0 THROW 51005,'Demo allocation busy',1;
        -- Recycle expired visits even when the two-ready reserve is full.
        SELECT TOP(1) @slot=p.[Slot] FROM [demo].[PoolSlots] p
        WHERE NOT EXISTS(SELECT 1 FROM [demo].[Visits] v WHERE v.[Slot]=p.[Slot] AND v.[ExpiresAtUtc]>SYSUTCDATETIME())
            AND (EXISTS(SELECT 1 FROM [demo].[Visits] v WHERE v.[Slot]=p.[Slot])
                 OR p.[Ready]=1 AND p.[PreparedWeek]<>@week
                 OR p.[Ready]=0 AND (SELECT COUNT(*) FROM [demo].[PoolSlots] WHERE [Ready]=1 AND [PreparedWeek]=@week)<2)
        ORDER BY CASE WHEN EXISTS(SELECT 1 FROM [demo].[Visits] v WHERE v.[Slot]=p.[Slot]) THEN 0
                      WHEN p.[Ready]=1 THEN 1 ELSE 2 END,p.[Slot];
        IF @slot IS NOT NULL UPDATE [demo].[PoolSlots] SET [Ready]=0 WHERE [Slot]=@slot;
        COMMIT;
        IF @slot IS NOT NULL
        BEGIN
            SET @prefix=N'demo_s'+RIGHT(N'0'+CONVERT(nvarchar(2),@slot),2);
            BEGIN TRANSACTION;
            -- Claimed slot is not ready and has no active lease. Other ready
            -- slots can be allocated while this transaction prepares 43 tables.
            IF EXISTS(SELECT 1 FROM [demo].[Visits] WHERE [Slot]=@slot AND [ExpiresAtUtc]>SYSUTCDATETIME())
                THROW 51004,'Active workspace must never be recycled',1;
            DELETE [demo].[Visits] WHERE [Slot]=@slot;
            IF SCHEMA_ID(@prefix+N'_dbo') IS NOT NULL OR SCHEMA_ID(@prefix+N'_ops') IS NOT NULL
            BEGIN
                IF (SELECT COUNT(*) FROM sys.tables WHERE schema_id IN(SCHEMA_ID(@prefix+N'_dbo'),SCHEMA_ID(@prefix+N'_ops')))<>43
                    THROW 51004,'Incomplete workspace requires administrator review',1;
                SELECT @sql=REPLACE([CleanupSql],N'__SLOT__',@prefix) FROM [demo].[Templates] WHERE [Id]=1;
                IF @sql IS NULL THROW 51004,'Cleanup template required',1;
                EXEC sys.sp_executesql @sql;
            END;
            SELECT @sql=REPLACE(REPLACE([CreateSql],N'__SLOT__',@prefix),N'__SLOT_NUMBER__',CONVERT(nvarchar(2),@slot)) FROM [demo].[Templates] WHERE [Id]=1;
            IF @sql IS NULL THROW 51004,'Creation template required',1;
            EXEC sys.sp_executesql @sql;
            UPDATE [demo].[PoolSlots] SET [Ready]=1,[PreparedWeek]=@week,[PreparedAtUtc]=SYSUTCDATETIME() WHERE [Slot]=@slot;
            COMMIT;
        END;
        EXEC @released=sys.sp_releaseapplock @Resource=N'Ayarla.Demo.PoolMaintenance',@LockOwner=N'Session';
        SELECT CONVERT(bit,CASE WHEN @slot IS NULL THEN 0 ELSE 1 END);
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK;
        EXEC @released=sys.sp_releaseapplock @Resource=N'Ayarla.Demo.PoolMaintenance',@LockOwner=N'Session';
        THROW;
    END CATCH;
END;
GO
GRANT EXECUTE ON [demo].[CreateVisit] TO [ayarla_demo_runtime];
GRANT EXECUTE ON [demo].[MaintainPool] TO [ayarla_demo_runtime];
GO
