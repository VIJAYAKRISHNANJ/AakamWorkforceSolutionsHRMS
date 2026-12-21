// Development-only stand-in for the API, used when VITE_USE_MOCK_API=true
// (e.g. before the .NET backend is running). Never enabled in production builds.
import { ApiError, type LoginResponse } from './api'

export async function mockLogin(username: string, password: string): Promise<LoginResponse> {
  await new Promise((r) => setTimeout(r, 400))
  const demoUser = import.meta.env.VITE_DEMO_USER
  const demoPassword = import.meta.env.VITE_DEMO_PASSWORD
  if (!demoUser || username.trim().toLowerCase() !== demoUser.toLowerCase() || password !== demoPassword) {
    throw new ApiError('Invalid username or password.', 401)
  }
  return {
    accessToken: 'mock-token',
    expiresAt: new Date(Date.now() + 30 * 60 * 1000).toISOString(),
    user: {
      id: 'demo-admin',
      name: 'Demo Admin',
      email: demoUser,
      roles: ['SuperAdmin'],
      tenantName: 'Aakam Workforce Solution',
    },
  }
}
