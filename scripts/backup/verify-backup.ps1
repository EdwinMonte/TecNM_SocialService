[CmdletBinding()]
param(
    [string]$BackupDir = "",
    [string]$EnvFile = ".env"
)

$ErrorActionPreference = "Stop"

function Load-EnvMap([string]$Path) {
    $map = @{}
    if (Test-Path $Path) {
        foreach ($raw in Get-Content $Path) {
            $line = $raw.Trim()
            if ([string]::IsNullOrWhiteSpace($line) -or $line.StartsWith("#")) { continue }
            $idx = $line.IndexOf("=")
            if ($idx -le 0) { continue }
            $map[$line.Substring(0, $idx).Trim()] = $line.Substring($idx + 1).Trim().Trim('"').Trim("'")
        }
    }
    return $map
}

$envMap = Load-EnvMap $EnvFile
if ([string]::IsNullOrWhiteSpace($BackupDir)) {
    $BackupDir = if ($env:BACKUP_DIR) { $env:BACKUP_DIR } elseif ($envMap["BACKUP_DIR"]) { $envMap["BACKUP_DIR"] } else { "./backups" }
}
$pgDb = if ($env:POSTGRES_DB) { $env:POSTGRES_DB } else { $envMap["POSTGRES_DB"] }
$pgUser = if ($env:POSTGRES_USER) { $env:POSTGRES_USER } else { $envMap["POSTGRES_USER"] }

$physicalRoot = Join-Path ([System.IO.Path]::GetFullPath($BackupDir)) "physical"
if (-not (Test-Path $physicalRoot)) { throw "No existe directorio de respaldos físicos: $physicalRoot" }

$latest = Get-ChildItem -Path $physicalRoot -Directory |
    Where-Object { Test-Path (Join-Path $_.FullName "backup_manifest") } |
    Sort-Object Name -Descending |
    Select-Object -First 1

if (-not $latest) { throw "No se encontró ningún respaldo físico válido en $physicalRoot." }

$chain = New-Object System.Collections.Generic.List[string]
$cursor = $latest.Name
while (-not [string]::IsNullOrWhiteSpace($cursor)) {
    $chain.Insert(0, $cursor)
    $metaPath = Join-Path (Join-Path $physicalRoot $cursor) "metadata.json"
    if (Test-Path $metaPath) {
        $meta = Get-Content $metaPath -Raw | ConvertFrom-Json
        $cursor = $meta.parent
    }
    else {
        $cursor = $null
    }
}

$chainArgs = ($chain | ForEach-Object { "/backups/$_" }) -join " "
$tempVol = "tecnm_dr_verify_" + [guid]::NewGuid().ToString("N").Substring(0, 10)
$tempContainer = "tecnm_dr_verify_" + [guid]::NewGuid().ToString("N").Substring(0, 10)

Write-Host "[verify-backup] Simulacro DR sobre cadena: $($chain -join ' -> ')"

try {
    docker volume create $tempVol | Out-Null

    docker run --rm `
        -v "${physicalRoot}:/backups:ro" `
        -v "${tempVol}:/target" `
        postgres:18-alpine sh -c "set -eu; pg_combinebackup -o /target/data $chainArgs && pg_verifybackup /target/data && chown -R postgres:postgres /target/data && chmod 700 /target/data"
    if ($LASTEXITCODE -ne 0) { throw "Falló pg_combinebackup o pg_verifybackup en simulacro DR." }

    docker run -d --rm --name $tempContainer `
        -v "${tempVol}:/target" `
        -e "PGDATA=/target/data" `
        postgres:18-alpine postgres -D /target/data -c archive_mode=off | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No se pudo arrancar el contenedor efímero de verificación." }

    $ready = $false
    for ($i = 0; $i -lt 30; $i++) {
        docker exec $tempContainer pg_isready -U $pgUser -d $pgDb *> $null
        if ($LASTEXITCODE -eq 0) { $ready = $true; break }
        Start-Sleep -Seconds 1
    }
    if (-not $ready) { throw "El contenedor efímero de PostgreSQL no respondió a tiempo." }

    $checkSql = @"
SELECT 'users' AS tabla, count(*) AS total FROM users
UNION ALL SELECT 'students', count(*) FROM students
UNION ALL SELECT 'social_services', count(*) FROM social_services
UNION ALL SELECT 'internships', count(*) FROM internships
UNION ALL SELECT 'expedient_documents', count(*) FROM expedient_documents
UNION ALL SELECT 'audit_logs', count(*) FROM audit_logs;
"@
    $checkSql | docker exec -i $tempContainer psql -v ON_ERROR_STOP=1 -U $pgUser -d $pgDb
    if ($LASTEXITCODE -ne 0) { throw "Falló la consulta de verificación de tablas críticas." }

    Write-Host "OK: Simulacro DR completado con éxito sobre $($latest.Name)." -ForegroundColor Green
}
finally {
    docker stop $tempContainer 2>$null | Out-Null
    docker volume rm -f $tempVol 2>$null | Out-Null
}
