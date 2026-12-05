export type AuditOperation = 'INSERT' | 'UPDATE' | 'SOFT_DELETE' | 'DELETE'
export type AuditRecordStatus = 'all' | 'active' | 'deleted'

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

export interface AuditActorRef {
  id: number
  username: string
  email: string
  fullName: string
}

export interface AuditRecordItem {
  entity: string
  tableName: string
  id: number
  label: string
  secondaryLabel: string | null
  isDeleted: boolean
  createdAt: string
  createdBy: AuditActorRef | null
  updatedAt: string
  updatedBy: AuditActorRef | null
  deletedAt: string | null
  deletedBy: AuditActorRef | null
}

export interface AuditRecordFilterParams {
  entity?: string
  status?: AuditRecordStatus
  search?: string
  actorUserId?: number
  from?: string
  to?: string
  page?: number
  pageSize?: number
}

export interface PagedAuditRecordsResponse {
  items: AuditRecordItem[]
  page: number
  pageSize: number
  totalItems: number
  totalPages: number
}
