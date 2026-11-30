[CmdletBinding()]
param(
    [double]$CpuThreshold = 85.0,
    [double]$MemThreshold = 85.0,
    [string[]]$Containers = @("tecnm_postgres", "tecnm_postgres_replica", "tecnm_backend", "tecnm_frontend")
)

$ErrorActionPreference = "Stop"

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    Write-Error "Docker CLI no está disponible en el PATH."
    exit 2
}

$alerts = New-Object System.Collections.Generic.List[string]
$rows = New-Object System.Collections.Generic.List[object]

foreach ($name in $Containers) {
    $inspectRaw = docker inspect $name 2>$null
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($inspectRaw)) {
        $rows.Add([PSCustomObject]@{
            Container = $name
            State     = "missing"
            Health    = "n/a"
            CPU       = "n/a"
            Memory    = "n/a"
            MemPct    = "n/a"
            PIDs      = "n/a"
            Restarts  = "n/a"
            OOMKilled = "n/a"
        })
        $alerts.Add("${name}: contenedor no encontrado.")
        continue
    }

    $info = ($inspectRaw | ConvertFrom-Json)[0]
    $state = $info.State.Status
    $health = if ($info.State.Health) { $info.State.Health.Status } else { "none" }
    $oomKilled = [bool]$info.State.OOMKilled
    $restarts = [int]$info.RestartCount
    $memLimitBytes = [int64]$info.HostConfig.Memory
    $nanoCpus = [int64]$info.HostConfig.NanoCpus
    $pidsLimit = [int64]$info.HostConfig.PidsLimit

    $cpuPctText = "n/a"
    $memUsageText = "n/a"
    $memPctText = "n/a"
    $pidsText = "n/a"

    if ($state -eq "running") {
        $statsLine = docker stats --no-stream --format "{{.CPUPerc}}|{{.MemUsage}}|{{.MemPerc}}|{{.PIDs}}" $name 2>$null
        if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($statsLine)) {
            $parts = $statsLine.Split("|")
            $cpuPctText = $parts[0].Trim()
            $memUsageText = $parts[1].Trim()
            $memPctText = $parts[2].Trim()
            $pidsText = $parts[3].Trim()

            $cpuVal = 0.0
            if ([double]::TryParse(($cpuPctText -replace '%', ''), [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$cpuVal)) {
                $cpuLimitCores = if ($nanoCpus -gt 0) { $nanoCpus / 1e9 } else { 1.0 }
                $normalizedCpuPct = $cpuVal / $cpuLimitCores
                if ($normalizedCpuPct -ge $CpuThreshold) {
                    $alerts.Add("${name}: CPU $([math]::Round($normalizedCpuPct, 1))% del límite >= ${CpuThreshold}%.")
                }
            }

            $memVal = 0.0
            if ([double]::TryParse(($memPctText -replace '%', ''), [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$memVal)) {
                if ($memVal -ge $MemThreshold) {
                    $alerts.Add("${name}: RAM ${memVal}% >= ${MemThreshold}%.")
                }
            }
        }
    }
    else {
        $alerts.Add("${name}: estado actual '${state}' (esperado 'running').")
    }

    if ($health -eq "unhealthy") {
        $alerts.Add("${name}: healthcheck en estado 'unhealthy'.")
    }

    if ($oomKilled) {
        $alerts.Add("${name}: terminó previamente por OOMKilled.")
    }

    if ($memLimitBytes -le 0) {
        $alerts.Add("${name}: sin límite de memoria RAM configurado.")
    }

    if ($nanoCpus -le 0) {
        $alerts.Add("${name}: sin límite de CPU configurado.")
    }

    $rows.Add([PSCustomObject]@{
        Container = $name
        State     = $state
        Health    = $health
        CPU       = $cpuPctText
        Memory    = $memUsageText
        MemPct    = $memPctText
        PIDs      = if ($pidsLimit -gt 0) { "${pidsText}/${pidsLimit}" } else { $pidsText }
        Restarts  = $restarts
        OOMKilled = $oomKilled
    })
}

$rows | Format-Table -AutoSize

if ($alerts.Count -gt 0) {
    Write-Host "ALERTAS DETECTADAS:" -ForegroundColor Red
    foreach ($alert in $alerts) {
        Write-Host " - $alert" -ForegroundColor Red
    }
    exit 1
}

Write-Host "OK: Todos los contenedores están saludables y dentro de los umbrales (CPU < ${CpuThreshold}%, RAM < ${MemThreshold}%)." -ForegroundColor Green
exit 0
