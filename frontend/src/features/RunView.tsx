import { useCallback, useMemo, useState } from 'react'
import { motion } from 'motion/react'
import { AnimatedNumber, Button, StatusDot } from '../components/ui'
import { Icon } from '../components/Icon'
import { LineChart } from '../components/LineChart'
import { api } from '../lib/api'
import { useRunLive } from '../lib/live'
import { isActive, type ReportFormat, type RunDetails, type RunStatus } from '../lib/types'
import { expectedRequests, fmtBytes, fmtDuration, fmtInt, fmtMs, fmtPercent, msUnit } from '../lib/format'
import { exact, smooth } from '../lib/motion'

const STATUS: Record<RunStatus, { label: string; tone: 'live' | 'warning' | 'positive' | 'neutral' | 'negative' }> = {
  Pending: { label: 'Starting', tone: 'live' },
  Running: { label: 'Running', tone: 'live' },
  Stopping: { label: 'Finishing', tone: 'warning' },
  Completed: { label: 'Completed', tone: 'positive' },
  Cancelled: { label: 'Stopped', tone: 'neutral' },
  Failed: { label: 'Failed', tone: 'negative' },
}

export function RunView({
  runId, onBack, onRerun, onError,
}: {
  runId: string
  onBack: () => void
  onRerun: (run: RunDetails) => void
  onError: (message: string) => void
}) {
  const { run, snapshots, error } = useRunLive(runId)
  const [stopping, setStopping] = useState(false)

  const stop = useCallback(async () => {
    setStopping(true)
    try { await api.stopRun(runId) } catch (e) { onError((e as Error).message) } finally { setStopping(false) }
  }, [runId, onError])

  const series = useMemo(() => {
    // The final snapshot can cover a partial second past the planned duration; plotting it
    // makes the last point dip or spike. Totals still include it.
    const duration = run?.load.durationSeconds ?? Infinity
    const full = snapshots.filter(s => s.second <= duration)
    const points = full.length > 1 ? full : snapshots
    const xs = points.map(s => s.second)
    return {
      xs,
      completed: points.map(s => s.completed),
      target: points.map(s => s.targetRps),
      failed: points.map(s => s.failed),
      p50: points.map(s => s.latency.p50Ms),
      p95: points.map(s => s.latency.p95Ms),
      p99: points.map(s => s.latency.p99Ms),
    }
  }, [snapshots, run?.load.durationSeconds])

  if (error) {
    return (
      <div className="empty-state">
        <p className="empty-title">This run is no longer available.</p>
        <p className="empty-body">{error}</p>
        <Button variant="primary" icon="chevronLeft" onClick={onBack}>Back to editor</Button>
      </div>
    )
  }
  if (!run) return <div className="run-loading" aria-busy="true" />

  const live = isActive(run.status)
  const s = run.summary
  const last = snapshots[snapshots.length - 1]
  const heroValue = live ? (last?.completed ?? 0) : s.achievedRps
  const progress = Math.min(1, run.elapsedSeconds / run.load.durationSeconds)
  const status = STATUS[run.status]

  const outcomes = [
    ...Object.entries(s.statusCodes).map(([code, count]) => ({ key: code, label: `HTTP ${code}`, count, tone: toneForCode(Number(code)) })),
    ...Object.entries(s.errors).map(([kind, count]) => ({ key: kind, label: splitWords(kind), count, tone: 'negative' as const })),
  ].sort((a, b) => b.count - a.count)
  const outcomeTotal = outcomes.reduce((n, o) => n + o.count, 0)

  const planned = expectedRequests(run.load.ratePerSecond, run.load.durationSeconds, run.load.rampUpSeconds)
  const withUnit = (ms: number) => `${fmtMs(ms)} ${msUnit(ms)}`.trim()

  return (
    <motion.div initial={{ opacity: 0 }} animate={{ opacity: 1 }} transition={smooth}>
      <div className="subnav">
        <div className="wrap subnav-inner">
          <Button variant="plain" size="sm" icon="chevronLeft" onClick={onBack} aria-label="Back to editor" className="subnav-back" />
          <h1 className="subnav-title" title={run.name}>{run.name}</h1>
          {live ? (
            <Button variant="destructive" size="sm" onClick={stop} busy={stopping} disabled={run.status === 'Stopping'}>Stop</Button>
          ) : (
            <>
              <div className="subnav-links"><RunLinks run={run} onRerun={onRerun} /></div>
              <Button variant="primary" size="sm" onClick={() => download(run.id, 'Html')}>Report</Button>
            </>
          )}
        </div>
      </div>

      <section className="tile" aria-label="Summary">
        <div className="wrap head">
          <p className="run-status-line">
            <span className={`run-status tone-${status.tone}`}><StatusDot tone={status.tone} />{status.label}</span>
            {' · '}{run.request.method} {run.request.url}
          </p>
          {run.failureReason && <p className="run-failure"><Icon name="alert" size={16} /> {run.failureReason}</p>}

          <p className="metric-hero num"><AnimatedNumber value={heroValue} format={fmtInt} /></p>
          <p className="lead">{live ? 'requests per second, right now' : 'requests per second, on average'}</p>

          {live && (
            <div className="run-progress">
              <div className="run-progress-track" role="progressbar" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(progress * 100)} aria-label="Run progress">
                <motion.span className="run-progress-fill" animate={{ scaleX: progress }} transition={exact} />
              </div>
            </div>
          )}
          <p className="run-timing num">
            {fmtDuration(Math.min(run.elapsedSeconds, run.load.durationSeconds))} of {fmtDuration(run.load.durationSeconds)} · target {fmtInt(run.load.ratePerSecond)} req/s
          </p>
          {!live && <div className="run-links"><RunLinks run={run} onRerun={onRerun} /></div>}

          <div className="metrics">
            <Metric label="p50" value={s.latency.p50Ms} unit={msUnit(s.latency.p50Ms)} format={fmtMs} />
            <Metric label="p95" value={s.latency.p95Ms} unit={msUnit(s.latency.p95Ms)} format={fmtMs} />
            <Metric label="p99" value={s.latency.p99Ms} unit={msUnit(s.latency.p99Ms)} format={fmtMs} />
            <Metric
              label="Success"
              value={s.successRatePercent}
              unit="%"
              format={fmtPercent}
              tone={s.completed === 0 || s.successRatePercent >= 99 ? undefined : s.successRatePercent >= 95 ? 'warning' : 'negative'}
            />
          </div>

          {s.dropped > 0 && (
            <p className="callout">
              <Icon name="alert" size={18} />
              <span>{fmtInt(s.dropped)} requests were dropped because {fmtInt(run.load.maxConcurrency)} were already in flight. Raise “Max in flight” or lower the rate to measure the server rather than the tester.</span>
            </p>
          )}
        </div>
      </section>

      <section className="tile tile-dark" aria-label="Charts">
        <div className="wrap charts">
          {snapshots.length === 0 ? (
            <p className="empty-note center">The first data point arrives after one second.</p>
          ) : (
            <>
              <LineChart
                title="Throughput"
                lead={`${fmtInt(s.totalSent)} of ${fmtInt(planned)} planned requests sent.`}
                unit="req/s"
                xs={series.xs}
                live={live}
                format={v => fmtInt(v)}
                series={[
                  { id: 'completed', label: 'Completed', color: 'var(--chart-main)', values: series.completed },
                  // Drawn after "completed" so the dashed target stays visible when the run keeps pace.
                  { id: 'target', label: 'Target', color: 'var(--chart-quiet)', values: series.target, dashed: true },
                  ...(s.failed > 0 ? [{ id: 'failed', label: 'Failed', color: 'var(--negative)', values: series.failed }] : []),
                ]}
              />
              <LineChart
                title="Latency"
                lead={s.completed > 0 ? `Half of requests finish within ${withUnit(s.latency.p50Ms)}. The slowest 1% take ${withUnit(s.latency.p99Ms)} or more.` : undefined}
                unit={msUnit}
                xs={series.xs}
                live={live}
                format={fmtMs}
                tickFormat={latencyTick}
                series={[
                  // Highest first: percentiles never cross, so labels that meet still stack correctly.
                  { id: 'p99', label: 'p99', color: 'var(--chart-main)', values: series.p99 },
                  { id: 'p95', label: 'p95', color: 'var(--chart-ink)', values: series.p95 },
                  { id: 'p50', label: 'p50', color: 'var(--chart-quiet)', values: series.p50 },
                ]}
              />
            </>
          )}
        </div>
      </section>

      <section className="tile tile-alt" aria-label="Breakdown">
        <div className="wrap results">
          <section className="card wide" aria-labelledby="responses-heading">
            <h2 id="responses-heading" className="card-title">Responses</h2>
            {outcomeTotal === 0 ? (
              <p className="empty-note">No responses yet.</p>
            ) : (
              <>
                <div className="dist-bar" aria-hidden="true">
                  {outcomes.map(o => (
                    <motion.span key={o.key} className={`dist-seg tone-${o.tone}`} animate={{ flexGrow: o.count }} transition={smooth} />
                  ))}
                </div>
                <ul className="lines">
                  {outcomes.map(o => (
                    <li key={o.key}>
                      <span className="line-label">{o.label}</span>
                      <span className={`line-value num ${toneText(o.tone)}`}>{fmtInt(o.count)}</span>
                      <span className="line-share num">{fmtPercent((o.count / outcomeTotal) * 100)}%</span>
                    </li>
                  ))}
                </ul>
              </>
            )}
          </section>

          {s.errorSamples.length > 0 && (
            <section className="card wide" aria-labelledby="errors-heading">
              <h2 id="errors-heading" className="card-title">Errors</h2>
              <ul className="lines errors">
                {s.errorSamples.map(e => (
                  <li key={e.kind + e.message}>
                    <span className="error-kind">{errorLabel(e.kind, e.message)}</span>
                    <span className="error-message mono">{e.message}</span>
                    <span className="line-value num">{fmtInt(e.count)}</span>
                  </li>
                ))}
              </ul>
            </section>
          )}

          <section className="card" aria-labelledby="totals-heading">
            <h2 id="totals-heading" className="card-title">Totals</h2>
            <dl className="lines">
              <Fact label="Sent" value={fmtInt(s.totalSent)} />
              <Fact label="Completed" value={fmtInt(s.completed)} />
              <Fact label="Failed" value={fmtInt(s.failed)} tone={s.failed > 0 ? 'negative' : undefined} />
              <Fact label="Dropped" value={fmtInt(s.dropped)} tone={s.dropped > 0 ? 'warning' : undefined} title="Requests skipped because the in-flight limit was reached: the tester, not the server, was the bottleneck." />
              <Fact label="In flight" value={fmtInt(last?.inFlight ?? 0)} />
              <Fact label="Received" value={fmtBytes(s.bytesReceived)} />
            </dl>
          </section>

          <section className="card" aria-labelledby="latency-heading">
            <h2 id="latency-heading" className="card-title">Latency distribution</h2>
            <dl className="lines">
              {([
                ['Min', s.latency.minMs], ['Mean', s.latency.meanMs], ['p75', s.latency.p75Ms], ['p90', s.latency.p90Ms],
                ['p99.9', s.latency.p999Ms], ['Max', s.latency.maxMs],
              ] as const).map(([k, v]) => (
                <Fact key={k} label={k} value={withUnit(v)} />
              ))}
            </dl>
          </section>
        </div>
      </section>
    </motion.div>
  )
}

