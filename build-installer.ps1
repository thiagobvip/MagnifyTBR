$ErrorActionPreference = 'Stop'

$projectDir = $PSScriptRoot
$csproj = Join-Path $projectDir 'MagnifyTBR.csproj'
$publishDir = Join-Path $projectDir 'publish-uiaccess'
$installerDir = Join-Path $projectDir 'installer'
$issFile = Join-Path $installerDir 'MagnifyTBR.iss'
$cerFile = Join-Path $installerDir 'MagnifyTBR.cer'
$iconFile = Join-Path $projectDir 'MagnifyTBR.ico'
$distDir = Join-Path $projectDir 'dist'
$certSubject = 'CN=MagnifyTBR Code Signing'

$dotnet = 'C:\Users\Thiago\tools\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) {
    $cmd = Get-Command dotnet.exe -ErrorAction SilentlyContinue
    if ($cmd) { $dotnet = $cmd.Source } else { throw 'dotnet.exe nao encontrado.' }
}

Write-Host '=== 1. Gerando icone MagnifyTBR.ico ===' -ForegroundColor Cyan
Add-Type -AssemblyName System.Drawing
function New-MagnifyIconFile([string]$OutPath) {
    $sizes = @(16, 32, 48, 256)
    $pngBlobs = @()
    foreach ($sz in $sizes) {
        $bmp = New-Object System.Drawing.Bitmap($sz, $sz)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.Clear([System.Drawing.Color]::Transparent)

        # Fundo arredondado escuro + lente ciano
        $pad = [float]($sz * 0.08)
        $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 15, 23, 42))
        $g.FillEllipse($bgBrush, $pad, $pad, $sz - 2 * $pad, $sz - 2 * $pad)

        $lensFill = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(85, 56, 189, 248))
        $penWidth = [Math]::Max(1.6, $sz * 0.105)
        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 56, 189, 248), $penWidth)
        $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

        $lx = [float]($sz * 0.20)
        $ly = [float]($sz * 0.20)
        $ld = [float]($sz * 0.44)
        $g.FillEllipse($lensFill, $lx, $ly, $ld, $ld)
        $g.DrawEllipse($pen, $lx, $ly, $ld, $ld)
        $g.DrawLine($pen, [float]($sz * 0.58), [float]($sz * 0.58), [float]($sz * 0.78), [float]($sz * 0.78))

        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngBlobs += ,($ms.ToArray())

        $ms.Dispose(); $pen.Dispose(); $lensFill.Dispose(); $bgBrush.Dispose(); $g.Dispose(); $bmp.Dispose()
    }

    $fs = [System.IO.File]::Create($OutPath)
    $bw = New-Object System.IO.BinaryWriter($fs)
    try {
        $bw.Write([uint16]0)               # Reserved
        $bw.Write([uint16]1)               # Type = ICO
        $bw.Write([uint16]$sizes.Count)    # Count
        $offset = 6 + (16 * $sizes.Count)
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $sz = $sizes[$i]
            $blob = $pngBlobs[$i]
            $bw.Write([byte]$(if ($sz -eq 256) { 0 } else { $sz }))
            $bw.Write([byte]$(if ($sz -eq 256) { 0 } else { $sz }))
            $bw.Write([byte]0)
            $bw.Write([byte]0)
            $bw.Write([uint16]1)
            $bw.Write([uint16]32)
            $bw.Write([uint32]$blob.Length)
            $bw.Write([uint32]$offset)
            $offset += $blob.Length
        }
        foreach ($blob in $pngBlobs) {
            $bw.Write($blob)
        }
    } finally {
        $bw.Dispose()
        $fs.Dispose()
    }
}
New-MagnifyIconFile -OutPath $iconFile
Write-Host "Icone gerado: $iconFile"

Write-Host '=== 2. Localizando ou instalando Inno Setup 6 ===' -ForegroundColor Cyan
function Find-Iscc {
    $candidates = @(
        'C:\Users\Thiago\AppData\Local\Programs\Inno Setup 6\ISCC.exe',
        'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
        'C:\Program Files\Inno Setup 6\ISCC.exe',
        'C:\Users\Thiago\tools\InnoSetup6\ISCC.exe'
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) { return $c }
    }
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    return $null
}

