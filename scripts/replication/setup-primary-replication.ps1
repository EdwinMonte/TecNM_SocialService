[CmdletBinding()]
param(
    [string]$ContainerName = "tecnm_postgres",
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
            $k = $line.Substring(0, $idx).Trim()
            $v = $line.Substring($idx + 1).Trim().Trim('"').Trim("'")
            $map[$k] = $v
        }
    }
    return $map
}

$envMap = Load-EnvMap $EnvFile
$pgUser = if ($env:POSTGRES_USER) { $env:POSTGRES_USER } else { $envMap["POSTGRES_USER"] }
$pgDb = if ($env:POSTGRES_DB) { $env:POSTGRES_DB } else { $envMap["POSTGRES_DB"] }
$repUser = if ($env:POSTGRES_REPLICATION_USER) { $env:POSTGRES_REPLICATION_USER } else { $envMap["POSTGRES_REPLICATION_USER"] }
$repPass = if ($env:POSTGRES_REPLICATION_PASSWORD) { $env:POSTGRES_REPLICATION_PASSWORD } else { $envMap["POSTGRES_REPLICATION_PASSWORD"] }
$repSlot = if ($env:POSTGRES_REPLICATION_SLOT) { $env:POSTGRES_REPLICATION_SLOT } elseif ($envMap["POSTGRES_REPLICATION_SLOT"]) { $envMap["POSTGRES_REPLICATION_SLOT"] } else { "tecnm_replica_slot" }

if ([string]::IsNullOrWhiteSpace($pgUser) -or [string]::IsNullOrWhiteSpace($pgDb) -or [string]::IsNullOrWhiteSpace($repUser) -or [string]::IsNullOrWhiteSpace($repPass)) {
    throw "Faltan POSTGRES_USER, POSTGRES_DB, POSTGRES_REPLICATION_USER o POSTGRES_REPLICATION_PASSWORD en entorno o $EnvFile."
}

$escPass = $repPass.Replace("'", "''")
$sql = @"
DO `$`$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '$repUser') THEN
        EXECUTE format('CREATE ROLE %I WITH REPLICATION LOGIN ENCRYPTED PASSWORD %L', '$repUser', '$escPass');
    ELSE
        EXECUTE format('ALTER ROLE %I WITH REPLICATION LOGIN ENCRYPTED PASSWORD %L', '$repUser', '$escPass');
    END IF;
END
`$`$;
SELECT pg_create_physical_replication_slot('$repSlot')
WHERE NOT EXISTS (SELECT 1 FROM pg_replication_slots WHERE slot_name = '$repSlot');
"@

$sql | docker exec -i $ContainerName psql -v ON_ERROR_STOP=1 -U $pgUser -d $pgDb
if ($LASTEXITCODE -ne 0) { throw "No se pudo configurar el rol/slot de replicación en $ContainerName." }

$hbaCmd = "HBA=`"`${PGDATA}/pg_hba.conf`"; RULE='host replication $repUser all scram-sha-256'; grep -Fq `"`$RULE`" `"`$HBA`" || printf '\n# Replicación física interna\n%s\n' `"`$RULE`" >> `"`$HBA`""
docker exec $ContainerName sh -c $hbaCmd
if ($LASTEXITCODE -ne 0) { throw "No se pudo actualizar pg_hba.conf en $ContainerName." }

docker exec $ContainerName psql -v ON_ERROR_STOP=1 -U $pgUser -d $pgDb -c "SELECT pg_reload_conf();"
if ($LASTEXITCODE -ne 0) { throw "No se pudo recargar configuración de PostgreSQL." }

Write-Host "OK: Replicación habilitada en $ContainerName (usuario=$repUser, slot=$repSlot)." -ForegroundColor Green
