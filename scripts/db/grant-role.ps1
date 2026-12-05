[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Email,
    [ValidateSet("admin", "department_head")]
    [string]$Role = "admin",
    [string]$EnvFile = ".env",
    [string]$PostgresBin = "C:/Program Files/PostgreSQL/19/bin"
)

$ErrorActionPreference = "Stop"
$projectRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$envPath = if ([System.IO.Path]::IsPathRooted($EnvFile)) { $EnvFile } else { Join-Path $projectRoot $EnvFile }
if (-not (Test-Path -LiteralPath $envPath)) { throw "No se encontró $envPath" }

$envVars = @{}
foreach ($rawLine in Get-Content -LiteralPath $envPath) {
    $line = $rawLine.Trim()
    if ([string]::IsNullOrWhiteSpace($line) -or $line.StartsWith('#')) { continue }
    $idx = $line.IndexOf('=')
    if ($idx -le 0) { continue }
    $envVars[$line.Substring(0, $idx).Trim()] = $line.Substring($idx + 1).Trim().Trim('"', "'")
}

$psqlCmd = Get-Command psql -ErrorAction SilentlyContinue
$psqlBin = if ($psqlCmd) { $psqlCmd.Source } elseif (Test-Path (Join-Path $PostgresBin "psql.exe")) { Join-Path $PostgresBin "psql.exe" } else { $null }
if (-not $psqlBin) { throw "No se encontró psql.exe." }

$pgHost = if ($envVars["POSTGRES_HOST_CLI"]) { $envVars["POSTGRES_HOST_CLI"] } elseif ($envVars["POSTGRES_HOST"] -and $envVars["POSTGRES_HOST"] -ne "host.docker.internal") { $envVars["POSTGRES_HOST"] } else { "127.0.0.1" }
$pgPort = if ($envVars["POSTGRES_PORT"]) { [int]$envVars["POSTGRES_PORT"] } else { 5432 }
$normEmail = $Email.Trim().ToLowerInvariant().Replace("'", "''")

$sql = @"
BEGIN;
SELECT set_config('app.current_username', 'cli:grant-role', true);
DO `$`$
DECLARE
    v_user_id bigint;
    v_role_id bigint;
BEGIN
    SELECT id INTO v_role_id FROM roles WHERE name = '$Role' AND deleted_at IS NULL;
    IF v_role_id IS NULL THEN RAISE EXCEPTION 'No existe el rol activo $Role.'; END IF;

    SELECT id INTO v_user_id FROM users
    WHERE deleted_at IS NULL
      AND (lower(email) = '$normEmail' OR lower(username) = '$normEmail' OR lower(microsoft_email) = '$normEmail' OR lower(google_email) = '$normEmail')
    LIMIT 1;
    IF v_user_id IS NULL THEN RAISE EXCEPTION 'Usuario no encontrado: $normEmail. Primero debe iniciar sesión vía TecNM_LoginControl.'; END IF;

    INSERT INTO user_roles (user_id, role_id) VALUES (v_user_id, v_role_id)
    ON CONFLICT (user_id, role_id) WHERE deleted_at IS NULL DO NOTHING;

    UPDATE user_roles SET deleted_at = CURRENT_TIMESTAMP, updated_at = CURRENT_TIMESTAMP
    WHERE user_id = v_user_id AND role_id = 1 AND deleted_at IS NULL;

    UPDATE users SET session_version = session_version + 1, updated_at = CURRENT_TIMESTAMP
    WHERE id = v_user_id;
END `$`$;
COMMIT;
"@

$prevPass = $env:PGPASSWORD
$env:PGPASSWORD = $envVars["POSTGRES_PASSWORD"]
try {
    $sql | & $psqlBin -v ON_ERROR_STOP=1 -h $pgHost -p $pgPort -U $envVars["POSTGRES_USER"] -d $envVars["POSTGRES_DB"]
    if ($LASTEXITCODE -ne 0) { throw "Falló la asignación de rol $Role." }
    Write-Host "OK: Rol $Role asignado a $Email." -ForegroundColor Green
}
finally {
    $env:PGPASSWORD = $prevPass
}
