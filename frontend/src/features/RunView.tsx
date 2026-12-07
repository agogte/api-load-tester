import { useCallback, useMemo, useState } from 'react'
import { motion } from 'motion/react'
import { AnimatedNumber, Button, StatusDot } from '../components/ui'
import { Icon } from '../components/Icon'
import { LineChart } from '../components/LineChart'
import { api } from '../lib/api'
import { useRunLive } from '../lib/live'
import { isActive, type ReportFormat, type RunDetails, type RunStatus } from '../lib/types'
import { fmtBytes, fmtDuration, fmtInt, fmtMs, fmtPercent, msUnit } from '../lib/format'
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

  return (
    <motion.div className="run" initial={{ opacity: 0, y: 8 }} animate={{ opacity: 1, y: 0 }} transition={smooth}>
      <header className="run-head">
        <Button variant="plain" size="sm" icon="chevronLeft" onClick={onBack} className="back">Editor</Button>
        <div className="run-title-row">
          <div className="run-title-block">
            <h1 className="run-title">{run.name}</h1>
            <p className="run-subtitle">
              <span className={`run-status tone-${status.tone}`}><StatusDot tone={status.tone} />{status.label}</span>
              <span className="mono run-target">{run.request.method} {run.request.url}</span>
            </p>
          </div>
          <div className="run-actions">
            {live ? (
              <Button variant="destructive" icon="stop" onClick={stop} busy={stopping} disabled={run.status === 'Stopping'}>Stop</Button>
            ) : (
              <>
                <Button variant="secondary" icon="rerun" onClick={() => onRerun(run)}>Edit &amp; rerun</Button>
                <ReportButtons runId={run.id} />
              </>
            )}
          </div>
        </div>
        {run.failureReason && <p className="run-failure"><Icon name="alert" size={16} /> {run.failureReason}</p>}
      </header>

      <section className="hero" aria-label="Throughput">
        <div className="hero-metric">
          <span className="hero-value num"><AnimatedNumber value={heroValue} format={fmtInt} /></span>
          <span className="hero-unit">{live ? 'requests / second now' : 'requests / second average'}</span>
        </div>
        <div className="hero-side">
          <div className="hero-progress" role="progressbar" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(progress * 100)} aria-label="Run progress">
            <motion.span className="hero-progress-fill" animate={{ scaleX: progress }} transition={exact} />
          </div>
          <p className="hero-progress-label num">
            {fmtDuration(Math.min(run.elapsedSeconds, run.load.durationSeconds))} of {fmtDuration(run.load.durationSeconds)}
            <span className="dim"> · target {fmtInt(run.load.ratePerSecond)} req/s</span>
          </p>
        </div>
      </section>

      <section className="metrics" aria-label="Latency and success">
        <Metric label="p50" value={s.latency.p50Ms} unit={msUnit(s.latency.p50Ms)} format={fmtMs} />
        <Metric label="p95" value={s.latency.p95Ms} unit={msUnit(s.latency.p95Ms)} format={fmtMs} />
        <Metric label="p99" value={s.latency.p99Ms} unit={msUnit(s.latency.p99Ms)} format={fmtMs} />
        <Metric
          label="Success"
          value={s.successRatePercent}
          unit="%"
          format={fmtPercent}
          tone={s.completed === 0 ? undefined : s.successRatePercent >= 99 ? 'positive' : s.successRatePercent >= 95 ? 'warning' : 'negative'}
        />
      </section>

      <dl className="facts">
        <Fact label="Sent" value={fmtInt(s.totalSent)} />
        <Fact label="Completed" value={fmtInt(s.completed)} />
        <Fact label="Failed" value={fmtInt(s.failed)} tone={s.failed > 0 ? 'negative' : undefined} />
        <Fact label="Dropped" value={fmtInt(s.dropped)} tone={s.dropped > 0 ? 'warning' : undefined} title="Requests skipped because the in-flight limit was reached: the tester, not the server, was the bottleneck." />
        <Fact label="In flight" value={fmtInt(last?.inFlight ?? 0)} />
        <Fact label="Received" value={fmtBytes(s.bytesReceived)} />
      </dl>

      {s.dropped > 0 && (
        <p className="callout tone-warning">
          <Icon name="alert" size={16} />
          <span>{fmtInt(s.dropped)} requests were dropped because {fmtInt(run.load.maxConcurrency)} were already in flight. Raise “Max in flight” or lower the rate to measure the server rather than the tester.</span>
        </p>
      )}

      <section className="card charts" aria-label="Charts">
        {snapshots.length === 0 ? (
          <p className="empty-note center">The first data point arrives after one second.</p>
        ) : (
          <>
            <LineChart
              title="Throughput"
              unit="req/s"
              xs={series.xs}
              live={live}
              format={v => fmtInt(v)}
              series={[
                { id: 'completed', label: 'Completed', color: 'var(--chart-1)', values: series.completed },
                // Drawn after "completed" so the dashed target stays visible when the run keeps pace.
                { id: 'target', label: 'Target', color: 'var(--label-2)', values: series.target, dashed: true },
                ...(s.failed > 0 ? [{ id: 'failed', label: 'Failed', color: 'var(--negative)', values: series.failed }] : []),
              ]}
            />
            <LineChart
              title="Latency"
              unit={msUnit}
              xs={series.xs}
              live={live}
              format={fmtMs}
              tickFormat={latencyTick}
              series={[
                { id: 'p50', label: 'p50', color: 'var(--chart-1)', values: series.p50 },
                { id: 'p95', label: 'p95', color: 'var(--chart-2)', values: series.p95 },
                { id: 'p99', label: 'p99', color: 'var(--chart-3)', values: series.p99 },
              ]}
            />
          </>
        )}
      </section>

      <div className="split">
        <section className="card" aria-labelledby="responses-heading">
          <h2 id="responses-heading" className="section-label">Responses</h2>
          {outcomeTotal === 0 ? (
            <p className="empty-note">No responses yet.</p>
          ) : (
            <>
              <div className="dist-bar" aria-hidden="true">
                {outcomes.map(o => (
                  <motion.span key={o.key} className={`dist-seg tone-${o.tone}`} animate={{ flexGrow: o.count }} transition={smooth} />
                ))}
              </div>
              <ul className="outcomes">
                {outcomes.map(o => (
                  <li key={o.key}>
                    <span className={`outcome-swatch tone-${o.tone}`} aria-hidden="true" />
                    <span className="outcome-label">{o.label}</span>
                    <span className="outcome-count num">{fmtInt(o.count)}</span>
                    <span className="outcome-share num">{fmtPercent((o.count / outcomeTotal) * 100)}%</span>
                  </li>
                ))}
              </ul>
            </>
          )}
        </section>

        <section className="card" aria-labelledby="latency-heading">
          <h2 id="latency-heading" className="section-label">Latency distribution</h2>
          <dl className="percentiles">
            {([
              ['Min', s.latency.minMs], ['Mean', s.latency.meanMs], ['p75', s.latency.p75Ms], ['p90', s.latency.p90Ms],
              ['p99.9', s.latency.p999Ms], ['Max', s.latency.maxMs],
            ] as const).map(([k, v]) => (
              <div key={k}><dt>{k}</dt><dd className="num">{fmtMs(v)}<span className="dim"> {msUnit(v)}</span></dd></div>
            ))}
          </dl>
        </section>
      </div>

      {s.errorSamples.length > 0 && (
        <section className="card" aria-labelledby="errors-heading">
          <h2 id="errors-heading" className="section-label">Errors</h2>
          <ul className="errors">
            {s.errorSamples.map(e => (
              <li key={e.kind + e.message}>
                <span className="error-kind">{errorLabel(e.kind, e.message)}</span>
                <span className="error-message mono">{e.message}</span>
                <span className="error-count num">{fmtInt(e.count)}</span>
              </li>
            ))}
          </ul>
        </section>
      )}
    </motion.div>
  )
}

