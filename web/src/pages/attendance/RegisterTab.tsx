import { useEffect, useState, type FormEvent } from 'react'
import { ChevronLeft, ChevronRight, Download, Loader2, Lock, LockOpen } from 'lucide-react'
import { attendanceApi, type Register } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { Badge, EmptyState, ErrorBanner, Modal } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { codeCell, hours, MONTHS, shiftMonth } from '../../lib/attendance'
import { formatDate } from '../../lib/format'

interface Editing {
  employeeId: string
  name: string
  date: string
}

function EditDay(props: { edit: Editing; onClose: () => void; onSaved: () => void }) {
  const [checkIn, setCheckIn] = useState('')
  const [checkOut, setCheckOut] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await attendanceApi.editRecord({ employeeId: props.edit.employeeId, date: props.edit.date, checkIn: checkIn || null, checkOut: checkOut || null })
      props.onSaved()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title={`${props.edit.name} · ${formatDate(props.edit.date)}`}
      onClose={props.onClose}
      footer={
        <>
          <button className={secondaryButton} onClick={props.onClose} type="button">
            Cancel
          </button>
          <button className={primaryButton} form="edit-day" disabled={busy}>
            {busy && <Loader2 className="size-4 animate-spin" />}
            Save
          </button>
        </>
      }
    >
      <ErrorBanner message={error} />
      <form id="edit-day" onSubmit={submit} className="space-y-4">
        <div className="grid grid-cols-2 gap-4">
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="ed-in">
              Check in
            </label>
            <input id="ed-in" type="time" className={inputClass} value={checkIn} onChange={(e) => setCheckIn(e.target.value)} />
          </div>
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="ed-out">
              Check out
            </label>
            <input id="ed-out" type="time" className={inputClass} value={checkOut} onChange={(e) => setCheckOut(e.target.value)} />
          </div>
        </div>
        <p className="text-muted text-xs">Leave both empty to clear the day. The change is marked as corrected and recorded in the audit log.</p>
      </form>
    </Modal>
  )
}

