import type {
  LoadProfile, MetricsSnapshot, PreviewResponse, ReportFormat, RequestSpec, RunDetails, RunListItem,
} from './types'

const STORAGE_KEY = 'loadtester.apiBase'

/**
 * Where the API lives. An empty string means "same origin as this page" (the Docker
 * image proxies /api, /hubs and /health through nginx). Unset means a local dev backend.
 */
export const defaultApiBase = ((import.meta.env.VITE_API_URL as string | undefined) ?? 'http://localhost:5080').replace(/\/+$/, '')

/** Human-readable host of the API, e.g. "localhost:5080" or this page's host for same-origin. */
export function apiHost(): string {
  const base = getApiBase()
  if (!base) return location.host
  try { return new URL(base).host } catch { return base }
}

export function getApiBase(): string {
  return (localStorage.getItem(STORAGE_KEY) || defaultApiBase).replace(/\/+$/, '')
}

export function setApiBase(url: string) {
  const clean = url.trim().replace(/\/+$/, '')
  if (!clean || clean === defaultApiBase) localStorage.removeItem(STORAGE_KEY)
  else localStorage.setItem(STORAGE_KEY, clean)
}

/** Field-level errors from a ValidationProblemDetails, keyed like "request.url". */
export type FieldErrors = Record<string, string>

export class ApiError extends Error {
  status: number
  fieldErrors: FieldErrors
  constructor(status: number, message: string, fieldErrors: FieldErrors = {}) {
    super(message)
    this.status = status
    this.fieldErrors = fieldErrors
  }
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  let res: Response
  try {
    res = await fetch(`${getApiBase()}${path}`, {
      ...init,
      headers: { 'Content-Type': 'application/json', ...init?.headers },
    })
  } catch {
    throw new ApiError(0, `Can't reach the backend at ${getApiBase()}.`)
  }

  if (res.status === 204) return undefined as T
  if (res.ok) return res.json() as Promise<T>

  let message = `${res.status} ${res.statusText}`
  const fieldErrors: FieldErrors = {}
  try {
    const problem = await res.json()
    message = problem.detail || problem.title || message
    for (const [key, msgs] of Object.entries(problem.errors ?? {})) {
      // Model-binding errors come back as "$.load.rate" or "Load.Rate"; normalise to "load.rate".
      const norm = key.replace(/^\$\./, '').split('.').map(p => p.charAt(0).toLowerCase() + p.slice(1)).join('.')
      fieldErrors[norm] = (msgs as string[])[0]
    }
  } catch { /* non-JSON error body */ }
  throw new ApiError(res.status, message, fieldErrors)
}

export type StartRunInput = {
  name?: string
  request: RequestSpec
  load: LoadProfile
  acknowledgeExternalTarget: boolean
}

export const api = {
  health: async (): Promise<boolean> => {
    try {
      const res = await fetch(`${getApiBase()}/health`, { cache: 'no-store' })
      return res.ok
    } catch {
      return false
    }
  },

  preview: (req: RequestSpec, load: LoadProfile, acknowledgeExternalTarget: boolean) =>
    request<PreviewResponse>('/api/requests/preview', {
      method: 'POST',
      body: JSON.stringify({
        request: req,
        timeoutSeconds: load.timeoutSeconds,
        httpVersion: load.httpVersion,
        followRedirects: load.followRedirects,
        ignoreTlsErrors: load.ignoreTlsErrors,
        acknowledgeExternalTarget,
      }),
    }),

  startRun: (input: StartRunInput) =>
    request<RunDetails>('/api/runs', { method: 'POST', body: JSON.stringify(input) }),

  stopRun: (id: string) => request<RunDetails>(`/api/runs/${id}/stop`, { method: 'POST' }),
  getRun: (id: string) => request<RunDetails>(`/api/runs/${id}`),
  listRuns: () => request<RunListItem[]>('/api/runs'),
  activeRun: () => request<RunDetails | undefined>('/api/runs/active'),
  timeseries: (id: string, fromSecond = 1) =>
    request<MetricsSnapshot[]>(`/api/runs/${id}/timeseries?fromSecond=${fromSecond}`),

  reportUrl: (id: string, format: ReportFormat) => `${getApiBase()}/api/runs/${id}/report?format=${format}`,
}
