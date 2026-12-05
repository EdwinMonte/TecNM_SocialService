import { http } from '../../../shared/api/http'
import type { PagedUsersResponse, RoleItem, SaveUserRequest, UserDetail } from '../types/users'

export async function getUsers(params: {
  page?: number
  pageSize?: number
  search?: string
  role?: string
  isActive?: boolean
}): Promise<PagedUsersResponse> {
  const { data } = await http.get<PagedUsersResponse>('/users', { params })
  return data
}

export async function getUserById(id: number): Promise<UserDetail> {
  const { data } = await http.get<UserDetail>(`/users/${id}`)
  return data
}

export async function createUser(payload: SaveUserRequest): Promise<UserDetail> {
  const { data } = await http.post<UserDetail>('/users', payload)
  return data
}

export async function updateUser(id: number, payload: SaveUserRequest): Promise<UserDetail> {
  const { data } = await http.put<UserDetail>(`/users/${id}`, payload)
  return data
}

export async function setUserStatus(id: number, isActive: boolean): Promise<UserDetail> {
  const { data } = await http.patch<UserDetail>(`/users/${id}/status`, { isActive })
  return data
}

export async function getRoles(): Promise<RoleItem[]> {
  const { data } = await http.get<RoleItem[]>('/roles')
  return data
}
