import type { RouteRecordRaw } from 'vue-router'

export const auditRoutes: RouteRecordRaw[] = [
  {
    path: 'audit',
    name: 'audit-logs',
    component: () => import('./views/AuditLogsView.vue'),
    meta: { requiresAuth: true, roles: ['admin', 'department_head'] },
  },
]
