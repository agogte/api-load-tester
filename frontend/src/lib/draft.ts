import { useEffect, useState } from 'react'
import type { KeyValueItem, LoadProfile, RequestSpec } from './types'
import { defaultApiBase } from './api'

export type Draft = { name: string; request: RequestSpec; load: LoadProfile }

const KEY = 'loadtester.draft.v1'
const MASK = '••••••'

export const emptyRow = (): KeyValueItem => ({ key: '', value: '', enabled: true })

export const defaultDraft = (): Draft => ({
  name: '',
  request: {
    method: 'GET',
    // A safe first target: the API's own health check. The URL is resolved by the API, so in
    // Docker (same-origin build) "localhost" is the API container, which listens on 8080.
    url: defaultApiBase ? `${defaultApiBase}/health` : 'http://localhost:8080/health',
    pathParams: [],
    queryParams: [],
    headers: [],
    body: { type: 'None', content: '', contentType: 'text/plain', formFields: [] },
    auth: { type: 'None', apiKeyLocation: 'Header' },
  },
  load: {
    ratePerSecond: 50,
    durationSeconds: 10,
    rampUpSeconds: 0,
    maxConcurrency: 1000,
    timeoutSeconds: 30,
    httpVersion: 'Http11',
    maxConnectionsPerServer: 0,
    followRedirects: true,
    ignoreTlsErrors: false,
  },
})

function load(): Draft {
  try {
    const raw = localStorage.getItem(KEY)
    if (!raw) return defaultDraft()
    const saved = JSON.parse(raw) as Partial<Draft>
    const base = defaultDraft()
    return {
      name: saved.name ?? '',
      request: { ...base.request, ...saved.request, body: { ...base.request.body, ...saved.request?.body }, auth: { ...base.request.auth, ...saved.request?.auth } },
      load: { ...base.load, ...saved.load },
    }
  } catch {
    return defaultDraft()
  }
}

/**
 * The editor's state, persisted locally so a refresh doesn't lose work.
 * Secrets are stored too: this never leaves the browser except to your backend.
 */
export function useDraft() {
  const [draft, setDraft] = useState<Draft>(load)
  useEffect(() => {
    const t = setTimeout(() => localStorage.setItem(KEY, JSON.stringify(draft)), 250)
    return () => clearTimeout(t)
  }, [draft])
  return [draft, setDraft] as const
}

/** Strips empty trailing rows before sending to the API. */
export const cleanRows = (rows: KeyValueItem[]) => rows.filter(r => r.key.trim() !== '')

/** A run's request comes back with secrets masked. Clear them so they're re-entered, not sent as dots. */
export function unmask(req: RequestSpec): { request: RequestSpec; hadSecrets: boolean } {
  let hadSecrets = false
  const un = (v?: string) => {
    if (v === MASK) { hadSecrets = true; return '' }
    return v
  }
  const rows = (items: KeyValueItem[]) => items.map(i => ({ ...i, value: un(i.value) ?? '' }))
  const request: RequestSpec = {
    ...req,
    headers: rows(req.headers),
    queryParams: rows(req.queryParams),
    auth: {
      ...req.auth,
      apiKeyValue: un(req.auth.apiKeyValue),
      token: un(req.auth.token),
      password: un(req.auth.password),
      clientSecret: un(req.auth.clientSecret),
    },
  }
  return { request, hadSecrets }
}
