import { useState } from 'react'
import { Link } from 'react-router-dom'
import { ArrowLeft, CheckCircle2, Download, FileCheck2, Loader2, Upload, XCircle } from 'lucide-react'
import { employeesApi, type ImportResult } from '../../lib/api'
import { ErrorBanner } from '../../components/ui'
import { primaryButton, secondaryButton } from '../../components/styles'

function Step({ n, title, children }: { n: number; title: string; children: React.ReactNode }) {
  return (
    <section className="border-line flex gap-4 rounded-xl border bg-white p-5">
      <div className="bg-brand-50 text-brand-700 flex size-8 shrink-0 items-center justify-center rounded-full text-sm font-bold">{n}</div>
      <div className="min-w-0 flex-1">
        <h3 className="font-semibold">{title}</h3>
        <div className="mt-2">{children}</div>
      </div>
    </section>
  )
}

/** Excel import: download the template, fill it in, check it, then import. Nothing is saved until every row is valid. */
export function ImportPage() {
  const [file, setFile] = useState<File | null>(null)
  const [result, setResult] = useState<ImportResult | null>(null)
  const [busy, setBusy] = useState<'template' | 'check' | 'import' | null>(null)
  const [error, setError] = useState<string | null>(null)

  async function template() {
    setBusy('template')
    setError(null)
    try {
      const blob = await employeesApi.importTemplate()
      const url = URL.createObjectURL(blob)
      const a = document.createElement('a')
      a.href = url
      a.download = 'employee-import-template.xlsx'
      a.click()
      setTimeout(() => URL.revokeObjectURL(url), 10_000)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not download the template.')
    } finally {
      setBusy(null)
    }
  }

  async function run(dryRun: boolean) {
    if (!file) return
    setBusy(dryRun ? 'check' : 'import')
    setError(null)
    try {
      setResult(await employeesApi.importFile(file, dryRun))
    } catch (err) {
      setResult(null)
      setError(err instanceof Error ? err.message : 'The file could not be checked.')
    } finally {
      setBusy(null)
    }
  }

  const allValid = result && result.valid === result.total

  return (
    <div className="mx-auto max-w-5xl space-y-5 p-4 lg:p-8">
      <div className="flex items-center gap-3">
        <Link to="/employees" className={secondaryButton + ' p-2'} aria-label="Back">
          <ArrowLeft className="size-4" />
        </Link>
        <h2 className="text-2xl font-bold">Import employees from Excel</h2>
      </div>

      <ErrorBanner message={error} />

      {result?.imported ? (
        <section className="rounded-xl border border-emerald-200 bg-emerald-50 p-6 text-center">
          <CheckCircle2 className="mx-auto size-10 text-emerald-600" />
          <h3 className="mt-2 text-lg font-semibold text-emerald-800">{result.total} employees imported</h3>
          <p className="mt-1 text-sm text-emerald-800">Next, open each one and use “Create sign-in” so they can see their profile.</p>
          <Link to="/employees" className={primaryButton + ' mt-4'}>
            Go to employees
          </Link>
        </section>
      ) : (
        <>
          <Step n={1} title="Download the template">
            <p className="text-muted mb-3 text-sm">
              One row per employee. Only First name and Date of joining are required. The second sheet lists your departments and designations
              exactly as the import expects them.
            </p>
            <button className={secondaryButton} onClick={template} disabled={busy !== null}>
              {busy === 'template' ? <Loader2 className="size-4 animate-spin" /> : <Download className="size-4" />}
              Download template (.xlsx)
            </button>
          </Step>

          <Step n={2} title="Choose the filled-in file and check it">
            <input
              type="file"
              accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
              className="file:bg-brand-50 file:text-brand-700 block w-full text-sm file:mr-3 file:rounded-lg file:border-0 file:px-3 file:py-2 file:font-medium"
              onChange={(e) => {
                setFile(e.target.files?.[0] ?? null)
                setResult(null)
              }}
            />
            <button className={primaryButton + ' mt-3'} onClick={() => run(true)} disabled={!file || busy !== null}>
              {busy === 'check' ? <Loader2 className="size-4 animate-spin" /> : <FileCheck2 className="size-4" />}
              Check file
            </button>
          </Step>

          {result && (
            <Step n={3} title={allValid ? `All ${result.total} rows are ready` : `${result.total - result.valid} of ${result.total} rows need fixing`}>
              {!allValid && (
                <p className="text-muted mb-3 text-sm">Fix these rows in Excel, save, then choose the file again and check it. Nothing has been imported.</p>
              )}
              <div className="border-line max-h-[50vh] overflow-auto rounded-lg border">
                <table className="w-full text-sm">
                  <thead className="text-muted sticky top-0 bg-slate-50 text-left text-xs tracking-wide uppercase">
                    <tr>
                      <th className="px-3 py-2 font-semibold">Row</th>
                      <th className="px-3 py-2 font-semibold">Employee</th>
                      <th className="px-3 py-2 font-semibold">Result</th>
                    </tr>
                  </thead>
                  <tbody className="divide-line divide-y">
                    {result.rows.map((r) => (
                      <tr key={r.row} className={r.errors.length ? 'bg-red-50/50' : ''}>
                        <td className="text-muted px-3 py-2 align-top">{r.row}</td>
                        <td className="px-3 py-2 align-top">
                          <div className="font-medium">{r.name ?? '—'}</div>
                          <div className="text-muted text-xs">{r.employeeCode ?? 'code assigned on import'}</div>
                        </td>
                        <td className="px-3 py-2 align-top">
                          {r.errors.length === 0 ? (
                            <span className="inline-flex items-center gap-1 text-emerald-700">
                              <CheckCircle2 className="size-4" /> Ready
                            </span>
                          ) : (
                            <ul className="space-y-1 text-red-700">
                              {r.errors.map((e) => (
                                <li key={e} className="flex gap-1.5">
                                  <XCircle className="mt-0.5 size-4 shrink-0" /> {e}
                                </li>
                              ))}
                            </ul>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {allValid && (
                <button className={primaryButton + ' mt-4'} onClick={() => run(false)} disabled={busy !== null}>
                  {busy === 'import' ? <Loader2 className="size-4 animate-spin" /> : <Upload className="size-4" />}
                  Import {result.total} employees
                </button>
              )}
            </Step>
          )}
        </>
      )}
    </div>
  )
}
