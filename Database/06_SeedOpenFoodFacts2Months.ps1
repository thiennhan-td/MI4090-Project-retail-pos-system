<#
.SYNOPSIS
    Tự động kéo sản phẩm Việt Nam từ Open Food Facts API và sinh lịch sử
    nhập kho, ca bán, hóa đơn bán hàng & trả hàng cho 2 tháng gần nhất
    vào CSDL Retail Core POS (SQL Server).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File Database/06_SeedOpenFoodFacts2Months.ps1
    powershell -ExecutionPolicy Bypass -File Database/06_SeedOpenFoodFacts2Months.ps1 -Server 'localhost\SQLEXPRESS' -Database 'RetailCorePosDemo' -MaxProducts 35 -Days 60
#>
[CmdletBinding()]
param(
    [string] $Server = 'localhost\SQLEXPRESS',
    [string] $Database = 'RetailCorePosDemo',
    [int] $MaxProducts = 32,
    [int] $Days = 60,
    [int] $Seed = 20261203,
    [string] $SqlOutputPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

function Sql-Str([string] $value) {
    if ($null -eq $value) { return 'NULL' }
    return "N'" + ($value.Replace("'", "''")) + "'"
}

function Sql-Utc([DateTime] $dtUtc) {
    return "'" + $dtUtc.ToString('yyyy-MM-ddTHH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture) + "'"
}

function Classify-Product([string] $name, [string[]] $cats) {
    $text = (($name + ' ' + ($cats -join ' ')).ToLowerInvariant())
    if ($text -match 'milk|sữa|sua|yogurt|dairy|cheese|phô mai') {
        return @{ Cat = 'OFF-NH-SUA'; Unit = 'Hộp'; MinP = 18; MaxP = 68 }
    }
    if ($text -match 'coffee|cà phê|ca phe|tea|trà|tra|matcha') {
        return @{ Cat = 'OFF-NH-TRACAFE'; Unit = 'Hộp'; MinP = 28; MaxP = 115 }
    }
    if ($text -match 'water|soda|cola|juice|nước|nuoc|drink|beverage|beer|bia|soft') {
        return @{ Cat = 'OFF-NH-DOUONG'; Unit = 'Chai'; MinP = 8; MaxP = 32 }
    }
    if ($text -match 'noodle|mì|mi |phở|pho|bún|bun|rice|gạo|gao|pasta|cháo') {
        return @{ Cat = 'OFF-NH-MIKHO'; Unit = 'Gói'; MinP = 6; MaxP = 48 }
    }
    if ($text -match 'sauce|nước mắm|tương|oil|dầu|dau|salt|muối|sugar|đường|spice|gia vị|hạt nêm') {
        return @{ Cat = 'OFF-NH-GIAVI'; Unit = 'Chai'; MinP = 15; MaxP = 75 }
    }
    return @{ Cat = 'OFF-NH-BANHKEO'; Unit = 'Gói'; MinP = 12; MaxP = 65 }
}

function Fetch-OpenFoodFactsVietnam([int] $limit, [Random] $rng) {
    $urls = @(
        'https://world.openfoodfacts.org/api/v2/search?countries_tags_en=vietnam&page_size=100&fields=code,product_name,product_name_vi,brands,categories_tags,quantity',
        'https://vn.openfoodfacts.org/api/v2/search?page_size=100&fields=code,product_name,product_name_vi,brands,categories_tags,quantity'
    )
    Write-Host "Dang keo danh sach san pham Viet Nam tu Open Food Facts..." -ForegroundColor Cyan

    $items = New-Object System.Collections.Generic.List[object]
    $seenNames = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::OrdinalIgnoreCase)

    $resp = $null
    foreach ($url in $urls) {
        try {
            $resp = Invoke-RestMethod -Uri $url -Headers @{ 'User-Agent' = 'RetailCorePOS-MI4090/1.0 (student-project)' } -TimeoutSec 20
            if ($resp -and $resp.products -and $resp.products.Count -gt 0) { break }
        }
        catch {
            Write-Warning "Thu nguon $url that bai ($($_.Exception.Message))."
        }
    }

    if ($resp -and $resp.products) {
        foreach ($p in $resp.products) {
            if ($items.Count -ge $limit) { break }
            $rawName = ''
            if ($p.PSObject.Properties['product_name_vi'] -and -not [string]::IsNullOrWhiteSpace($p.product_name_vi)) {
                $rawName = [string]$p.product_name_vi
            } elseif ($p.PSObject.Properties['product_name'] -and -not [string]::IsNullOrWhiteSpace($p.product_name)) {
                $rawName = [string]$p.product_name
            }
            $rawName = ($rawName -replace '[\r\n\t]+', ' ').Trim()
            if ($rawName.Length -lt 4 -or $rawName.Length -gt 95) { continue }

            $brand = ''
            if ($p.PSObject.Properties['brands'] -and -not [string]::IsNullOrWhiteSpace($p.brands)) {
                $brand = (([string]$p.brands).Split(',')[0]).Trim()
            }
            $qty = ''
            if ($p.PSObject.Properties['quantity'] -and -not [string]::IsNullOrWhiteSpace($p.quantity)) {
                $qty = (([string]$p.quantity) -replace '[\r\n\t]+', ' ').Trim()
            }

            $displayName = $rawName
            if ($qty.Length -gt 0 -and $qty.Length -le 18 -and $displayName.IndexOf($qty, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
                $displayName = "$displayName ($qty)"
            }
            if ($displayName.Length -gt 135) { $displayName = $displayName.Substring(0, 135).Trim() }
            if (-not $seenNames.Add($displayName)) { continue }

            $cats = @()
            if ($p.PSObject.Properties['categories_tags'] -and $p.categories_tags) {
                $cats = @($p.categories_tags | ForEach-Object { [string]$_ })
            }
            $info = Classify-Product -name $displayName -cats $cats
            $price = ($rng.Next($info.MinP, $info.MaxP + 1)) * 1000
            $cost = [int]([Math]::Floor(($price * ($rng.Next(68, 80) / 100.0)) / 1000.0) * 1000)
            if ($cost -lt 2000) { $cost = 2000 }

            $idx = $items.Count + 1
            $items.Add([pscustomobject]@{
                MaHang   = ('OFF-MH-{0:D3}' -f $idx)
                MaNhom   = $info.Cat
                TenHang  = $displayName
                DonVi    = $info.Unit
                GiaBan   = $price
                GiaNhap  = $cost
                Brand    = $brand
                Weight   = $rng.Next(1, 7)
            })
        }
        Write-Host ("Da keo thanh cong {0} san pham tu Open Food Facts." -f $items.Count) -ForegroundColor Green
    }
    else {
        Write-Warning "Open Food Facts API dang tam gian doan. Su dung danh muc 20 san pham Viet Nam du phong."
    }

    # Bo sung san pham du phong neu API tra ve it hon 15 san pham
    if ($items.Count -lt 15) {
        $fallback = @(
            @('OFF-NH-SUA',     'Sữa tươi Vinamilk ít đường 1L',         'Hộp',  36000, 27000),
            @('OFF-NH-SUA',     'Sữa đặc Ông Thọ đỏ 380g',               'Lon',  26000, 19000),
            @('OFF-NH-SUA',     'Sữa TH True Milk có đường lốc 4 hộp',   'Lốc',  38000, 29000),
            @('OFF-NH-SUA',     'Sữa chua ăn Vinamilk có đường lốc 4',   'Lốc',  28000, 21000),
            @('OFF-NH-DOUONG',  'Trà xanh Không Độ 455ml',               'Chai', 12000,  8000),
            @('OFF-NH-DOUONG',  'Nước tăng lực Sting dâu 330ml',         'Chai', 12000,  8000),
            @('OFF-NH-DOUONG',  'Coca-Cola lon 320ml',                   'Lon',  11000,  7500),
            @('OFF-NH-DOUONG',  'Nước suối Lavie 500ml',                 'Chai',  6000,  3500),
            @('OFF-NH-TRACAFE', 'Cà phê hòa tan G7 3in1 hộp 18 gói',     'Hộp',  58000, 44000),
            @('OFF-NH-TRACAFE', 'Trà túi lọc Lipton nhãn vàng 25 gói',   'Hộp',  42000, 31000),
            @('OFF-NH-TRACAFE', 'Nescafé 3in1 đậm vị hộp 20 gói',        'Hộp',  64000, 49000),
            @('OFF-NH-MIKHO',   'Mì Hảo Hảo tôm chua cay 75g',           'Gói',   5000,  3500),
            @('OFF-NH-MIKHO',   'Phở bò ăn liền Cung Đình 68g',          'Gói',   9000,  6500),
            @('OFF-NH-MIKHO',   'Mì Omachi xốt bò hầm gói 80g',          'Gói',   8500,  6000),
            @('OFF-NH-GIAVI',   'Nước mắm Nam Ngư 750ml',                'Chai', 45000, 34000),
            @('OFF-NH-GIAVI',   'Tương ớt Chin-Su 250g',                 'Chai', 18000, 13000),
            @('OFF-NH-GIAVI',   'Dầu ăn Simply đậu nành 1L',             'Chai', 68000, 54000),
            @('OFF-NH-BANHKEO', 'Bánh ChocoPie hộp 12 cái',              'Hộp',  62000, 47000),
            @('OFF-NH-BANHKEO', 'Snack khoai tây O''Star vị tảo biển',   'Gói',  14000, 10000),
            @('OFF-NH-BANHKEO', 'Bánh quy bơ Cosy Marie 144g',           'Gói',  24000, 18000)
        )
        foreach ($row in $fallback) {
            if ($items.Count -ge $limit) { break }
            if (-not $seenNames.Add($row[1])) { continue }
            $idx = $items.Count + 1
            $items.Add([pscustomobject]@{
                MaHang  = ('OFF-MH-{0:D3}' -f $idx)
                MaNhom  = $row[0]
                TenHang = $row[1]
                DonVi   = $row[2]
                GiaBan  = [int]$row[3]
                GiaNhap = [int]$row[4]
                Brand   = 'VN Retail'
                Weight  = $rng.Next(2, 7)
            })
        }
    }

    return ,$items.ToArray()
}

$rng = New-Object System.Random($Seed)
$products = Fetch-OpenFoodFactsVietnam -limit $MaxProducts -rng $rng

$sqlcmd = Get-Command sqlcmd -CommandType Application -ErrorAction Stop

# Xac dinh ngay hom nay theo gio Viet Nam (UTC+7)
$vnNow = [DateTime]::UtcNow.AddHours(7)
$todayVn = $vnNow.Date
$startVn = $todayVn.AddDays(-($Days - 1))

$categories = @(
    @('OFF-NH-SUA',     'Sữa & Chế phẩm sữa (OFF)'),
    @('OFF-NH-DOUONG',  'Đồ uống & Giải khát (OFF)'),
    @('OFF-NH-TRACAFE', 'Trà & Cà phê (OFF)'),
    @('OFF-NH-MIKHO',   'Mì gói & Thực phẩm khô (OFF)'),
    @('OFF-NH-GIAVI',   'Gia vị & Nước chấm (OFF)'),
    @('OFF-NH-BANHKEO', 'Bánh kẹo & Ăn vặt (OFF)')
)

$suppliers = @(
    @('OFF-NCC-01', 'NPP Hàng tiêu dùng Miền Bắc (OFF)', 'kinhdoanh@nppmienbac.example · 024 3888 1001'),
    @('OFF-NCC-02', 'NPP Thực phẩm & Đồ uống Việt (OFF)', 'order@tpviet.example · 028 3999 2002'),
    @('OFF-NCC-03', 'NPP Sữa & Bánh kẹo Tổng hợp (OFF)',  'sales@suabanhkeo.example · 024 3777 3003')
)

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('-- Auto-generated from Open Food Facts (Vietnam) + 2 months POS history')
[void]$sb.AppendLine('SET NOCOUNT ON;')
[void]$sb.AppendLine('SET XACT_ABORT ON;')
[void]$sb.AppendLine('SET ANSI_NULLS ON;')
[void]$sb.AppendLine('SET QUOTED_IDENTIFIER ON;')
[void]$sb.AppendLine("IF OBJECT_ID(N'dbo.BienDongKho', N'U') IS NULL THROW 50060, N'Run 01_Schema.sql and 02_SeedData.sql first.', 1;")
[void]$sb.AppendLine("IF EXISTS (SELECT 1 FROM dbo.NhomHang WHERE maNhom = 'OFF-NH-SUA') BEGIN PRINT N'Du lieu OFF-* da ton tai. Bo qua.'; RETURN; END;")
[void]$sb.AppendLine('BEGIN TRY')
[void]$sb.AppendLine('BEGIN TRANSACTION;')

# 1. NhomHang
foreach ($c in $categories) {
    [void]$sb.AppendLine("INSERT INTO dbo.NhomHang (maNhom, tenNhom, trangThai) VALUES ('$($c[0])', $(Sql-Str $c[1]), 'HoatDong');")
}

# 2. NhaCungCap
foreach ($ncc in $suppliers) {
    [void]$sb.AppendLine("INSERT INTO dbo.NhaCungCap (maNhaCungCap, tenNhaCungCap, thongTinLienHe) VALUES ('$($ncc[0])', $(Sql-Str $ncc[1]), $(Sql-Str $ncc[2]));")
}

# 3. MatHang (dam bao tenHang luon duy nhat ke ca khi trung voi danh muc san co)
foreach ($p in $products) {
    $safeName = Sql-Str $p.TenHang
    [void]$sb.AppendLine("INSERT INTO dbo.MatHang (maHang, maNhom, tenHang, donViTinh, giaBanHienHanh, trangThai) SELECT '$($p.MaHang)', '$($p.MaNhom)', CASE WHEN EXISTS (SELECT 1 FROM dbo.MatHang WHERE tenHang = $safeName) THEN LEFT($safeName, 130) + N' [$($p.MaHang)]' ELSE $safeName END, $(Sql-Str $p.DonVi), $($p.GiaBan), 'HoatDong';")
}

# 4. PhieuNhap + DongNhap + BienDongKho (nhap ton dau du cho 2 thang ban)
$importVn = $startVn.AddDays(-2).AddHours(9)
$importUtc = $importVn.AddHours(-7)
$dnSeq = 0
for ($sIdx = 0; $sIdx -lt $suppliers.Count; $sIdx++) {
    $maPn = ('OFF-PN-{0:D2}' -f ($sIdx + 1))
    $maNcc = $suppliers[$sIdx][0]
    $lucLap = Sql-Utc ($importUtc.AddMinutes($sIdx * 10))
    $lucXn  = Sql-Utc ($importUtc.AddMinutes($sIdx * 10 + 5))
    $hanTt  = $startVn.AddDays(28).ToString('yyyy-MM-dd')
    [void]$sb.AppendLine("INSERT INTO dbo.PhieuNhap (maPhieuNhap, maNhaCungCap, maNguoiLap, lucLap, lucXacNhan, trangThai, hanThanhToan) VALUES ('$maPn', '$maNcc', 'S-TK-KHO', $lucLap, $lucXn, 'DaXacNhan', '$hanTt');")

    for ($pIdx = $sIdx; $pIdx -lt $products.Count; $pIdx += $suppliers.Count) {
        $p = $products[$pIdx]
        $dnSeq++
        $maDn = ('OFF-DN-{0:D4}' -f $dnSeq)
        $qtyIn = 1000
        [void]$sb.AppendLine("INSERT INTO dbo.DongNhap (maDongNhap, maPhieuNhap, maHang, soLuongNhap, donGiaNhap) VALUES ('$maDn', '$maPn', '$($p.MaHang)', $qtyIn, $($p.GiaNhap));")
        [void]$sb.AppendLine("INSERT INTO dbo.BienDongKho (maHang, maDongNhap, loaiSuKien, soLuongThayDoi, thoiDiemGhi, khoaSuKien) VALUES ('$($p.MaHang)', '$maDn', 'NhapKho', $qtyIn, $lucXn, 'NhapKho:$maDn');")
    }
}

# Tao mang chon san pham theo trong so (de Top 10 co su phan hoa ro rang)
$weightedPool = New-Object System.Collections.Generic.List[object]
foreach ($p in $products) {
    for ($w = 0; $w -lt $p.Weight; $w++) { $weightedPool.Add($p) }
}

# 5. Sinh CaBan, HoaDon, DongBan, ThanhToanBan, PhieuTra trong $Days ngay gan nhat
$hdSeq = 0
$dbSeq = 0
$ttSeq = 0
$ptSeq = 0
$dtSeq = 0
$khSeq = 0
$totalInvoices = 0
$totalReturns = 0

# Phan bo gio ban thuc te (dong khach sang 8-11h va chieu toi 16-20h)
$peakHours = @(8, 9, 9, 10, 10, 11, 12, 14, 15, 16, 17, 17, 18, 18, 19, 19, 20, 21)

for ($dOffset = 0; $dOffset -lt $Days; $dOffset++) {
    $dayVn = $startVn.AddDays($dOffset)
    $dayTag = $dayVn.ToString('yyMMdd')
    $cashier = if (($dOffset % 2) -eq 0) { 'S-TK-TN1' } else { 'S-TK-TN2' }
    $maCa = "OFF-CA-$dayTag"

    $caMoUtc   = $dayVn.AddHours(7).AddMinutes(30).AddHours(-7)
    # Neu la hom nay, dong ca o luc hien tai hoac 21:30 VN (dam bao lucDong >= moi lucXacNhan)
    $caDongVn  = $dayVn.AddHours(22)
    $caDongUtc = $caDongVn.AddHours(-7)
    $tienDauCa = 500000L

    # So hoa don trong ngay: cuoi tuan nhieu hon ngay thuong
    $isWeekend = ($dayVn.DayOfWeek -eq [DayOfWeek]::Saturday -or $dayVn.DayOfWeek -eq [DayOfWeek]::Sunday)
    $numInvoices = if ($isWeekend) { $rng.Next(4, 8) } else { $rng.Next(2, 6) }
    # Dam bao hom nay, hom qua va cung ky thang truoc luon co it nhat 3 hoa don
    if ($dayVn -eq $todayVn -or $dayVn -eq $todayVn.AddDays(-1) -or $dayVn -eq $todayVn.AddMonths(-1)) {
        if ($numInvoices -lt 3) { $numInvoices = 3 }
    }

    $cashNetInShift = 0L
    $daySql = New-Object System.Text.StringBuilder

    for ($i = 0; $i -lt $numInvoices; $i++) {
        $hdSeq++
        $totalInvoices++
        $maHd = ('OFF-HD-{0:D5}' -f $hdSeq)
        $hourVn = $peakHours[$rng.Next(0, $peakHours.Count)]
        $minVn = $rng.Next(0, 58)
        $invVn = $dayVn.AddHours($hourVn).AddMinutes($minVn)
        $invUtc = $invVn.AddHours(-7)
        $lucLap = Sql-Utc $invUtc
        $lucXn  = Sql-Utc ($invUtc.AddSeconds(30))

        [void]$daySql.AppendLine("INSERT INTO dbo.HoaDon (maHoaDon, maCa, maNguoiLap, lucLap, lucXacNhan, trangThai) VALUES ('$maHd', '$maCa', '$cashier', $lucLap, $lucXn, 'DaXacNhan');")

        $numLines = $rng.Next(1, 5)
        $picked = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::Ordinal)
        $invTotal = 0L
        $firstLineMaDb = $null
        $firstLineItem = $null
        $firstLineQty  = 0

        for ($l = 0; $l -lt $numLines; $l++) {
            $prod = $weightedPool[$rng.Next(0, $weightedPool.Count)]
            if (-not $picked.Add($prod.MaHang)) { continue }
            $qty = $rng.Next(1, 5)
            $dbSeq++
            $maDb = ('OFF-DB-{0:D5}' -f $dbSeq)
            $lineAmt = [long]$qty * [long]$prod.GiaBan
            $invTotal += $lineAmt

            if ($null -eq $firstLineMaDb) {
                $firstLineMaDb = $maDb
                $firstLineItem = $prod
                $firstLineQty  = $qty
            }

            [void]$daySql.AppendLine("INSERT INTO dbo.DongBan (maDongBan, maHoaDon, maHang, soLuongBan, donGiaThucBan) VALUES ('$maDb', '$maHd', '$($prod.MaHang)', $qty, $($prod.GiaBan));")
            [void]$daySql.AppendLine("INSERT INTO dbo.BienDongKho (maHang, maDongBan, loaiSuKien, soLuongThayDoi, thoiDiemGhi, khoaSuKien) VALUES ('$($prod.MaHang)', '$maDb', 'XuatBan', -$qty, $lucXn, 'XuatBan:$maDb');")
        }

        $ttSeq++
        $maTt = ('OFF-TT-{0:D5}' -f $ttSeq)
        $isCash = ($rng.Next(0, 100) -lt 62)
        if ($isCash) {
            $cashNetInShift += $invTotal
            $khachDua = [long]([Math]::Ceiling($invTotal / 10000.0) * 10000)
            [void]$daySql.AppendLine("INSERT INTO dbo.ThanhToanBan (maThanhToan, maHoaDon, phuongThuc, soTienThanhToan, tienKhachDua) VALUES ('$maTt', '$maHd', 'TienMat', $invTotal, $khachDua);")
        } else {
            [void]$daySql.AppendLine("INSERT INTO dbo.ThanhToanBan (maThanhToan, maHoaDon, phuongThuc, soTienThanhToan, tienKhachDua) VALUES ('$maTt', '$maHd', 'ChuyenKhoan', $invTotal, NULL);")
        }

        # ~12% hoa don phat sinh 1 phieu tra mot phan (va dam bao hom nay co 1 phieu tra de KPI Tra hang co so lieu)
        $shouldReturn = ($null -ne $firstLineMaDb) -and (
            ($dayVn -eq $todayVn -and $i -eq 0) -or ($rng.Next(0, 100) -lt 11)
        )
        if ($shouldReturn) {
            $ptSeq++; $dtSeq++; $khSeq++; $totalReturns++
            $maPt = ('OFF-PT-{0:D4}' -f $ptSeq)
            $maDt = ('OFF-DT-{0:D4}' -f $dtSeq)
            $maKh = ('OFF-KH-{0:D4}' -f $khSeq)
            $retQty = 1
            $retAmt = [long]$retQty * [long]$firstLineItem.GiaBan
            $retUtc = $invUtc.AddMinutes(15)
            $retLap = Sql-Utc $retUtc
            $retXn  = Sql-Utc ($retUtc.AddSeconds(20))

            [void]$daySql.AppendLine("INSERT INTO dbo.PhieuTra (maPhieuTra, maHoaDon, maCaNhan, maNguoiNhan, lucLap, lucXacNhan, trangThai) VALUES ('$maPt', '$maHd', '$maCa', '$cashier', $retLap, $retXn, 'DaXacNhan');")
            [void]$daySql.AppendLine("INSERT INTO dbo.DongTra (maDongTra, maPhieuTra, maDongBan, soLuongTra, soLuongNhapLai) VALUES ('$maDt', '$maPt', '$firstLineMaDb', $retQty, $retQty);")
            [void]$daySql.AppendLine("INSERT INTO dbo.BienDongKho (maHang, maDongTra, loaiSuKien, soLuongThayDoi, thoiDiemGhi, khoaSuKien) VALUES ('$($firstLineItem.MaHang)', '$maDt', 'NhapTraHang', $retQty, $retXn, 'NhapTraHang:$maDt');")
            if ($isCash) {
                $cashNetInShift -= $retAmt
                [void]$daySql.AppendLine("INSERT INTO dbo.KhoanHoan (maKhoanHoan, maPhieuTra, phuongThuc, soTienHoan) VALUES ('$maKh', '$maPt', 'TienMat', $retAmt);")
            } else {
                [void]$daySql.AppendLine("INSERT INTO dbo.KhoanHoan (maKhoanHoan, maPhieuTra, phuongThuc, soTienHoan) VALUES ('$maKh', '$maPt', 'ChuyenKhoan', $retAmt);")
            }
        }
    }

    $duKien = $tienDauCa + $cashNetInShift
    if ($duKien -lt 0) { $duKien = 0 }
    $lech = @(-2000, 0, 0, 0, 0, 1000)[$rng.Next(0, 6)]
    $thucDem = [Math]::Max(0L, $duKien + $lech)

    [void]$sb.AppendLine("INSERT INTO dbo.CaBan (maCa, maNguoiMo, maNguoiChot, lucMo, tienMatDauCa, trangThai, lucDong, tienDuKienKhiChot, tienThucDem) VALUES ('$maCa', '$cashier', '$cashier', $(Sql-Utc $caMoUtc), $tienDauCa, 'DaDong', $(Sql-Utc $caDongUtc), $duKien, $thucDem);")
    [void]$sb.Append($daySql.ToString())
}

[void]$sb.AppendLine('COMMIT TRANSACTION;')
[void]$sb.AppendLine('END TRY')
[void]$sb.AppendLine('BEGIN CATCH')
[void]$sb.AppendLine('IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;')
[void]$sb.AppendLine('THROW;')
[void]$sb.AppendLine('END CATCH;')

$outFile = if ([string]::IsNullOrWhiteSpace($SqlOutputPath)) {
    Join-Path ([IO.Path]::GetTempPath()) ("pos_off_seed_" + [Guid]::NewGuid().ToString('N') + ".sql")
} else {
    $SqlOutputPath
}

$utf8Bom = New-Object System.Text.UTF8Encoding($true)
[IO.File]::WriteAllText($outFile, $sb.ToString(), $utf8Bom)

Write-Host ("Dang nap du lieu vao {0} / {1} ({2} san pham, {3} hoa don, {4} phieu tra trong {5} ngay)..." -f $Server, $Database, $products.Count, $totalInvoices, $totalReturns, $Days) -ForegroundColor Cyan

try {
    & $sqlcmd.Source -S $Server -d $Database -E -C -b -f 65001 -i $outFile
    if ($LASTEXITCODE -ne 0) {
        throw "sqlcmd failed with exit code $LASTEXITCODE"
    }
    Write-Host "Hoan tat! Da nap du lieu Open Food Facts + lich su 2 thang gan nhat thanh cong." -ForegroundColor Green
}
finally {
    if ([string]::IsNullOrWhiteSpace($SqlOutputPath) -and (Test-Path $outFile)) {
        Remove-Item $outFile -Force -ErrorAction SilentlyContinue
    }
}
