interface BrandProps {
  /** light = on the blue gradient, dark = on white surfaces */
  tone?: 'light' | 'dark'
  compact?: boolean
}

export function Brand({ tone = 'dark', compact = false }: BrandProps) {
  const onGradient = tone === 'light'
  return (
    <div className="flex items-center gap-3">
      <div
        className={
          'grid size-11 shrink-0 place-items-center rounded-xl text-lg font-bold ' +
          (onGradient ? 'bg-white/15 text-white ring-1 ring-white/25' : 'bg-brand-gradient text-white')
        }
      >
        HR
      </div>
      {!compact && (
        <div className="leading-tight">
          <div className={'text-lg font-bold ' + (onGradient ? 'text-white' : 'text-ink')}>Aakam</div>
          <div className={'text-sm ' + (onGradient ? 'text-white/85' : 'text-muted')}>
            Human Resource Management System
          </div>
        </div>
      )}
    </div>
  )
}