export function RegisterTab() {
  const { user } = useAuth()
  const canManage = user?.permissions.includes('attendance.manage') ?? false
  const [ym, setYm] = useState(() => ({ year: new Date().getFullYear(), month: new Date().getMonth() + 1 }))
  const [data, setData] = useState<Register | null>(null)
  const [version, setVersion] = useState(0)
  const [busy, setBusy] = useState<'export' | 'lock' | null>(null)
  const [editing, setEditing] = useState<Editing | null>(null)
  const [confirmLock, setConfirmLock] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [today] = useState(todayIso)

  useEffect(() => {
    let live = true
    attendanceApi
      .register(ym.year, ym.month)
      .then((r) => live && (setData(r), setError(null)))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load the register.'))
    return () => {
      live = false
    }
  }, [ym, version])

  async function exportXlsx() {
    setBusy('export')
    setError(null)
    try {
      const blob = await attendanceApi.exportRegister(ym.year, ym.month)
      const url = URL.createObjectURL(blob)
      const a = document.createElement('a')
      a.href = url
      a.download = `attendance-${ym.year}-${String(ym.month).padStart(2, '0')}.xlsx`
      a.click()
      setTimeout(() => URL.revokeObjectURL(url), 10_000)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not export.')
    } finally {
      setBusy(null)
    }
  }

  async function toggleLock() {
    if (!data) return
    setBusy('lock')
    setError(null)
    try {
      if (data.locked) await attendanceApi.unlock(ym.year, ym.month)
      else await attendanceApi.lock(ym.year, ym.month)
      setConfirmLock(false)
      setVersion((v) => v + 1)
    } catch (err) {
      setConfirmLock(false)
      setError(err instanceof Error ? err.message : 'Could not change the lock.')
    } finally {
      setBusy(null)
    }
  }

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2">
          <button className={secondaryButton + ' p-2'} onClick={() => setYm(shiftMonth(ym.year, ym.month, -1))} aria-label="Previous month">
            <ChevronLeft className="size-4" />
          </button>
          <span className="w-40 text-center text-lg font-semibold">
            {MONTHS[ym.month - 1]} {ym.year}
          </span>
          <button className={secondaryButton + ' p-2'} onClick={() => setYm(shiftMonth(ym.year, ym.month, 1))} aria-label="Next month">
            <ChevronRight className="size-4" />
          </button>
          {data?.locked && (
            <Badge>
              <Lock className="mr-1 size-3" /> Locked
            </Badge>
          )}
        </div>
        <div className="flex gap-2">
          {canManage && data && (
            <button className={secondaryButton} onClick={() => setConfirmLock(true)} disabled={busy !== null}>
              {data.locked ? <LockOpen className="size-4" /> : <Lock className="size-4" />}
              {data.locked ? 'Unlock month' : 'Lock month'}
            </button>
          )}
          <button className={primaryButton} onClick={exportXlsx} disabled={busy !== null || !data}>
            {busy === 'export' ? <Loader2 className="size-4 animate-spin" /> : <Download className="size-4" />}
            Export to Excel
          </button>
        </div>
      </div>

      <ErrorBanner message={error} />

      {!data ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading register…
          </div>
        )
      ) : data.rows.length === 0 ? (
        <EmptyState>No employees were employed in this month.</EmptyState>
      ) : (
        <>
          <div className="border-line overflow-x-auto rounded-xl border bg-white">
            <table className="text-xs">
              <thead className="bg-slate-50">
                <tr>
                  <th className="sticky left-0 z-10 min-w-44 bg-slate-50 px-3 py-2 text-left font-semibold">Employee</th>
                  {data.days.map((d) => (
                    <th
                      key={d.date}
                      title={d.holidayName ?? undefined}
                      className={'min-w-8 px-1 py-2 text-center font-medium ' + (d.holidayName || d.weeklyOff ? 'text-slate-400' : '')}
                    >
                      {Number(d.date.slice(8))}
                      <div className="text-[10px] font-normal">{d.weekday.slice(0, 2)}</div>
                    </th>
                  ))}
                  <th className="px-2 py-2 font-semibold">P</th>
                  <th className="px-2 py-2 font-semibold">HD</th>
                  <th className="px-2 py-2 font-semibold">A</th>
                  <th className="px-2 py-2 font-semibold">Late</th>
                  <th className="px-2 py-2 font-semibold">Leave</th>
                  <th className="px-2 py-2 font-semibold">LOP</th>
                  <th className="px-2 py-2 font-semibold whitespace-nowrap">Payable</th>
                  <th className="px-2 py-2 font-semibold">Hours</th>
                </tr>
              </thead>
              <tbody className="divide-line divide-y">
                {data.rows.map((r) => (
                  <tr key={r.employeeId}>
                    <td className="sticky left-0 z-10 bg-white px-3 py-2">
                      <div className="font-medium">{r.name}</div>
                      <div className="text-muted">{r.employeeCode}</div>
                    </td>
                    {r.days.map((c, i) => {
                      const date = data.days[i].date
                      // HR can set any day of employment up to today, while the month is open
                      const editable = canManage && !data.locked && c.code !== '-' && date <= today
                      return (
                        <td key={date} className="p-0.5 text-center">
                          <button
                            disabled={!editable}
                            onClick={() => setEditing({ employeeId: r.employeeId, name: r.name, date })}
                            className={'h-7 w-full rounded font-medium disabled:cursor-default ' + codeCell(c.code)}
                            title={c.late ? 'Late' : undefined}
                          >
                            {c.code}
                            {c.late && <sup>•</sup>}
                          </button>
                        </td>
                      )
                    })}
                    <td className="px-2 text-center font-semibold text-emerald-700">{r.summary.present}</td>
                    <td className="px-2 text-center">{r.summary.halfDays}</td>
                    <td className="px-2 text-center text-red-700">{r.summary.absent}</td>
                    <td className="px-2 text-center">{r.summary.late}</td>
                    <td className="px-2 text-center text-sky-700">{r.summary.paidLeave}</td>
                    <td className="px-2 text-center text-red-700">{r.summary.unpaidLeave}</td>
                    <td className="px-2 text-center font-semibold">{r.summary.payableDays}</td>
                    <td className="px-2 text-center whitespace-nowrap">{hours(r.summary.workedMinutes)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="text-muted mt-3 text-xs">
            P present · HD half day · A absent · MP missed check-out · IN checked in now · H holiday · WO weekly off · CL/SL/EL… leave · LOP unpaid leave · ½ half-day leave · – not employed · • late.
            {canManage && !data.locked && ' Click a day to set its times.'}
          </p>
        </>
      )}

      {editing && (
        <EditDay
          edit={editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null)
            setVersion((v) => v + 1)
          }}
        />
      )}

      {confirmLock && data && (
        <Modal
          title={data.locked ? 'Unlock month' : 'Lock month'}
          onClose={() => setConfirmLock(false)}
          footer={
            <>
              <button className={secondaryButton} onClick={() => setConfirmLock(false)}>
                Cancel
              </button>
              <button className={primaryButton} onClick={toggleLock} disabled={busy !== null}>
                {busy === 'lock' && <Loader2 className="size-4 animate-spin" />}
                {data.locked ? 'Unlock' : 'Lock'}
              </button>
            </>
          }
        >
          <p className="text-sm">
            {data.locked
              ? `Unlocking ${MONTHS[ym.month - 1]} ${ym.year} lets punches be corrected again. Lock it again before payroll.`
              : `Locking ${MONTHS[ym.month - 1]} ${ym.year} freezes its attendance for payroll: no more corrections or edits until it is unlocked.`}
          </p>
        </Modal>
      )}
    </div>
  )
}

function todayIso() {
  const d = new Date()
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}
