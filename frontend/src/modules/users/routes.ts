import type { RouteRecordRaw } from 'vue-router'

export const usersRoutes: RouteRecordRaw[] = [
  {
    path: 'users',
    name: 'users-list',
    component: () => import('./views/UsersListView.vue'),
    meta: {
      requiresAuth: true,
      roles: ['admin', 'department_head'],
      title: 'Usuarios y Roles',
    },
  },
]
