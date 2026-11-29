#Requires -Version 7.2
[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param(
    [string] $Server = 'localhost',
    [ValidatePattern('^RetailCorePosDemo(?:_[A-Za-z0-9]{1,24})?$')]
    [string] $Database = 'RetailCorePosDemo',
    [switch] $Replace,
    [switch] $PrepareLogin
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$stage = 'RetailCorePosDemo_Stage_' + [Guid]::NewGuid().ToString('N')
$backup = 'RetailCorePosDemo_Backup_' + [Guid]::NewGuid().ToString('N')
$bootstrap = @{}
$stagingCreated = $false

function Invoke-PosSql {
    param([string] $Name, [string[]] $Command)
    & $sqlcmd.Source -S $Server -E -C -d $Name -b -f 65001 @Command
    if ($LASTEXITCODE -ne 0) {
        throw "sqlcmd failed for database $Name (exit $LASTEXITCODE)."
    }
}

if (-not $PSCmdlet.ShouldProcess("$Server / $Database", 'Prepare and publish a newly seeded POS demo database')) {
    return
}
$sqlcmd = Get-Command sqlcmd -CommandType Application

if ($PrepareLogin) {
    foreach ($userId in 'S-TK-QL', 'S-TK-KHO', 'S-TK-TN1', 'S-TK-TN2') {
        $secure = Read-Host "Mật khẩu cho $userId (ít nhất 8 ký tự)" -AsSecureString
        if ($secure.Length -lt 8 -or $secure.Length -gt 100) {
            throw 'Passwords must have between 8 and 100 characters.'
        }
        $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
        try {
            $plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
            $salt = [Security.Cryptography.RandomNumberGenerator]::GetBytes(16)
            $bytes = [Security.Cryptography.Rfc2898DeriveBytes]::Pbkdf2(
                $plain, $salt, 600000, [Security.Cryptography.HashAlgorithmName]::SHA256, 32)
            $bootstrap[$userId] = ('pbkdf2-sha256-v1', '600000',
                [Convert]::ToBase64String($salt), [Convert]::ToBase64String($bytes)) -join '$'
            [Array]::Clear($bytes)
        }
        finally {
            [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)
            $plain = $null
            $secure.Dispose()
        }
    }
}

try {
    $validation = "IF DB_ID(N'$Database') IS NOT NULL THROW 50031, 'Target exists. Use -Replace for an existing POS demo database.', 1;"
    if ($Replace) {
        $validation = "IF DB_ID(N'$Database') IS NOT NULL AND OBJECT_ID(N'$Database.dbo.BienDongKho', N'U') IS NULL THROW 50032, 'Existing database is not a POS demo database.', 1;"
    }
    Invoke-PosSql master @('-Q', $validation)
    Invoke-PosSql master @('-Q', "CREATE DATABASE [$stage];")
    $stagingCreated = $true

    foreach ($file in '01_Schema.sql', '02_SeedData.sql', '04_CounterRequests.sql', 'Migrations/001_DongKiemLucDem.sql', 'Migrations/002_NhaCungCapHoatDong.sql', 'Migrations/003_PhienDangNhap.sql') {
        Invoke-PosSql $stage @('-i', (Join-Path $PSScriptRoot $file))
    }
    foreach ($entry in $bootstrap.GetEnumerator()) {
        Invoke-PosSql $stage @('-Q', "UPDATE dbo.TaiKhoan SET matKhauBam = '$($entry.Value)' WHERE maTaiKhoan = '$($entry.Key)' AND matKhauBam = 'DEMO_DISABLED'; IF @@ROWCOUNT <> 1 THROW 50033, 'Unable to prepare a seed login.', 1;")
    }

    if (-not $Replace) {
        Invoke-PosSql master @('-Q', "ALTER DATABASE [$stage] MODIFY NAME = [$Database];")
    }
    else {
        $copySecurity = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'CopyDemoDatabaseSecurity.sql') -Raw).
            Replace('__SOURCE_DATABASE__', $Database).Replace('__STAGE_DATABASE__', $stage)
        $promote = @"
DECLARE @ketQua int, @singleUser bit = 0;
EXEC @ketQua = sys.sp_getapplock @Resource = N'POS:DemoReset:$Database',
    @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 10000;
IF @ketQua < 0 THROW 50034, 'Another reset is publishing this database.', 1;
BEGIN TRY
    IF DB_ID(N'$Database') IS NOT NULL
    BEGIN
        IF OBJECT_ID(N'$Database.dbo.BienDongKho', N'U') IS NULL
            THROW 50032, 'Existing database is not a POS demo database.', 1;
        $copySecurity
        ALTER DATABASE [$Database] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
        SET @singleUser = 1;
        ALTER DATABASE [$Database] MODIFY NAME = [$backup];
    END;
    ALTER DATABASE [$stage] MODIFY NAME = [$Database];
END TRY
BEGIN CATCH
    IF @singleUser = 1
    BEGIN
        IF DB_ID(N'$backup') IS NOT NULL AND DB_ID(N'$Database') IS NULL
            ALTER DATABASE [$backup] MODIFY NAME = [$Database];
        IF DB_ID(N'$backup') IS NULL AND DB_ID(N'$Database') IS NOT NULL
            ALTER DATABASE [$Database] SET MULTI_USER;
    END;
    THROW;
END CATCH;
IF DB_ID(N'$backup') IS NOT NULL DROP DATABASE [$backup];
"@
        Invoke-PosSql master @('-Q', $promote)
    }
    $stagingCreated = $false
    Write-Output "POS demo database ready: $Server / $Database"
}
finally {
    if ($stagingCreated) {
        Invoke-PosSql master @('-Q', "IF DB_ID(N'$stage') IS NOT NULL BEGIN ALTER DATABASE [$stage] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$stage]; END;")
    }
}
