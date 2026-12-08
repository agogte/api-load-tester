import { useMemo, useState } from 'react'
import { motion } from 'motion/react'
import { Button, Segmented, StatusDot } from '../components/ui'
import type { PreviewResponse } from '../lib/types'
import { fmtBytes, fmtMs } from '../lib/format'
import { smooth } from '../lib/motion'

const ERROR_TEXT: Record<string, string> = {
  Timeout: 'Timed out',
  ConnectionRefused: 'Connection refused',
  HostNotFound: 'Host not found',
  ConnectionError: 'Connection failed',
  TlsError: 'TLS handshake failed',
  Cancelled: 'Cancelled',
  AuthError: 'Auth failed',
  Unknown: 'Request failed',
}

export function PreviewPanel({ preview, onClose }: { preview: PreviewResponse; onClose: () => void }) {
  const [view, setView] = useState<'body' | 'headers'>('body')
  const code = preview.statusCode ?? 0
  const tone = preview.error ? 'negative' : code >= 500 ? 'negative' : code >= 400 ? 'warning' : 'positive'

  const body = useMemo(() => {
    if (!preview.body) return ''
    try { return JSON.stringify(JSON.parse(preview.body), null, 2) } catch { return preview.body }
  }, [preview.body])

  return (
    <motion.section
      className="card preview"
      aria-label="Response"
      initial={{ opacity: 0, y: -8, height: 0 }}
      animate={{ opacity: 1, y: 0, height: 'auto' }}
      exit={{ opacity: 0, y: -8, height: 0 }}
      transition={smooth}
    >
      <div className="preview-inner">
        <header className="preview-head">
          <div className="preview-status">
            <StatusDot tone={tone} />
            {preview.error ? (
              <span className="preview-code">{ERROR_TEXT[preview.error] ?? preview.error}</span>
            ) : (
              <span className="preview-code">
                <span className="num">{code}</span> {preview.reasonPhrase}
              </span>
            )}
          </div>
          <dl className="preview-meta">
            <div><dt>Time</dt><dd className="num">{fmtMs(preview.latencyMs)} ms</dd></div>
            <div><dt>Size</dt><dd className="num">{fmtBytes(preview.bytesReceived)}</dd></div>
          </dl>
          <Button variant="plain" size="sm" icon="close" aria-label="Close response" onClick={onClose} />
        </header>

        <p className="preview-url mono">{preview.url}</p>

        {preview.error ? (
          <p className="preview-error">{preview.errorMessage}</p>
        ) : (
          <>
            <Segmented<'body' | 'headers'>
              size="sm"
              label="Response view"
              value={view}
              onChange={setView}
              options={[{ value: 'body', label: 'Body' }, { value: 'headers', label: 'Headers', badge: Object.keys(preview.headers).length }]}
            />
            {view === 'body' ? (
              <pre className="code-block">{body || <span className="empty-note">Empty body</span>}{preview.bodyTruncated && '\n…truncated at 64 KB'}</pre>
            ) : (
              <dl className="header-list">
                {Object.entries(preview.headers).map(([k, v]) => (
                  <div key={k}><dt className="mono">{k}</dt><dd className="mono">{v}</dd></div>
                ))}
              </dl>
            )}
          </>
        )}
      </div>
    </motion.section>
  )
}
