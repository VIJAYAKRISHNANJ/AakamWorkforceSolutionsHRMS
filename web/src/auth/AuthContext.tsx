import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { authApi, setUnauthorizedHandler, tokenStore, type CurrentUser, type LoginResponse } from '../lib/api'

const USER_KEY = 'aakam.user'

interface AuthState {
  user: CurrentUser | null
  login: (username: string, password: string) => Promise<CurrentUser>
  changePassword: (currentPassword: string, newPassword: string) => Promise<void>
  logout: () => void
}

const AuthContext = createContext<AuthState | null>(null)

function loadUser(): CurrentUser | null {
  if (!tokenStore.get()) return null
  try {
    const raw = localStorage.getItem(USER_KEY)
    return raw ? (JSON.parse(raw) as CurrentUser) : null
  } catch {
    return null
  }
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<CurrentUser | null>(loadUser)

  const clearSession = useCallback(() => {
    tokenStore.clear()
    localStorage.removeItem(USER_KEY)
    setUser(null)
  }, [])

  const applySession = useCallback((res: LoginResponse) => {
    tokenStore.set(res.accessToken)
    localStorage.setItem(USER_KEY, JSON.stringify(res.user))
    setUser(res.user)
  }, [])

  // Any 401 on a signed-in request ends the session (expired, password changed elsewhere, or deactivated)
  useEffect(() => {
    setUnauthorizedHandler(clearSession)
    return () => setUnauthorizedHandler(null)
  }, [clearSession])

  // On app start, confirm the stored session is still valid and refresh the user's details
  useEffect(() => {
    if (!tokenStore.get()) return
    authApi
      .me()
      .then((u) => {
        localStorage.setItem(USER_KEY, JSON.stringify(u))
        setUser(u)
      })
      .catch(() => {
        /* 401 is handled by the unauthorized handler; network errors keep the cached user */
      })
  }, [])

  const login = useCallback(
    async (username: string, password: string) => {
      const res = await authApi.login(username, password)
      applySession(res)
      return res.user
    },
    [applySession],
  )

  const changePassword = useCallback(
    async (currentPassword: string, newPassword: string) => {
      applySession(await authApi.changePassword(currentPassword, newPassword))
    },
    [applySession],
  )

  const logout = useCallback(() => {
    authApi.logout().catch(() => {})
    clearSession()
  }, [clearSession])

  const value = useMemo(() => ({ user, login, changePassword, logout }), [user, login, changePassword, logout])
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

// eslint-disable-next-line react-refresh/only-export-components
export function useAuth() {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider')
  return ctx
}
