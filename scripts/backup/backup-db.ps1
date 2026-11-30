[CmdletBinding()]
param(
    [ValidateSet("full", "incremental", "logical")]
    [string]$Mode = "full",
    [string]$BackupDir = "",
    [string]$EnvFile = ".env",
    [string]$DockerNetwork = "tecnm_data_net",
    [string]$PrimaryHost = "db",
    [string]$PrimaryContainer = "tecnm_postgres",
    [string]$StorageVolume = "tecnm_storage_data",
    [bool]$IncludeStorage = $true,
    [int]$RetentionDays = 0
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
            $k = $line.Substring(0, $idx).Trim()
            $v = $line.Substring($idx + 1).Trim().Trim('"').Trim("'")
            $map[$k] = $v
        }
    }
    return $map
}

function Get-ConfigValue([hashtable]$Map, [string]$Key, [string]$Default = "") {
    $envVal = [Environment]::GetEnvironmentVariable($Key)
    if (-not [string]::IsNullOrWhiteSpace($envVal)) { return $envVal }
    if ($Map.ContainsKey($Key) -and -not [string]::IsNullOrWhiteSpace($Map[$Key])) { return $Map[$Key] }
    return $Default
}

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw "Docker CLI no está disponible en el PATH."
}

$envMap = Load-EnvMap $EnvFile
$pgDb = Get-ConfigValue $envMap "POSTGRES_DB"
$pgUser = Get-ConfigValue $envMap "POSTGRES_USER"
$pgPass = Get-ConfigValue $envMap "POSTGRES_PASSWORD"
$repUser = Get-ConfigValue $envMap "POSTGRES_REPLICATION_USER"
$repPass = Get-ConfigValue $envMap "POSTGRES_REPLICATION_PASSWORD"

if ([string]::IsNullOrWhiteSpace($BackupDir)) {
    $BackupDir = Get-ConfigValue $envMap "BACKUP_DIR" "./backups"
}
if ($RetentionDays -le 0) {
    $retText = Get-ConfigValue $envMap "BACKUP_RETENTION_DAYS" "28"
    $RetentionDays = [int]$retText
}

$resolvedBackupDir = [System.IO.Path]::GetFullPath($BackupDir)
$physicalRoot = Join-Path $resolvedBackupDir "physical"
$logicalRoot = Join-Path $resolvedBackupDir "logical"
$storageRoot = Join-Path $resolvedBackupDir "storage"
New-Item -ItemType Directory -Force -Path $physicalRoot, $logicalRoot, $storageRoot | Out-Null

$timestamp = (Get-Date).ToUniversalTime().ToString("yyyyMMdd_HHmmss")
$startedAt = (Get-Date).ToUniversalTime()
$storageBackupFile = $null

function Backup-StorageVolume([string]$BackupKind) {
    if (-not $IncludeStorage) { return $null }
    $markerFile = Join-Path $storageRoot ".last_storage_sync"
    $effectiveKind = $BackupKind
    if ($effectiveKind -eq "incremental" -and -not (Test-Path $markerFile)) {
        $effectiveKind = "full"
    }

    $archiveName = "storage_${effectiveKind}_${timestamp}.tar.gz"
    $mountStorage = "${StorageVolume}:/source:ro"
    $mountOut = "${storageRoot}:/out"

    if ($effectiveKind -eq "full") {
        docker run --rm -v $mountStorage -v $mountOut postgres:18-alpine sh -c "tar -czf /out/$archiveName -C /source . && sha256sum /out/$archiveName > /out/$archiveName.sha256 && touch /out/.last_storage_sync"
        if ($LASTEXITCODE -ne 0) { throw "Falló el respaldo del volumen de documentos $StorageVolume." }
        return (Join-Path $storageRoot $archiveName)
    }
    else {
        $incScript = "set -eu; cd /source; LIST=`$(mktemp); find . -type f -newer /out/.last_storage_sync > `"`$LIST`"; if [ -s `"`$LIST`" ]; then tar -czf /out/$archiveName -T `"`$LIST`" && sha256sum /out/$archiveName > /out/$archiveName.sha256 && echo CHANGED; else echo NO_CHANGES; fi; rm -f `"`$LIST`"; touch /out/.last_storage_sync"
        $out = docker run --rm -v $mountStorage -v $mountOut postgres:18-alpine sh -c $incScript
        if ($LASTEXITCODE -ne 0) { throw "Falló el respaldo incremental del volumen de documentos $StorageVolume." }
        if ($out -match "NO_CHANGES") { return $null }
        return (Join-Path $storageRoot $archiveName)
    }
}

