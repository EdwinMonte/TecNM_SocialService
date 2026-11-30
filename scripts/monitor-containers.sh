#!/usr/bin/env bash
set -euo pipefail

CPU_THRESHOLD=85
MEM_THRESHOLD=85
CONTAINERS=("tecnm_postgres" "tecnm_postgres_replica" "tecnm_backend" "tecnm_frontend")

while [[ $# -gt 0 ]]; do
  case "$1" in
    --cpu-threshold)
      CPU_THRESHOLD="$2"
      shift 2
      ;;
    --mem-threshold)
      MEM_THRESHOLD="$2"
      shift 2
      ;;
    *)
      echo "Uso: $0 [--cpu-threshold 85] [--mem-threshold 85]" >&2
      exit 2
      ;;
  esac
done

if ! command -v docker >/dev/null 2>&1; then
  echo "ERROR: Docker CLI no está disponible en el PATH." >&2
  exit 2
fi

ALERTS=()

printf "%-16s %-10s %-10s %-8s %-22s %-8s %-10s %-8s %-10s\n" \
  "CONTAINER" "STATE" "HEALTH" "CPU" "MEMORY" "MEM%" "PIDS" "RESTARTS" "OOMKILLED"
printf "%-16s %-10s %-10s %-8s %-22s %-8s %-10s %-8s %-10s\n" \
  "---------" "-----" "------" "---" "------" "----" "----" "--------" "---------"

for name in "${CONTAINERS[@]}"; do
  if ! inspect_line=$(docker inspect --format '{{.State.Status}}|{{if .State.Health}}{{.State.Health.Status}}{{else}}none{{end}}|{{.State.OOMKilled}}|{{.RestartCount}}|{{.HostConfig.Memory}}|{{.HostConfig.NanoCpus}}|{{.HostConfig.PidsLimit}}' "$name" 2>/dev/null); then
    printf "%-16s %-10s %-10s %-8s %-22s %-8s %-10s %-8s %-10s\n" \
      "$name" "missing" "n/a" "n/a" "n/a" "n/a" "n/a" "n/a" "n/a"
    ALERTS+=("${name}: contenedor no encontrado.")
    continue
  fi

  IFS='|' read -r state health oom_killed restarts mem_limit nano_cpus pids_limit <<< "$inspect_line"

  cpu_pct="n/a"
  mem_usage="n/a"
  mem_pct="n/a"
  pids_cur="n/a"

  if [[ "$state" == "running" ]]; then
    if stats_line=$(docker stats --no-stream --format '{{.CPUPerc}}|{{.MemUsage}}|{{.MemPerc}}|{{.PIDs}}' "$name" 2>/dev/null); then
      IFS='|' read -r cpu_pct mem_usage mem_pct pids_cur <<< "$stats_line"

      cpu_num="${cpu_pct%\%}"
      mem_num="${mem_pct%\%}"

      if awk -v cpu="$cpu_num" -v nano="$nano_cpus" -v thr="$CPU_THRESHOLD" 'BEGIN { cores = (nano > 0 ? nano / 1000000000 : 1); exit !((cpu / cores) >= thr) }'; then
        ALERTS+=("${name}: CPU (${cpu_pct}) supera el umbral del ${CPU_THRESHOLD}% de su límite.")
      fi

      if awk -v mem="$mem_num" -v thr="$MEM_THRESHOLD" 'BEGIN { exit !(mem >= thr) }'; then
        ALERTS+=("${name}: RAM (${mem_pct}) >= ${MEM_THRESHOLD}%.")
      fi
    fi
  else
    ALERTS+=("${name}: estado actual '${state}' (esperado 'running').")
  fi

  [[ "$health" == "unhealthy" ]] && ALERTS+=("${name}: healthcheck 'unhealthy'.")
  [[ "$oom_killed" == "true" ]] && ALERTS+=("${name}: terminó previamente por OOMKilled.")
  [[ "$mem_limit" -le 0 ]] && ALERTS+=("${name}: sin límite de memoria RAM configurado.")
  [[ "$nano_cpus" -le 0 ]] && ALERTS+=("${name}: sin límite de CPU configurado.")

  pids_display="$pids_cur"
  if [[ "$pids_limit" -gt 0 && "$pids_cur" != "n/a" ]]; then
    pids_display="${pids_cur}/${pids_limit}"
  fi

  printf "%-16s %-10s %-10s %-8s %-22s %-8s %-10s %-8s %-10s\n" \
    "$name" "$state" "$health" "$cpu_pct" "$mem_usage" "$mem_pct" "$pids_display" "$restarts" "$oom_killed"
done

if [[ ${#ALERTS[@]} -gt 0 ]]; then
  echo ""
  echo "ALERTAS DETECTADAS:" >&2
  for alert in "${ALERTS[@]}"; do
    echo " - $alert" >&2
  done
  exit 1
fi

echo ""
echo "OK: Todos los contenedores están saludables y dentro de los umbrales (CPU < ${CPU_THRESHOLD}%, RAM < ${MEM_THRESHOLD}%)."
exit 0
