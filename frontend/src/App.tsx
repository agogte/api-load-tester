import { useCallback, useEffect, useState } from 'react'
import { AnimatePresence, motion } from 'motion/react'
import { Button, Toast } from './components/ui'
import { RequestCard } from './features/RequestCard'
import { LoadCard } from './features/LoadCard'
import { PreviewPanel } from './features/PreviewPanel'
import { RunView } from './features/RunView'
import { HistorySheet } from './features/HistorySheet'
import { BackendControl } from './features/BackendControl'
import { ApiError, api, getApiBase, type FieldErrors } from './lib/api'
import { cleanRows, unmask, useDraft } from './lib/draft'
import { useBackendHealth } from './lib/live'
import type { PreviewResponse, RequestSpec, RunDetails } from './lib/types'
import { expectedRequests, fmtDuration, fmtInt } from './lib/format'
import { smooth } from './lib/motion'

const RUN_PARAM = 'run'

function readRunFromUrl(): string | null {
  return new URLSearchParams(location.search).get(RUN_PARAM)
}

function writeRunToUrl(id: string | null) {
  const url = new URL(location.href)
  if (id) url.searchParams.set(RUN_PARAM, id)
  else url.searchParams.delete(RUN_PARAM)
  history.pushState(null, '', url)
}

/** Start stays in reach while scrolled, so bring whatever blocked it into view. */
function revealProblem() {
  setTimeout(() => document.querySelector('.has-error, .ack')?.scrollIntoView({
    block: 'center',
    behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth',
  }), 250) // after the tab holding the error has switched in
}

/** The request as the API expects it: no empty trailing rows. */
function toApiRequest(r: RequestSpec): RequestSpec {
  return {
    ...r,
    queryParams: cleanRows(r.queryParams),
    headers: cleanRows(r.headers),
    body: { ...r.body, formFields: cleanRows(r.body.formFields) },
  }
}

