import { http } from '../../../shared/api/http'
import type { UserResponse } from '../types/auth'

export async function me(): Promise<UserResponse> {
  const { data } = await http.get<UserResponse>('/auth/me')
  return data
}

export async function logout(): Promise<void> {
  await http.post('/auth/logout')
}
