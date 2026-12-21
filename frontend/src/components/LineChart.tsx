import { useLayoutEffect, useMemo, useRef, useState } from 'react'
import { AnimatePresence, motion } from 'motion/react'
import { snappy } from '../lib/motion'

export type Series = {
  id: string
  label: string
  color: string
  values: number[]
  dashed?: boolean
}

type Props = {
  title: string
  /** One sentence under the title. */
  lead?: string
  xs: number[]                 // seconds
  series: Series[]
  format: (v: number) => string
  /** Axis labels; receives the axis maximum so every tick can share one unit. Defaults to `format`. */
  tickFormat?: (v: number, max: number) => string
  unit?: string | ((v: number) => string)
  live?: boolean
}

const PAD = { top: 12, right: 88, bottom: 30, left: 52 }
const LABEL_GAP = 18

/** Rounds the axis maximum up to a clean value (1, 1.5, 2, 2.5, 3, 4, 5, 6, 8 × 10ⁿ) without wasting headroom. */
function niceMax(v: number): number {
  if (v <= 0) return 1
  const mag = 10 ** Math.floor(Math.log10(v))
  const n = v / mag
  const step = [1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10].find(x => n <= x) ?? 10
  return step * mag
}

/** Monotone cubic (Fritsch–Carlson): smooth, and never overshoots the data. */
function monotonePath(pts: [number, number][]): string {
  const n = pts.length
  if (n === 0) return ''
  if (n === 1) return `M${pts[0][0]},${pts[0][1]}`
  const dx: number[] = [], m: number[] = [], t: number[] = []
  for (let i = 0; i < n - 1; i++) {
    dx.push(pts[i + 1][0] - pts[i][0])
    m.push((pts[i + 1][1] - pts[i][1]) / (dx[i] || 1))
  }
  t[0] = m[0]
  t[n - 1] = m[n - 2]
  for (let i = 1; i < n - 1; i++) t[i] = m[i - 1] * m[i] <= 0 ? 0 : (m[i - 1] + m[i]) / 2
  for (let i = 0; i < n - 1; i++) {
    if (m[i] === 0) { t[i] = 0; t[i + 1] = 0; continue }
    const a = t[i] / m[i], b = t[i + 1] / m[i], s = a * a + b * b
    if (s > 9) { const k = 3 / Math.sqrt(s); t[i] = k * a * m[i]; t[i + 1] = k * b * m[i] }
  }
  let d = `M${pts[0][0]},${pts[0][1]}`
  for (let i = 0; i < n - 1; i++) {
    const h = dx[i] / 3
    d += `C${pts[i][0] + h},${pts[i][1] + h * t[i]} ${pts[i + 1][0] - h},${pts[i + 1][1] - h * t[i + 1]} ${pts[i + 1][0]},${pts[i + 1][1]}`
  }
  return d
}

