-- The caller supplies only the hashed capability. No expired lease can revive.
CREATE OR ALTER PROCEDURE [demo].[RenewVisit] @TokenHash binary(32) WITH EXECUTE AS OWNER AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    DECLARE @now datetime2=SYSUTCDATETIME(),@next datetime2=DATEADD(minute,10,SYSUTCDATETIME());
    UPDATE [demo].[Visits]
    SET [ExpiresAtUtc]=CASE WHEN [HardExpiresAtUtc]<@next THEN [HardExpiresAtUtc] ELSE @next END
    OUTPUT inserted.[Id],inserted.[Slot],inserted.[ExpiresAtUtc]
    WHERE [TokenHash]=@TokenHash AND [ExpiresAtUtc]>@now AND [HardExpiresAtUtc]>@now;
END;
GO
GRANT EXECUTE ON [demo].[RenewVisit] TO [ayarla_demo_runtime];
GO
