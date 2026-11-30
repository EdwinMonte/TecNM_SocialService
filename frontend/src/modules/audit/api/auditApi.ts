import { http } from '../../../shared/api/http'
import type { AuditLogFilterParams, PagedAuditLogsResponse } from '../types/audit'

export async function getAuditLogs(
  params?: AuditLogFilterParams,
): Promise<PagedAuditLogsResponse> {
  const cleanParams: Record<string, string | number> = {}

  if (params?.page) cleanParams.page = params.page
  if (params?.pageSize) cleanParams.pageSize = params.pageSize
  if (params?.search?.trim()) cleanParams.search = params.search.trim()
  if (params?.module?.trim()) cleanParams.module = params.module.trim()
  if (params?.tableName?.trim()) cleanParams.tableName = params.tableName.trim()
  if (params?.operation) cleanParams.operation = params.operation
  if (params?.actor?.trim()) cleanParams.actor = params.actor.trim()
  if (params?.recordPk?.trim()) cleanParams.recordPk = params.recordPk.trim()
  if (params?.from) cleanParams.from = params.from
  if (params?.to) cleanParams.to = params.to

  return (await http.get<PagedAuditLogsResponse>('/audit-logs', { params: cleanParams })).data
}