export function LineChart({ title, lead, xs, series, format, tickFormat, unit, live }: Props) {
  const wrap = useRef<HTMLDivElement>(null)
  const [width, setWidth] = useState(640)
  const [hover, setHover] = useState<number | null>(null)

  useLayoutEffect(() => {
    if (!wrap.current) return
    const ro = new ResizeObserver(([e]) => setWidth(e.contentRect.width))
    ro.observe(wrap.current)
    return () => ro.disconnect()
  }, [])

  const { maxY, xMin, xMax } = useMemo(() => {
    const all = series.flatMap(s => s.values).filter(Number.isFinite)
    return {
      maxY: niceMax(Math.max(0, ...all) * 1.08),
      xMin: xs.length ? xs[0] : 0,
      xMax: xs.length > 1 ? xs[xs.length - 1] : (xs[0] ?? 0) + 1,
    }
  }, [series, xs])

  const height = width < 560 ? 240 : 280
  const innerW = Math.max(1, width - PAD.left - PAD.right)
  const innerH = height - PAD.top - PAD.bottom
  const X = (x: number) => PAD.left + ((x - xMin) / Math.max(1, xMax - xMin)) * innerW
  const Y = (y: number) => PAD.top + innerH * (1 - y / maxY)

  const ticks = [0, 0.5, 1].map(f => f * maxY)
  const xTickStep = Math.max(1, Math.ceil((xMax - xMin) / Math.max(2, Math.floor(innerW / 52))))
  const xTicks = xs.filter(x => (x - xMin) % xTickStep === 0)

  const onMove = (e: React.PointerEvent) => {
    if (!xs.length) return
    const rect = e.currentTarget.getBoundingClientRect()
    const px = e.clientX - rect.left
    const x = xMin + ((px - PAD.left) / innerW) * (xMax - xMin)
    let best = 0
    for (let i = 1; i < xs.length; i++) if (Math.abs(xs[i] - x) < Math.abs(xs[best] - x)) best = i
    setHover(best)
  }

  const hx = hover !== null ? X(xs[hover]) : 0
  const tooltipLeft = Math.min(Math.max(hx, 84), width - 84)

  // Name each line at its right end instead of in a legend, nudged apart where lines meet.
  const labels = series
    .map(s => ({ id: s.id, label: s.label, color: s.color, y: Y(s.values[s.values.length - 1] ?? 0) }))
    .sort((a, b) => (Math.abs(a.y - b.y) < LABEL_GAP ? 0 : a.y - b.y)) // near-ties keep series order, so live labels don't swap
  for (let i = 1; i < labels.length; i++) labels[i].y = Math.max(labels[i].y, labels[i - 1].y + LABEL_GAP)
  const overflow = labels.length ? Math.max(0, labels[labels.length - 1].y - (PAD.top + innerH)) : 0
  if (overflow) {
    labels[labels.length - 1].y -= overflow
    for (let i = labels.length - 2; i >= 0; i--) labels[i].y = Math.min(labels[i].y, labels[i + 1].y - LABEL_GAP)
  }

  return (
    <figure className="chart">
      <figcaption className="head">
        <h2 className="display">{title}</h2>
        {lead && <p className="lead num">{lead}</p>}
      </figcaption>

      <div ref={wrap} className="chart-plot" style={{ height }}>
        <svg
          width={width}
          height={height}
          role="img"
          aria-label={`${title} chart`}
          onPointerMove={onMove}
          onPointerLeave={() => setHover(null)}
        >
          {ticks.map(t => (
            <g key={t}>
              <line x1={PAD.left} x2={width - PAD.right} y1={Y(t)} y2={Y(t)} className="chart-grid" />
              <text x={PAD.left - 10} y={Y(t)} dy="0.32em" textAnchor="end" className="chart-tick">{tickFormat ? tickFormat(t, maxY) : format(t)}</text>
            </g>
          ))}
          {xTicks.map(x => (
            <text key={x} x={X(x)} y={height - 8} textAnchor="middle" className="chart-tick">{x}s</text>
          ))}

          {series.map(s => {
            const pts = s.values.map((v, i) => [X(xs[i]), Y(Number.isFinite(v) ? v : 0)] as [number, number])
            return (
              <path
                key={s.id}
                d={monotonePath(pts)}
                fill="none"
                stroke={s.color}
                strokeWidth={s.dashed ? 1.5 : 2.5}
                strokeDasharray={s.dashed ? '4 4' : undefined}
                strokeLinecap="round"
                strokeLinejoin="round"
              />
            )
          })}

          {labels.map(l => (
            <text key={l.id} x={width - PAD.right + 12} y={l.y} dy="0.32em" fill={l.color} className="chart-label">{l.label}</text>
          ))}

          {live && xs.length > 0 && series.filter(s => !s.dashed).slice(0, 1).map(s => (
            <circle key="live" className="chart-live-dot" cx={X(xs[xs.length - 1])} cy={Y(s.values[s.values.length - 1] ?? 0)} r={3.5} fill={s.color} />
          ))}

          {hover !== null && (
            <g>
              <line x1={hx} x2={hx} y1={PAD.top} y2={PAD.top + innerH} className="chart-crosshair" />
              {series.map(s => (
                <circle key={s.id} cx={hx} cy={Y(s.values[hover] ?? 0)} r={3.5} fill="var(--canvas)" stroke={s.color} strokeWidth={2} />
              ))}
            </g>
          )}
        </svg>

        <AnimatePresence>
          {hover !== null && (
            <motion.div
              className="chart-tooltip"
              initial={{ opacity: 0, y: 4 }}
              animate={{ opacity: 1, y: 0, left: tooltipLeft }}
              exit={{ opacity: 0, transition: { duration: 0.1 } }}
              transition={snappy}
            >
              <div className="tooltip-x">Second {xs[hover]}</div>
              {series.map(s => (
                <div key={s.id} className="tooltip-row">
                  <span className="tooltip-swatch" style={{ background: s.color }} />
                  <span className="tooltip-label">{s.label}</span>
                  <span className="tooltip-value">{format(s.values[hover] ?? 0)}{unitFor(unit, s.values[hover] ?? 0)}</span>
                </div>
              ))}
            </motion.div>
          )}
        </AnimatePresence>
      </div>
    </figure>
  )
}

function unitFor(unit: Props['unit'], v: number): string {
  const u = typeof unit === 'function' ? unit(v) : unit
  return u ? ` ${u}` : ''
}
