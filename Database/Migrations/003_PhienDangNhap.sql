SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @lockResult int;
EXEC @lockResult = sys.sp_getapplock @Resource=N'RetailCorePos.Migration.003_PhienDangNhap',
    @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000;
IF @lockResult < 0
BEGIN
    ROLLBACK TRANSACTION;
    THROW 50023, N'Unable to acquire the session migration lock.', 1;
END;
IF OBJECT_ID(N'dbo.PhienDangNhap', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PhienDangNhap
    (
        maPhien nvarchar(64) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT PK_PhienDangNhap PRIMARY KEY,
        maTaiKhoan varchar(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
        hetHanUtc datetime2(3) NOT NULL,
        lucThuHoiUtc datetime2(3) NULL,
        CONSTRAINT FK_PhienDangNhap_TaiKhoan FOREIGN KEY(maTaiKhoan) REFERENCES dbo.TaiKhoan(maTaiKhoan)
    );
    CREATE INDEX IX_PhienDangNhap_TaiKhoan ON dbo.PhienDangNhap(maTaiKhoan, hetHanUtc);
END;
COMMIT;
