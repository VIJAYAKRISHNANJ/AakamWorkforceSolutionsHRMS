import {
  BarChart3,
  Bell,
  Briefcase,
  Building2,
  CalendarCheck,
  CalendarDays,
  CheckSquare,
  ClipboardList,
  GraduationCap,
  LayoutDashboard,
  LogOut,
  MapPin,
  Receipt,
  Shield,
  Target,
  UserPlus,
  UserRound,
  Users,
  Wallet,
  Handshake,
  type LucideIcon,
} from 'lucide-react'

export interface NavItem {
  path: string
  label: string
  icon: LucideIcon
  /** Build phase that delivers this module (see the 15-phase plan) */
  phase: number
  section: 'Overview' | 'Organization' | 'Recruitment' | 'Workforce' | 'Payroll' | 'Growth' | 'System'
  description: string
  /** Shown only to users holding at least one of these permissions */
  anyPermission?: string[]
  /** Planned for after the MVP: kept in the plan, hidden from the menu until built */
  later?: boolean
}

export const NAV: NavItem[] = [
  { path: '/', label: 'Dashboard', icon: LayoutDashboard, phase: 1, section: 'Overview', description: 'Role-based dashboard with live tiles.' },
  { path: '/approvals', label: 'My Approvals', icon: CheckSquare, phase: 2, section: 'Overview', description: 'Leave requests and attendance corrections waiting for your decision.' },
  { path: '/notifications', label: 'Notifications', icon: Bell, phase: 1, section: 'Overview', description: 'In-app alerts and reminders.' },
  { path: '/profile', label: 'My profile', icon: UserRound, phase: 4, section: 'Overview', description: 'Your own employee record and documents.' },

  { path: '/organization', label: 'Organization', icon: Building2, phase: 3, section: 'Organization', description: 'Company details, departments, designations and the holiday calendar.' },
  { path: '/employees', label: 'Employees', icon: Users, phase: 4, section: 'Organization', description: 'Staff directory, employee records, documents and Excel import.' },

  { path: '/clients', label: 'Clients', icon: Handshake, phase: 5, section: 'Recruitment', description: 'Clients, contacts, contracts and client dashboard.', later: true },
  { path: '/requisitions', label: 'Requisitions', icon: ClipboardList, phase: 5, section: 'Recruitment', description: 'Job requisitions, vacancies and recruiter assignment.', later: true },
  { path: '/candidates', label: 'Candidates', icon: Briefcase, phase: 6, section: 'Recruitment', description: 'Candidate database, pipeline board and search.', later: true },
  { path: '/interviews', label: 'Interviews & Offers', icon: CalendarDays, phase: 7, section: 'Recruitment', description: 'Scheduling, scorecards, offer letters and careers page.', later: true },
  { path: '/onboarding', label: 'Onboarding', icon: UserPlus, phase: 8, section: 'Recruitment', description: 'Pre-joining, document verification and joining checklists.', later: true },

  { path: '/attendance', label: 'Attendance', icon: CalendarCheck, phase: 9, section: 'Workforce', description: 'Check in and out, your month, team today, corrections and the monthly register.' },
  { path: '/leave', label: 'Leave', icon: CalendarDays, phase: 10, section: 'Workforce', description: 'Apply for leave, see your balance and the team calendar; HR sets leave types and balances.' },
  { path: '/deployments', label: 'Deployments', icon: MapPin, phase: 12, section: 'Workforce', description: 'Client deployments, timesheets, billing and margins.', later: true },

  { path: '/payslips', label: 'My payslips', icon: Receipt, phase: 6, section: 'Payroll', description: 'Your monthly payslips as PDFs.' },
  { path: '/payroll', label: 'Payroll', icon: Wallet, phase: 6, section: 'Payroll', description: 'Salaries, PF / ESI / PT rates, monthly payroll runs and the salary register.', anyPermission: ['payroll.read'] },
  { path: '/exit', label: 'Exit & F&F', icon: LogOut, phase: 13, section: 'Payroll', description: 'Resignations, clearances and full & final settlement.', later: true },

  { path: '/performance', label: 'Performance', icon: Target, phase: 14, section: 'Growth', description: 'Goals, KPIs, reviews and ratings.', later: true },
  { path: '/training', label: 'Training', icon: GraduationCap, phase: 14, section: 'Growth', description: 'Courses, sessions, assessments and certificates.', later: true },
  { path: '/reports', label: 'Reports', icon: BarChart3, phase: 7, section: 'Growth', description: 'Excel reports: employee list, attendance register, leave balances, salary register.', anyPermission: ['employees.read', 'attendance.read', 'leave.read', 'payroll.read'] },

  { path: '/admin', label: 'Users & Roles', icon: Shield, phase: 2, section: 'System', description: 'Users, roles, permissions and audit log.', anyPermission: ['users.read', 'roles.read', 'audit.read'] },
]

/** Bottom tab bar on phones: the five most-used destinations */
export const MOBILE_TABS = ['/', '/attendance', '/leave', '/profile'] as const

/** Navigation items the user may see */
export function visibleNav(permissions: string[] | undefined): NavItem[] {
  const held = new Set(permissions ?? [])
  return NAV.filter((n) => !n.later && (!n.anyPermission || n.anyPermission.some((p) => held.has(p))))
}