function Metric({ label, value, unit, format, tone }: { label: string; value: number; unit: string; format: (n: number) => string; tone?: 'warning' | 'negative' }) {
  return (
    <div className="metric">
      <span className="metric-label">{label}</span>
      <span className={`metric-value num ${tone ? `tone-text-${tone}` : ''}`}>
        <AnimatedNumber value={value} format={format} />
        <span className="metric-unit">{unit}</span>
      </span>
    </div>
  )
}

function Fact({ label, value, tone, title }: { label: string; value: string; tone?: 'warning' | 'negative'; title?: string }) {
  return (
    <div title={title}>
      <dt className="line-label">{label}</dt>
      <dd className={`line-value num ${tone ? `tone-text-${tone}` : ''}`}>{value}</dd>
    </div>
  )
}

function download(runId: string, format: ReportFormat) {
  // A plain navigation lets the browser handle the download with the server's filename.
  const a = document.createElement('a')
  a.href = api.reportUrl(runId, format)
  a.rel = 'noopener'
  document.body.appendChild(a)
  a.click()
  a.remove()
}

/** Secondary actions: in the bar on wide screens, under the summary on narrow ones. */
function RunLinks({ run, onRerun }: { run: RunDetails; onRerun: (run: RunDetails) => void }) {
  return (
    <>
      <Button variant="plain" size="sm" onClick={() => onRerun(run)}>Edit &amp; rerun</Button>
      <Button variant="plain" size="sm" onClick={() => download(run.id, 'Json')} aria-label="Download JSON">JSON</Button>
      <Button variant="plain" size="sm" onClick={() => download(run.id, 'Csv')} aria-label="Download CSV">CSV</Button>
    </>
  )
}

const toneForCode = (c: number) => (c >= 500 ? 'negative' : c >= 400 ? 'warning' : c >= 300 ? 'neutral' : 'positive') as 'negative' | 'warning' | 'neutral' | 'positive'
const toneText = (t: string) => (t === 'warning' || t === 'negative' ? `tone-text-${t}` : '')
const splitWords = (s: string) => s.replace(/([a-z])([A-Z])/g, '$1 $2')

/** One unit for the whole latency axis: seconds once it reaches 1 s, otherwise milliseconds. */
function latencyTick(v: number, max: number): string {
  if (max >= 1000) return v === 0 ? '0' : `${+(v / 1000).toFixed(2)} s`
  return v === 0 ? '0' : `${Math.round(v)} ms`
}

/** HTTP status samples read better by what the status means than by the word "HTTP". */
function errorLabel(kind: string, message: string): string {
  if (kind !== 'HttpStatus') return splitWords(kind)
  const code = Number(/\b([1-5]\d\d)\b/.exec(message)?.[1])
  if (code === 429) return 'Rate limited'
  if (code === 401 || code === 403) return 'Unauthorized'
  if (code >= 500) return 'Server error'
  if (code >= 400) return 'Client error'
  return 'HTTP status'
}
