export type AuditOperation = 'INSERT' | 'UPDATE' | 'SOFT_DELETE' | 'DELETE'

export interface AuditLogItem {
  id: number
  occurredAt: string
  tableName: string
  module: string
  operation: AuditOperation
  recordId: number | null
  recordPk: string
  actorUserId: number | null
  actorUsername: string | null
  actorEmail: string | null
  dbUser: string
  clientAddr: string | null
  applicationName: string | null
  transactionId: number
  requestId: string | null
  changedFields: string[]
  oldValues: Record<string, unknown> | null
  newValues: Record<string, unknown> | null
}

export interface AuditLogFilterParams {
  page?: number
  pageSize?: number
  search?: string
  module?: string
  tableName?: string
  operation?: AuditOperation | ''
  actor?: string
  recordPk?: string
  from?: string
  to?: string
}

export interface PagedAuditLogsResponse {
  items: AuditLogItem[]
  page: number
  pageSize: number
  totalItems: number
  totalPages: number
}
