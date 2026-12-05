export interface UserListItem {
  id: number
  username: string
  email: string
  fullName: string
  roles: string[]
  isActive: boolean
  isLinkedToLoginControl: boolean
  studentId: number | null
}

export interface UserDetail extends UserListItem {
  firstName: string
  firstSurname: string
  secondSurname: string | null
  googleEmail: string | null
  microsoftEmail: string | null
  createdAt: string
  updatedAt: string
}

export interface PagedUsersResponse {
  items: UserListItem[]
  page: number
  pageSize: number
  totalItems: number
  totalPages: number
}

export interface SaveUserRequest {
  email: string
  firstName: string
  firstSurname: string
  secondSurname: string | null
  roles: string[]
}

export interface RoleItem {
  id: number
  name: string
  description: string | null
}
