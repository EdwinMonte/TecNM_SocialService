[CmdletBinding()]
param(
    [ValidateSet("logical", "physical", "pitr")]
    [string]$Mode = "physical",
    [Parameter(Mandatory = $true)]
    [string]$BackupPath,
    [string]$StorageBackupPath = "",
    [string]$TargetTime = "",
    [string]$EnvFile = ".env",
    [string]$PrimaryVolume = "tecnm_pg18_data",
    [string]$ReplicaVolume = "tecnm_pg18_replica_data",
    [string]$WalArchiveVolume = "tecnm_pg18_wal_archive",
    [string]$StorageVolume = "tecnm_storage_data",
    [string]$PrimaryContainer = "tecnm_postgres",
    [switch]$DryRun,
    [switch]$ConfirmDestructive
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

function Resolve-PhysicalChain([string]$LeafDir) {
    $resolvedLeaf = [System.IO.Path]::GetFullPath($LeafDir)
    if (-not (Test-Path (Join-Path $resolvedLeaf "backup_manifest"))) {
        throw "El directorio '$resolvedLeaf' no contiene un backup_manifest válido de PostgreSQL."
    }

    $physicalRoot = Split-Path $resolvedLeaf -Parent
    $chain = New-Object System.Collections.Generic.List[string]
    $cursor = Split-Path $resolvedLeaf -Leaf
    $visited = New-Object System.Collections.Generic.HashSet[string]

    while (-not [string]::IsNullOrWhiteSpace($cursor)) {
        if (-not $visited.Add($cursor)) { throw "Ciclo detectado en la cadena de respaldos ($cursor)." }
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

    return @{
        Root  = $physicalRoot
        Chain = $chain.ToArray()
    }
}

$resolvedBackup = [System.IO.Path]::GetFullPath($BackupPath)
if (-not (Test-Path $resolvedBackup)) { throw "No existe la ruta de respaldo: $resolvedBackup" }

if ($Mode -eq "pitr" -and [string]::IsNullOrWhiteSpace($TargetTime)) {
    throw "El modo 'pitr' requiere -TargetTime (ej. '2026-11-30 14:25:00+00')."
}

if (-not $DryRun -and -not $ConfirmDestructive) {
    throw "Operación destructiva bloqueada. Ejecute con -DryRun para simular o agregue -ConfirmDestructive para aplicar."
}

$envMap = Load-EnvMap $EnvFile
$pgDb = if ($env:POSTGRES_DB) { $env:POSTGRES_DB } else { $envMap["POSTGRES_DB"] }
$pgUser = if ($env:POSTGRES_USER) { $env:POSTGRES_USER } else { $envMap["POSTGRES_USER"] }
$pgPass = if ($env:POSTGRES_PASSWORD) { $env:POSTGRES_PASSWORD } else { $envMap["POSTGRES_PASSWORD"] }

if ($Mode -eq "logical") {
    Write-Host "[restore-db] Plan de restauración lógica desde: $resolvedBackup"
    if ($DryRun) {
        $dir = Split-Path $resolvedBackup -Parent
        $leaf = Split-Path $resolvedBackup -Leaf
        docker run --rm -v "${dir}:/backups:ro" postgres:18-alpine pg_restore --list "/backups/$leaf" | Select-Object -First 20
        Write-Host "DRY-RUN OK: El archivo dump es legible y válido." -ForegroundColor Cyan
        exit 0
    }

    docker compose stop backend db_replica
    Get-Content -LiteralPath $resolvedBackup -Raw -AsByteStream | docker exec -i -e PGPASSWORD=$pgPass $PrimaryContainer pg_restore -U $pgUser -d $pgDb --clean --if-exists --no-owner
    if ($LASTEXITCODE -ne 0) { throw "Falló pg_restore." }
}
else {
    $chainInfo = Resolve-PhysicalChain $resolvedBackup
    $physicalRoot = $chainInfo.Root
    $chainArgs = ($chainInfo.Chain | ForEach-Object { "/backups/$_" }) -join " "
    Write-Host "[restore-db] Cadena física detectada ($($chainInfo.Chain.Count) eslabones): $($chainInfo.Chain -join ' -> ')"

    if ($DryRun) {
        $tmpName = "dryrun_" + [guid]::NewGuid().ToString("N").Substring(0, 8)
        docker run --rm -v "${physicalRoot}:/backups:ro" postgres:18-alpine sh -c "pg_combinebackup -o /tmp/$tmpName $chainArgs && pg_verifybackup /tmp/$tmpName && rm -rf /tmp/$tmpName"
        if ($LASTEXITCODE -ne 0) { throw "Falló la validación pg_combinebackup/pg_verifybackup." }
        Write-Host "DRY-RUN OK: Cadena física combinada y verificada con pg_verifybackup." -ForegroundColor Cyan
        exit 0
    }

    Write-Host "[restore-db] Deteniendo backend, db_replica y db..."
    docker compose stop backend db_replica db

    $pitrSnippet = ""
    if ($Mode -eq "pitr") {
        $escTarget = $TargetTime.Replace("'", "''")
        $pitrSnippet = "touch /pgdata/18/docker/recovery.signal && printf '\nrestore_command = ''cp /var/lib/postgresql/wal_archive/%%f %%p''\nrecovery_target_time = ''$escTarget''\nrecovery_target_action = ''promote''\n' >> /pgdata/18/docker/postgresql.auto.conf"
    }

    $restoreScript = @"
set -eu
mkdir -p /tmp/combined
rm -rf /tmp/combined/*
pg_combinebackup -o /tmp/combined $chainArgs
pg_verifybackup /tmp/combined
mkdir -p /pgdata/18/docker
rm -rf /pgdata/18/docker/*
cp -a /tmp/combined/. /pgdata/18/docker/
$pitrSnippet
chown -R postgres:postgres /pgdata/18/docker
chmod 700 /pgdata/18/docker
rm -rf /tmp/combined
"@

    docker run --rm `
        -v "${physicalRoot}:/backups:ro" `
        -v "${PrimaryVolume}:/pgdata" `
        -v "${WalArchiveVolume}:/var/lib/postgresql/wal_archive:ro" `
        postgres:18-alpine sh -c $restoreScript
    if ($LASTEXITCODE -ne 0) { throw "Falló la restauración física en $PrimaryVolume." }

    Write-Host "[restore-db] Limpiando volumen de réplica ($ReplicaVolume) para re-sincronización automática..."
    docker run --rm -v "${ReplicaVolume}:/replica" postgres:18-alpine sh -c "rm -rf /replica/18/docker/*"
}

if (-not [string]::IsNullOrWhiteSpace($StorageBackupPath)) {
    $resolvedStorage = [System.IO.Path]::GetFullPath($StorageBackupPath)
    if (-not (Test-Path $resolvedStorage)) { throw "No existe el respaldo de documentos: $resolvedStorage" }
    if ($DryRun) {
        Write-Host "DRY-RUN: Se restauraría $resolvedStorage en volumen $StorageVolume." -ForegroundColor Cyan
    }
    else {
        $sDir = Split-Path $resolvedStorage -Parent
        $sLeaf = Split-Path $resolvedStorage -Leaf
        Write-Host "[restore-db] Restaurando documentos persistentes en $StorageVolume desde $sLeaf..."
        docker run --rm -v "${sDir}:/storage_bkp:ro" -v "${StorageVolume}:/target" postgres:18-alpine sh -c "rm -rf /target/* && tar -xzf /storage_bkp/$sLeaf -C /target"
        if ($LASTEXITCODE -ne 0) { throw "Falló la restauración del volumen $StorageVolume." }
    }
}

if (-not $DryRun) {
    Write-Host "[restore-db] Reiniciando stack completo (db, db_replica, backend, frontend)..."
    docker compose up -d
    Write-Host "OK: Restauración completada. Ejecute scripts/monitor-containers.ps1 para verificar salud y replicación." -ForegroundColor Green
}