export default function App() {
  const [draft, setDraft] = useDraft()
  const [apiBase, setApiBaseState] = useState(getApiBase())
  const online = useBackendHealth(apiBase)

  const [runId, setRunId] = useState<string | null>(readRunFromUrl)
  const [historyOpen, setHistoryOpen] = useState(false)

  const [errors, setErrors] = useState<FieldErrors>({})
  const [preview, setPreview] = useState<PreviewResponse | null>(null)
  const [previewBusy, setPreviewBusy] = useState(false)
  const [starting, setStarting] = useState(false)
  const [needsAck, setNeedsAck] = useState(false)
  const [ack, setAck] = useState(false)
  const [toast, setToast] = useState<string | null>(null)
  const dismissToast = useCallback(() => setToast(null), [])

  const openRun = useCallback((id: string | null) => {
    setRunId(id)
    writeRunToUrl(id)
    window.scrollTo({ top: 0, behavior: 'smooth' })
  }, [])

  useEffect(() => {
    const onPop = () => setRunId(readRunFromUrl())
    window.addEventListener('popstate', onPop)
    return () => window.removeEventListener('popstate', onPop)
  }, [])

  // If a run is already active (e.g. started in another tab), show it on load.
  useEffect(() => {
    if (runId || !online) return
    api.activeRun().then(r => r && openRun(r.id)).catch(() => {})
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [online])


  /** Once a field is edited, its error goes away; the rest stay until the next submit. */
  const clearErrorsFor = <T extends object>(before: T, after: T, prefix: string) => {
    const changed = (Object.keys(after) as (keyof T)[]).filter(k => before[k] !== after[k]).map(k => `${prefix}.${String(k)}`)
    if (!changed.length) return
    setErrors(prev => {
      const next = Object.fromEntries(Object.entries(prev).filter(([key]) => !changed.some(c => key === c || key.startsWith(`${c}.`))))
      return Object.keys(next).length === Object.keys(prev).length ? prev : next
    })
  }

  const handleError = (e: unknown) => {
    revealProblem()
    if (e instanceof ApiError) {
      if (e.fieldErrors.acknowledgeExternalTarget) {
        setNeedsAck(true)
        const { acknowledgeExternalTarget: _, ...rest } = e.fieldErrors
        setErrors(rest)
        return
      }
      setErrors(e.fieldErrors)
      if (Object.keys(e.fieldErrors).length === 0 || e.status === 409) setToast(e.message)
    } else {
      setToast((e as Error).message)
    }
  }

  const sendPreview = async () => {
    setPreviewBusy(true)
    setErrors({})
    try {
      setPreview(await api.preview(toApiRequest(draft.request), draft.load, ack))
    } catch (e) {
      handleError(e)
    } finally {
      setPreviewBusy(false)
    }
  }

  const start = async () => {
    setStarting(true)
    setErrors({})
    try {
      const run = await api.startRun({
        name: draft.name.trim() || undefined,
        request: toApiRequest(draft.request),
        load: draft.load,
        acknowledgeExternalTarget: ack,
      })
      setPreview(null)
      openRun(run.id)
    } catch (e) {
      handleError(e)
    } finally {
      setStarting(false)
    }
  }

  const rerun = (run: RunDetails) => {
    // Prefer the local draft when it targets the same request: it still has the secrets.
    const same = draft.request.url === run.request.url && draft.request.method === run.request.method
    if (!same) {
      const { request, hadSecrets } = unmask(run.request)
      setDraft({ name: run.name, request, load: run.load })
      if (hadSecrets) setToast('Secrets aren’t kept with runs. Re-enter them before starting.')
    } else {
      setDraft(d => ({ ...d, load: run.load }))
    }
    openRun(null)
  }

  const startDisabled = online === false || (needsAck && !ack)
  const total = expectedRequests(draft.load.ratePerSecond, draft.load.durationSeconds, draft.load.rampUpSeconds)

  return (
    <div className="app">
      <header className="gnav">
        <div className="wrap gnav-inner">
          <button type="button" className="wordmark" onClick={() => openRun(null)} aria-label="Load Tester, back to editor">
            <svg width="20" height="20" viewBox="0 0 32 32" aria-hidden="true">
              <path d="M4 22.5c3.2 0 4-13 7.4-13s3.8 8.3 7 8.3 3.5-4.8 9.6-4.8" fill="none" stroke="currentColor" strokeWidth="2.8" strokeLinecap="round" strokeLinejoin="round" />
            </svg>
            <span>Load Tester</span>
          </button>
          <div className="gnav-actions">
            <BackendControl online={online} onChange={setApiBaseState} />
            <button type="button" className="gnav-link" onClick={() => setHistoryOpen(true)}>History</button>
          </div>
        </div>
      </header>

      <main className="content">
        <AnimatePresence mode="wait" initial={false}>
          {runId ? (
            <motion.div key={`run-${runId}`} exit={{ opacity: 0, transition: { duration: 0.12 } }}>
              <RunView runId={runId} onBack={() => openRun(null)} onRerun={rerun} onError={setToast} />
            </motion.div>
          ) : (
            <motion.div
              key="editor"
              initial={{ opacity: 0 }}
              animate={{ opacity: 1 }}
              exit={{ opacity: 0, transition: { duration: 0.12 } }}
              transition={smooth}
            >
              <div className="subnav">
                <div className="wrap subnav-inner">
                  <span className="subnav-title" aria-hidden="true">New load test</span>
                  <span className="subnav-note num">
                    {online === false ? 'Backend not reachable' : `${fmtInt(total)} requests over ${fmtDuration(draft.load.durationSeconds)}`}
                  </span>
                  <Button variant="primary" size="sm" onClick={start} busy={starting} disabled={startDisabled}>Start test</Button>
                </div>
              </div>

              <section className="tile">
                <div className="wrap">
                  <div className="head">
                    <h1 className="hero-title">New load test</h1>
                    <p className="lead">Describe a request, choose how hard to push, and watch it live.</p>
                  </div>

                  <RequestCard
                    request={draft.request}
                    onChange={request => {
                      // A new target needs a fresh external-host acknowledgement.
                      if (request.url !== draft.request.url) { setNeedsAck(false); setAck(false) }
                      clearErrorsFor(draft.request, request, 'request')
                      setDraft(d => ({ ...d, request }))
                    }}
                    errors={errors}
                    onPreview={sendPreview}
                    previewBusy={previewBusy}
                  />

                  <AnimatePresence initial={false}>
                    {preview && <PreviewPanel key="preview" preview={preview} onClose={() => setPreview(null)} />}
                  </AnimatePresence>
                </div>
              </section>

              <LoadCard
                load={draft.load}
                onChange={load => { clearErrorsFor(draft.load, load, 'load'); setDraft(d => ({ ...d, load })) }}
                name={draft.name}
                onNameChange={name => setDraft(d => ({ ...d, name }))}
                errors={errors}
                total={total}
                onStart={start}
                starting={starting}
                needsAck={needsAck}
                ack={ack}
                onAckChange={setAck}
                disabled={startDisabled}
              />
            </motion.div>
          )}
        </AnimatePresence>
      </main>

      <footer className="footer">
        <p className="wrap">Only load test systems you own or are authorized to test.</p>
      </footer>

      <HistorySheet open={historyOpen} onClose={() => setHistoryOpen(false)} onOpenRun={openRun} currentRunId={runId} />
      <Toast message={toast} onDismiss={dismissToast} />
    </div>
  )
}
