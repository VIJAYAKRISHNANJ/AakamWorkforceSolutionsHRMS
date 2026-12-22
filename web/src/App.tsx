import { BrowserRouter, Navigate, Route, Routes, useLocation } from 'react-router-dom'
import type { ReactNode } from 'react'
import { AuthProvider, useAuth } from './auth/AuthContext'
import { AppShell } from './layout/AppShell'
import { NAV } from './layout/nav'
import { ChangePasswordPage } from './pages/ChangePasswordPage'
import { ForgotPasswordPage, ResetPasswordPage } from './pages/ForgotPasswordPage'
import { DashboardPage } from './pages/DashboardPage'
import { LoginPage } from './pages/LoginPage'
import { ModulePlaceholder } from './pages/ModulePlaceholder'
import { AdminPage } from './pages/admin/AdminPage'
import { NotificationsPage } from './pages/NotificationsPage'
import { OrganizationPage } from './pages/organization/OrganizationPage'
import { EmployeesPage } from './pages/employees/EmployeesPage'
import { MyProfilePage } from './pages/employees/MyProfilePage'
import { AttendancePage } from './pages/attendance/AttendancePage'
import { ApprovalsPage } from './pages/ApprovalsPage'
import { LeavePage } from './pages/leave/LeavePage'
import { PayrollPage } from './pages/payroll/PayrollPage'
import { MyPayslipsPage } from './pages/payroll/MyPayslipsPage'
import { ReportsPage } from './pages/ReportsPage'

function RequireAuth({ children, allowPasswordChange = false }: { children: ReactNode; allowPasswordChange?: boolean }) {
  const { user } = useAuth()
  const location = useLocation()
  if (!user) return <Navigate to="/login" replace state={{ from: location.pathname }} />
  // A starting password must be replaced before anything else (FR-AUTH-012)
  if (user.mustChangePassword && !allowPasswordChange) return <Navigate to="/change-password" replace />
  return children
}

export default function App() {
  return (
    <AuthProvider>
      <BrowserRouter>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route path="/forgot-password" element={<ForgotPasswordPage />} />
          <Route path="/reset-password" element={<ResetPasswordPage />} />
          <Route
            path="/change-password"
            element={
              <RequireAuth allowPasswordChange>
                <ChangePasswordPage />
              </RequireAuth>
            }
          />
          <Route
            element={
              <RequireAuth>
                <AppShell />
              </RequireAuth>
            }
          >
            <Route index element={<DashboardPage />} />
            <Route path="admin/*" element={<AdminPage />} />
            <Route path="notifications" element={<NotificationsPage />} />
            <Route path="organization/*" element={<OrganizationPage />} />
            <Route path="employees/*" element={<EmployeesPage />} />
            <Route path="profile" element={<MyProfilePage />} />
            <Route path="attendance/*" element={<AttendancePage />} />
            <Route path="approvals" element={<ApprovalsPage />} />
            <Route path="leave/*" element={<LeavePage />} />
            <Route path="payroll/*" element={<PayrollPage />} />
            <Route path="payslips" element={<MyPayslipsPage />} />
            <Route path="reports" element={<ReportsPage />} />
            {NAV.filter((n) => !['/', '/admin', '/notifications', '/organization', '/employees', '/profile', '/attendance', '/approvals', '/leave', '/payroll', '/payslips', '/reports'].includes(n.path)).map((n) => (
              <Route key={n.path} path={n.path.slice(1) + '/*'} element={<ModulePlaceholder item={n} />} />
            ))}
          </Route>
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </BrowserRouter>
    </AuthProvider>
  )
}