$iscc = Find-Iscc
if (-not $iscc) {
    Write-Host 'Inno Setup 6 nao encontrado. Instalando para o usuario atual via winget...'
    & winget install --id JRSoftware.InnoSetup -e --scope user --silent --accept-package-agreements --accept-source-agreements
    $iscc = Find-Iscc
    if (-not $iscc) {
        throw 'Nao foi possivel localizar ISCC.exe apos a instalacao do Inno Setup 6.'
    }
}
Write-Host "ISCC encontrado: $iscc"

Write-Host '=== 3. Criando/reutilizando certificado de assinatura (CurrentUser\My) ===' -ForegroundColor Cyan
$minNotBefore = [datetime]::new(2025, 1, 1)
$cert = Get-ChildItem Cert:\CurrentUser\My |
    Where-Object { $_.Subject -eq $certSubject -and $_.HasPrivateKey -and $_.NotBefore -le $minNotBefore } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if (-not $cert) {
    $cert = New-SelfSignedCertificate `
        -Type CodeSigningCert `
        -Subject $certSubject `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -KeyExportPolicy NonExportable `
        -KeyLength 2048 `
        -HashAlgorithm SHA256 `
        -NotBefore ([datetime]::new(2024, 1, 1)) `
        -NotAfter ([datetime]::new(2036, 1, 1))
    Write-Host "Certificado criado: $($cert.Thumbprint) (Validade: $($cert.NotBefore.ToString('yyyy-MM-dd')) ate $($cert.NotAfter.ToString('yyyy-MM-dd')))"
} else {
    Write-Host "Reutilizando certificado: $($cert.Thumbprint) (Validade: $($cert.NotBefore.ToString('yyyy-MM-dd')) ate $($cert.NotAfter.ToString('yyyy-MM-dd')))"
}

Export-Certificate -Cert $cert -FilePath $cerFile -Force | Out-Null
Write-Host "Certificado publico exportado: $cerFile"

Write-Host '=== 4. Publicando MagnifyTBR (self-contained win-x64 + uiAccess="true") ===' -ForegroundColor Cyan
if (Test-Path $publishDir) {
    Remove-Item -Path $publishDir -Recurse -Force
}
& $dotnet publish $csproj -c Release -r win-x64 --self-contained true -p:EnableUIAccess=true -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish falhou com codigo $LASTEXITCODE" }

Write-Host '=== 5. Assinando MagnifyTBR.exe ===' -ForegroundColor Cyan
$appExe = Join-Path $publishDir 'MagnifyTBR.exe'
$sigApp = Set-AuthenticodeSignature -FilePath $appExe -Certificate $cert -HashAlgorithm SHA256
if (-not $sigApp.SignerCertificate) {
    throw "Falha ao assinar MagnifyTBR.exe: $($sigApp.StatusMessage)"
}
Write-Host "MagnifyTBR.exe assinado (Thumbprint=$($sigApp.SignerCertificate.Thumbprint), Status=$($sigApp.Status))"

Write-Host '=== 6. Compilando instalador ===' -ForegroundColor Cyan
[xml]$projXml = Get-Content -Path $csproj -Raw
$appVersion = ($projXml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
if (-not $appVersion) { $appVersion = '1.0.0' }

New-Item -ItemType Directory -Path $distDir -Force | Out-Null
& $iscc "/DMyAppVersion=$appVersion" "/DMyCertThumbprint=$($cert.Thumbprint)" $issFile
if ($LASTEXITCODE -ne 0) { throw "ISCC falhou com codigo $LASTEXITCODE" }

$setupExe = Join-Path $distDir "MagnifyTBR-Setup-$appVersion.exe"
$sigSetup = Set-AuthenticodeSignature -FilePath $setupExe -Certificate $cert -HashAlgorithm SHA256
Write-Host "Instalador assinado (Status=$($sigSetup.Status))"

Get-Item $setupExe | Select-Object FullName, @{Name='SizeMB';Expression={[math]::Round($_.Length / 1MB, 2)}}, LastWriteTime
Write-Host "CERT_THUMBPRINT=$($cert.Thumbprint)"
Write-Host 'BUILD_INSTALLER_SUCCESS'
