const int = new Intl.NumberFormat(undefined, { maximumFractionDigits: 0 })
const one = new Intl.NumberFormat(undefined, { maximumFractionDigits: 1 })
const two = new Intl.NumberFormat(undefined, { maximumFractionDigits: 2 })

export const fmtInt = (n: number) => int.format(Math.round(n))

/** Milliseconds with precision that suits the magnitude: 0.42, 8.3, 120. */
export function fmtMs(ms: number): string {
  if (!Number.isFinite(ms)) return '–'
  if (ms >= 1000) return `${two.format(ms / 1000)} s`
  if (ms >= 100) return int.format(ms)
  if (ms >= 10) return one.format(ms)
  return two.format(ms)
}

export const msUnit = (ms: number) => (ms >= 1000 ? '' : 'ms')

export function fmtPercent(p: number): string {
  if (p >= 99.95 && p < 100) return '99.9'
  return p === 100 || p === 0 ? int.format(p) : one.format(p)
}

export function fmtBytes(b: number): string {
  if (b < 1024) return `${int.format(b)} B`
  if (b < 1024 ** 2) return `${one.format(b / 1024)} KB`
  if (b < 1024 ** 3) return `${one.format(b / 1024 ** 2)} MB`
  return `${two.format(b / 1024 ** 3)} GB`
}

export function fmtDuration(seconds: number): string {
  const s = Math.max(0, Math.round(seconds))
  if (s < 60) return `${s}s`
  const m = Math.floor(s / 60)
  const r = s % 60
  return r ? `${m}m ${r}s` : `${m}m`
}

export function fmtRelative(iso: string): string {
  const diff = (Date.now() - new Date(iso).getTime()) / 1000
  if (diff < 45) return 'Just now'
  if (diff < 3600) return `${Math.round(diff / 60)} min ago`
  if (diff < 86400) return `${Math.round(diff / 3600)} h ago`
  return new Date(iso).toLocaleDateString(undefined, { month: 'short', day: 'numeric' })
}

/** Total requests the schedule will send (mirrors the backend's LoadSchedule). */
export function expectedRequests(rate: number, duration: number, rampUp: number): number {
  const r = Math.max(0, rate)
  const d = Math.max(0, duration)
  const ramp = Math.min(Math.max(0, rampUp), d)
  return Math.floor(r * ramp / 2 + r * (d - ramp) + 1e-9)
}
