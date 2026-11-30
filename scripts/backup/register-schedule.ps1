[CmdletBinding()]
param(
    [string]$ProjectRoot = (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent),
    [string]$BackupDir = "",
    [string]$TaskPrefix = "TecNM-SSPP"
)

$ErrorActionPreference = "Stop"

$backupScript = Join-Path $ProjectRoot "scripts\backup\backup-db.ps1"
$verifyScript = Join-Path $ProjectRoot "scripts\backup\verify-backup.ps1"
$dirArg = if (-not [string]::IsNullOrWhiteSpace($BackupDir)) { "-BackupDir `"$BackupDir`"" } else { "" }

$tasks = @(
    @{
        Name    = "${TaskPrefix}-Backup-Full-Weekly"
        Trigger = New-ScheduledTaskTrigger -Weekly -DaysOfWeek Sunday -At "02:00"
        Action  = New-ScheduledTaskAction -Execute "pwsh.exe" -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$backupScript`" -Mode full $dirArg" -WorkingDirectory $ProjectRoot
        Desc    = "Respaldo físico completo semanal (PostgreSQL 18 + storage_data)"
    },
    @{
        Name    = "${TaskPrefix}-Backup-Incremental-Daily"
        Trigger = New-ScheduledTaskTrigger -Weekly -DaysOfWeek Monday,Tuesday,Wednesday,Thursday,Friday,Saturday -At "02:00"
        Action  = New-ScheduledTaskAction -Execute "pwsh.exe" -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$backupScript`" -Mode incremental $dirArg" -WorkingDirectory $ProjectRoot
        Desc    = "Respaldo físico incremental diario (PostgreSQL 18 + storage_data)"
    },
    @{
        Name    = "${TaskPrefix}-DR-Verify-Monthly"
        Trigger = New-ScheduledTaskTrigger -Weekly -WeeksInterval 4 -DaysOfWeek Sunday -At "03:30"
        Action  = New-ScheduledTaskAction -Execute "pwsh.exe" -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$verifyScript`" $dirArg" -WorkingDirectory $ProjectRoot
        Desc    = "Simulacro automatizado de restauración DR en contenedor aislado"
    }
)

foreach ($task in $tasks) {
    Register-ScheduledTask `
        -TaskName $task.Name `
        -Trigger $task.Trigger `
        -Action $task.Action `
        -Description $task.Desc `
        -Force | Out-Null
    Write-Host "Registrada tarea programada: $($task.Name)" -ForegroundColor Green
}
