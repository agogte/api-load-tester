import { useEffect, useState } from 'react'
import { motion } from 'motion/react'
import { Sheet, StatusDot } from '../components/ui'
import { Icon } from '../components/Icon'
import { api } from '../lib/api'
import type { RunListItem, RunStatus } from '../lib/types'
import { fmtDuration, fmtInt, fmtMs, fmtPercent, fmtRelative } from '../lib/format'
import { snappy } from '../lib/motion'

const tone = (s: RunStatus) =>
  s === 'Completed' ? 'positive' : s === 'Failed' ? 'negative' : s === 'Cancelled' ? 'neutral' : s === 'Stopping' ? 'warning' : 'live'

const rateTone = (percent: number) => (percent >= 99 ? '' : percent >= 95 ? 'tone-text-warning' : 'tone-text-negative')

export function HistorySheet({ open, onClose, onOpenRun, currentRunId }: {
  open: boolean
  onClose: () => void
  onOpenRun: (id: string) => void
  currentRunId: string | null
}) {
  const [runs, setRuns] = useState<RunListItem[] | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    if (!open) return
    let cancelled = false
    api.listRuns()
      .then(r => { if (!cancelled) { setRuns(r); setError(null) } })
      .catch(e => !cancelled && setError(e.message))
    return () => { cancelled = true }
  }, [open])

  return (
    <Sheet open={open} onClose={onClose} title="History">
      {error ? (
        <p className="empty-note">{error}</p>
      ) : runs === null ? null : runs.length === 0 ? (
        <div className="sheet-empty">
          <p className="empty-title">No runs yet</p>
          <p className="empty-body">Runs appear here while the backend is running. Download a report to keep one.</p>
        </div>
      ) : (
        <ul className="history">
          {runs.map((r, i) => (
            <motion.li
              key={r.id}
              initial={{ opacity: 0, x: 12 }}
              animate={{ opacity: 1, x: 0 }}
              transition={{ ...snappy, delay: Math.min(i, 8) * 0.025 }}
            >
              <button
                type="button"
                className={`history-item ${r.id === currentRunId ? 'is-current' : ''}`}
                onClick={() => { onOpenRun(r.id); onClose() }}
              >
                <span className="history-main">
                  <span className="history-name"><StatusDot tone={tone(r.status)} /><span className="history-name-text">{r.name}</span><span className="sr-only">({r.status})</span></span>
                  <span className="history-target mono">{r.method} {shortUrl(r.url)}</span>
                  <span className="history-meta num">
                    {fmtRelative(r.startedAt)} · {fmtInt(r.ratePerSecond)} req/s · {fmtDuration(r.durationSeconds)}
                  </span>
                </span>
                <span className="history-stats num">
                  {r.p95Ms != null && <span><span className="dim">p95</span> {fmtMs(r.p95Ms)}</span>}
                  {r.successRatePercent != null && <span className={rateTone(r.successRatePercent)}><span className="dim">ok</span> {fmtPercent(r.successRatePercent)}%</span>}
                </span>
                <Icon name="chevronRight" size={16} className="history-chevron" />
              </button>
            </motion.li>
          ))}
        </ul>
      )}
    </Sheet>
  )
}

function shortUrl(url: string) {
  try {
    const u = new URL(url)
    // Show {{placeholders}} as typed, not percent-encoded.
    return `${u.host}${u.pathname === '/' ? '' : decodeURI(u.pathname)}`
  } catch {
    return url
  }
}