if ($Mode -eq "logical") {
    if ([string]::IsNullOrWhiteSpace($pgDb) -or [string]::IsNullOrWhiteSpace($pgUser)) {
        throw "Faltan POSTGRES_DB o POSTGRES_USER en entorno o $EnvFile."
    }

    $dumpName = "${pgDb}_${timestamp}.dump"
    $dumpPath = Join-Path $logicalRoot $dumpName
    Write-Host "[backup-db] Generando respaldo lógico $dumpName..."
    docker exec -e PGPASSWORD=$pgPass $PrimaryContainer pg_dump -U $pgUser -d $pgDb -Fc -Z 6 > $dumpPath
    if ($LASTEXITCODE -ne 0) { throw "Falló pg_dump sobre $PrimaryContainer." }

    # Validar tabla de contenidos con pg_restore --list
    docker run --rm -v "${logicalRoot}:/backups:ro" postgres:18-alpine pg_restore --list "/backups/$dumpName" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Validación pg_restore --list falló para $dumpName." }

    $hash = (Get-FileHash -Algorithm SHA256 -Path $dumpPath).Hash.ToLowerInvariant()
    "$hash  $dumpName" | Set-Content -Path "$dumpPath.sha256" -Encoding ascii
    $storageBackupFile = Backup-StorageVolume "full"
    Write-Host "OK: Respaldo lógico verificado en $dumpPath (SHA256=$hash)." -ForegroundColor Green
}
else {
    if ([string]::IsNullOrWhiteSpace($repUser) -or [string]::IsNullOrWhiteSpace($repPass)) {
        throw "Faltan POSTGRES_REPLICATION_USER o POSTGRES_REPLICATION_PASSWORD en entorno o $EnvFile."
    }

    $effectiveMode = $Mode
    $parentName = $null
    $parentManifestInContainer = $null

    if ($effectiveMode -eq "incremental") {
        $candidates = Get-ChildItem -Path $physicalRoot -Directory |
            Where-Object { Test-Path (Join-Path $_.FullName "backup_manifest") } |
            Sort-Object Name -Descending
        if ($candidates.Count -eq 0) {
            Write-Host "[backup-db] No existe respaldo físico previo; escalando automáticamente a modo full." -ForegroundColor Yellow
            $effectiveMode = "full"
        }
        else {
            $parentName = $candidates[0].Name
            $parentManifestInContainer = "/backups/$parentName/backup_manifest"
        }
    }

    $prefix = if ($effectiveMode -eq "full") { "full" } else { "inc" }
    $backupName = "${prefix}_${timestamp}"
    $backupPath = Join-Path $physicalRoot $backupName
    Write-Host "[backup-db] Ejecutando respaldo físico ($effectiveMode) -> $backupName..."

    $pgArgs = @(
        "run", "--rm",
        "--network", $DockerNetwork,
        "-e", "PGPASSWORD=$repPass",
        "-v", "${physicalRoot}:/backups",
        "postgres:18-alpine",
        "sh", "-c"
    )

    $baseCmd = if ($effectiveMode -eq "full") {
        "pg_basebackup -h $PrimaryHost -p 5432 -U $repUser -D /backups/$backupName -Fp -X stream --checkpoint=fast --manifest-checksums=SHA256 && pg_verifybackup /backups/$backupName"
    }
    else {
        "pg_basebackup -h $PrimaryHost -p 5432 -U $repUser -D /backups/$backupName --incremental=$parentManifestInContainer -Fp -X stream --checkpoint=fast --manifest-checksums=SHA256 && pg_verifybackup /backups/$backupName"
    }

    & docker @pgArgs $baseCmd
    if ($LASTEXITCODE -ne 0) { throw "Falló pg_basebackup/pg_verifybackup para $backupName." }

    $storageBackupFile = Backup-StorageVolume $effectiveMode
    $finishedAt = (Get-Date).ToUniversalTime()

    $metadata = [ordered]@{
        name            = $backupName
        mode            = $effectiveMode
        parent          = $parentName
        createdAtUtc    = $startedAt.ToString("o")
        completedAtUtc  = $finishedAt.ToString("o")
        durationSeconds = [math]::Round(($finishedAt - $startedAt).TotalSeconds, 2)
        storageBackup   = if ($storageBackupFile) { Split-Path $storageBackupFile -Leaf } else { $null }
        verified        = $true
    }
    $metadata | ConvertTo-Json -Depth 4 | Set-Content -Path (Join-Path $backupPath "metadata.json") -Encoding utf8

    Write-Host "OK: Respaldo físico ($effectiveMode) verificado con pg_verifybackup en $backupPath." -ForegroundColor Green
}

# Retención segura (no elimina respaldos full referenciados por incrementales vigentes)
$cutoff = (Get-Date).ToUniversalTime().AddDays(-$RetentionDays)

Get-ChildItem -Path $logicalRoot -File | Where-Object { $_.LastWriteTimeUtc -lt $cutoff } | Remove-Item -Force -ErrorAction SilentlyContinue
Get-ChildItem -Path $storageRoot -File | Where-Object { $_.Name -ne ".last_storage_sync" -and $_.LastWriteTimeUtc -lt $cutoff } | Remove-Item -Force -ErrorAction SilentlyContinue

$allPhysical = Get-ChildItem -Path $physicalRoot -Directory | Sort-Object Name
$referencedParents = New-Object System.Collections.Generic.HashSet[string]
foreach ($dir in $allPhysical) {
    $metaFile = Join-Path $dir.FullName "metadata.json"
    if (Test-Path $metaFile) {
        $meta = Get-Content $metaFile -Raw | ConvertFrom-Json
        if ($dir.LastWriteTimeUtc -ge $cutoff -and -not [string]::IsNullOrWhiteSpace($meta.parent)) {
            [void]$referencedParents.Add($meta.parent)
        }
    }
}

foreach ($dir in $allPhysical) {
    if ($dir.LastWriteTimeUtc -lt $cutoff -and -not $referencedParents.Contains($dir.Name)) {
        Remove-Item -Path $dir.FullName -Recurse -Force -ErrorAction SilentlyContinue
    }
}

exit 0
