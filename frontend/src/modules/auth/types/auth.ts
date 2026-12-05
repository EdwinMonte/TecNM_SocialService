export type UserRole =
  | 'default'
  | 'student'
  | 'social_service_officer'
  | 'internship_coordinator'
  | 'department_head'
  | 'admin'

export interface UserResponse {
  id: number
  username: string
  email: string
  name: string
  roles: UserRole[]
}
