param(
    [string]$HostName = "",
    [string]$ServerIp = "",
    [string]$OutDir = "",
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $projectRoot ".docker/certs" }

New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$crt = Join-Path $OutDir "server.crt"
$key = Join-Path $OutDir "server.key"
if ((Test-Path $crt) -and (Test-Path $key) -and -not $Force) {
    Write-Host "Certificados existentes conservados en $OutDir (usa -Force para regenerar)."
    exit 0
}

$openssl = Get-Command openssl -ErrorAction SilentlyContinue
if (-not $openssl) {
    $gitOpenSsl = "C:\Program Files\Git\usr\bin\openssl.exe"
    if (Test-Path $gitOpenSsl) { $openssl = $gitOpenSsl }
    else { throw "No se encontró OpenSSL. Instala OpenSSL o Git for Windows." }
} else { $openssl = $openssl.Source }

$sans = New-Object System.Collections.Generic.List[string]
$sans.Add("DNS:localhost")
$sans.Add("IP:127.0.0.1")
if (-not [string]::IsNullOrWhiteSpace($HostName) -and $HostName -ne "localhost") {
    $sans.Add("DNS:$HostName")
}
if (-not [string]::IsNullOrWhiteSpace($ServerIp) -and $ServerIp -ne "127.0.0.1") {
    $sans.Add("IP:$ServerIp")
}
$cn = if (-not [string]::IsNullOrWhiteSpace($HostName)) { $HostName } elseif (-not [string]::IsNullOrWhiteSpace($ServerIp)) { $ServerIp } else { "localhost" }
$sanText = [string]::Join(",", $sans)

& $openssl req -x509 -nodes -days 365 -newkey rsa:2048 `
    -keyout $key -out $crt `
    -subj "/CN=$cn" `
    -addext "subjectAltName=$sanText"
if ($LASTEXITCODE -ne 0) { throw "No se pudieron generar los certificados TLS." }

Write-Host "Certificados TLS generados en $OutDir (CN=$cn, SAN=$sanText)."
