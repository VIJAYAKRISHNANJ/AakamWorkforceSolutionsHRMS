import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Download, Eye, FileText, Image as ImageIcon, Loader2, Trash2, Upload } from 'lucide-react'
import { employeesApi, type EmployeeDocument } from '../../lib/api'
import { EmptyState, ErrorBanner, Modal } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { formatDateTime, formatFileSize } from '../../lib/format'

const MAX_BYTES = 5 * 1024 * 1024
const ACCEPT = 'application/pdf,image/jpeg,image/png,image/webp'

/** Saves a Blob under a file name (works on phones too). */
function saveBlob(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = name
  a.click()
  setTimeout(() => URL.revokeObjectURL(url), 10_000)
}

function UploadForm(props: { employeeId: string; categories: string[]; onClose: () => void; onUploaded: () => void }) {
  const [file, setFile] = useState<File | null>(null)
  const [category, setCategory] = useState(props.categories[0] ?? '')
  const [note, setNote] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(e: FormEvent) {
    e.preventDefault()
    if (!file) return setError('Choose a file.')
    if (file.size > MAX_BYTES) return setError('The file must be 5 MB or smaller.')
    setBusy(true)
    setError(null)
    try {
      await employeesApi.uploadDocument(props.employeeId, file, category, note)
      props.onUploaded()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Upload failed.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title="Upload document"
      onClose={props.onClose}
      footer={
        <>
          <button className={secondaryButton} onClick={props.onClose} type="button">
            Cancel
          </button>
          <button className={primaryButton} form="doc-form" disabled={busy || !file}>
            {busy && <Loader2 className="size-4 animate-spin" />}
            Upload
          </button>
        </>
      }
    >
      <ErrorBanner message={error} />
      <form id="doc-form" onSubmit={submit} className="space-y-4">
        <div>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="doc-file">
            File
          </label>
          <input
            id="doc-file"
            type="file"
            accept={ACCEPT}
            className="file:bg-brand-50 file:text-brand-700 block w-full text-sm file:mr-3 file:rounded-lg file:border-0 file:px-3 file:py-2 file:font-medium"
            onChange={(e) => setFile(e.target.files?.[0] ?? null)}
          />
          <p className="text-muted mt-1 text-xs">PDF, JPEG, PNG or WebP, up to 5 MB. On a phone you can take a photo.</p>
        </div>
        <div>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="doc-cat">
            Category
          </label>
          <select id="doc-cat" className={inputClass} value={category} onChange={(e) => setCategory(e.target.value)}>
            {props.categories.map((c) => (
              <option key={c}>{c}</option>
            ))}
          </select>
        </div>
        <div>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="doc-note">
            Note <span className="text-muted font-normal">(optional)</span>
          </label>
          <input id="doc-note" className={inputClass} value={note} onChange={(e) => setNote(e.target.value)} maxLength={300} placeholder="e.g. PAN card, front side" />
        </div>
      </form>
    </Modal>
  )
}

function Preview(props: { doc: EmployeeDocument; onClose: () => void }) {
  const { doc } = props
  const [url, setUrl] = useState<string | null>(null)
  const [blob, setBlob] = useState<Blob | null>(null)
  const [error, setError] = useState<string | null>(null)
  const urlRef = useRef<string | null>(null)

  useEffect(() => {
    let live = true
    employeesApi
      .documentFile(doc.id)
      .then((b) => {
        if (!live) return
        urlRef.current = URL.createObjectURL(b)
        setBlob(b)
        setUrl(urlRef.current)
      })
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not open the file.'))
    return () => {
      live = false
      if (urlRef.current) URL.revokeObjectURL(urlRef.current)
    }
  }, [doc.id])

  return (
    <Modal
      title={doc.fileName}
      onClose={props.onClose}
      wide
      footer={
        <>
          {url && doc.contentType === 'application/pdf' && (
            <a className={secondaryButton} href={url} target="_blank" rel="noreferrer">
              Open in new tab
            </a>
          )}
          <button className={primaryButton} onClick={() => blob && saveBlob(blob, doc.fileName)} disabled={!blob}>
            <Download className="size-4" /> Download
          </button>
        </>
      }
    >
      <ErrorBanner message={error} />
      {!url && !error && (
        <div className="text-muted flex items-center gap-2 p-6 text-sm">
          <Loader2 className="size-4 animate-spin" /> Opening…
        </div>
      )}
      {url &&
        (doc.contentType.startsWith('image/') ? (
          <img src={url} alt={doc.fileName} className="mx-auto max-h-[65vh] rounded-lg object-contain" />
        ) : (
          <iframe src={url} title={doc.fileName} className="border-line h-[65vh] w-full rounded-lg border" />
        ))}
    </Modal>
  )
}

/** Documents on an employee's record. HR can delete; the employee and HR can upload. */
export function DocumentsPanel(props: { employeeId: string; canUpload: boolean; canDelete: boolean }) {
  const { employeeId } = props
  const [docs, setDocs] = useState<EmployeeDocument[] | null>(null)
  const [categories, setCategories] = useState<string[]>([])
  const [uploading, setUploading] = useState(false)
  const [previewing, setPreviewing] = useState<EmployeeDocument | null>(null)
  const [deleting, setDeleting] = useState<EmployeeDocument | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [version, setVersion] = useState(0)

  useEffect(() => {
    let live = true
    employeesApi
      .documents(employeeId)
      .then((d) => live && (setDocs(d), setError(null)))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load documents.'))
    return () => {
      live = false
    }
  }, [employeeId, version])

  useEffect(() => {
    employeesApi
      .documentCategories()
      .then(setCategories)
      .catch(() => setCategories(['Other']))
  }, [])

  async function remove(d: EmployeeDocument) {
    setBusy(true)
    try {
      await employeesApi.deleteDocument(d.id)
      setDeleting(null)
      setVersion((v) => v + 1)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not delete.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="border-line rounded-xl border bg-white p-5">
      <div className="mb-4 flex items-center justify-between gap-3">
        <h3 className="font-semibold">Documents</h3>
        {props.canUpload && (
          <button className={secondaryButton} onClick={() => setUploading(true)} disabled={categories.length === 0}>
            <Upload className="size-4" /> Upload
          </button>
        )}
      </div>
      <ErrorBanner message={error} />
      {!docs ? (
        <div className="text-muted flex items-center gap-2 text-sm">
          <Loader2 className="size-4 animate-spin" /> Loading documents…
        </div>
      ) : docs.length === 0 ? (
        <EmptyState>No documents yet.</EmptyState>
      ) : (
        <ul className="divide-line divide-y">
          {docs.map((d) => (
            <li key={d.id} className="flex items-center gap-3 py-3">
              <div className="bg-brand-50 text-brand-600 flex size-10 shrink-0 items-center justify-center rounded-lg">
                {d.contentType.startsWith('image/') ? <ImageIcon className="size-5" /> : <FileText className="size-5" />}
              </div>
              <div className="min-w-0 flex-1">
                <div className="truncate text-sm font-medium">{d.fileName}</div>
                <div className="text-muted text-xs">
                  {d.category} · {formatFileSize(d.sizeBytes)} · {formatDateTime(d.uploadedAtUtc)}
                  {d.uploadedByName && ` · by ${d.uploadedByName}`}
                </div>
                {d.note && <div className="text-muted text-xs italic">{d.note}</div>}
              </div>
              <button className={secondaryButton + ' px-2.5 py-1.5'} onClick={() => setPreviewing(d)} aria-label={`View ${d.fileName}`}>
                <Eye className="size-4" />
              </button>
              {props.canDelete && (
                <button className={secondaryButton + ' px-2.5 py-1.5'} onClick={() => setDeleting(d)} aria-label={`Delete ${d.fileName}`}>
                  <Trash2 className="size-4" />
                </button>
              )}
            </li>
          ))}
        </ul>
      )}

      {uploading && (
        <UploadForm
          employeeId={employeeId}
          categories={categories}
          onClose={() => setUploading(false)}
          onUploaded={() => {
            setUploading(false)
            setVersion((v) => v + 1)
          }}
        />
      )}
      {previewing && <Preview doc={previewing} onClose={() => setPreviewing(null)} />}
      {deleting && (
        <Modal
          title="Delete document"
          onClose={() => setDeleting(null)}
          footer={
            <>
              <button className={secondaryButton} onClick={() => setDeleting(null)}>
                Cancel
              </button>
              <button className={primaryButton} onClick={() => remove(deleting)} disabled={busy}>
                {busy && <Loader2 className="size-4 animate-spin" />}
                Delete
              </button>
            </>
          }
        >
          <p className="text-sm">
            Delete <strong>{deleting.fileName}</strong>? This cannot be undone.
          </p>
        </Modal>
      )}
    </section>
  )
}