function Metric({ label, value, unit, format, tone }: { label: string; value: number; unit: string; format: (n: number) => string; tone?: 'positive' | 'warning' | 'negative' }) {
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
    <div className="fact" title={title}>
      <dt>{label}</dt>
      <dd className={`num ${tone ? `tone-text-${tone}` : ''}`}>{value}</dd>
    </div>
  )
}

function ReportButtons({ runId }: { runId: string }) {
  const open = (format: ReportFormat) => {
    // A plain navigation lets the browser handle the download with the server's filename.
    const a = document.createElement('a')
    a.href = api.reportUrl(runId, format)
    a.rel = 'noopener'
    document.body.appendChild(a)
    a.click()
    a.remove()
  }
  return (
    <div className="report-group" role="group" aria-label="Download report">
      <Button variant="primary" icon="download" onClick={() => open('Html')}>Report</Button>
      <Button variant="plain" size="sm" onClick={() => open('Json')}>JSON</Button>
      <Button variant="plain" size="sm" onClick={() => open('Csv')}>CSV</Button>
    </div>
  )
}

const toneForCode = (c: number) => (c >= 500 ? 'negative' : c >= 400 ? 'warning' : c >= 300 ? 'neutral' : 'positive') as 'negative' | 'warning' | 'neutral' | 'positive'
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
