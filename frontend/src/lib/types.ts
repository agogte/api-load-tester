// Mirrors the backend contracts (camelCase JSON, enums as strings).

export type KeyValueItem = { key: string; value: string; enabled: boolean }

export type BodyType = 'None' | 'Json' | 'FormUrlEncoded' | 'Raw'
export type BodySpec = { type: BodyType; content?: string; contentType?: string; formFields: KeyValueItem[] }

export type AuthType = 'None' | 'ApiKey' | 'Bearer' | 'Basic' | 'OAuth2ClientCredentials'
export type AuthSpec = {
  type: AuthType
  apiKeyName?: string
  apiKeyValue?: string
  apiKeyLocation?: 'Header' | 'Query'
  token?: string
  username?: string
  password?: string
  tokenUrl?: string
  clientId?: string
  clientSecret?: string
  scope?: string
}

export type HttpMethod = 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE' | 'HEAD' | 'OPTIONS'

export type RequestSpec = {
  method: HttpMethod
  url: string
  pathParams: KeyValueItem[]
  queryParams: KeyValueItem[]
  headers: KeyValueItem[]
  body: BodySpec
  auth: AuthSpec
}

export type LoadProfile = {
  ratePerSecond: number
  durationSeconds: number
  rampUpSeconds: number
  maxConcurrency: number
  timeoutSeconds: number
  httpVersion: 'Http11' | 'Http2'
  maxConnectionsPerServer: number
  followRedirects: boolean
  ignoreTlsErrors: boolean
}

export type RunStatus = 'Pending' | 'Running' | 'Stopping' | 'Completed' | 'Cancelled' | 'Failed'

export type LatencyStats = {
  minMs: number; meanMs: number; p50Ms: number; p75Ms: number; p90Ms: number
  p95Ms: number; p99Ms: number; p999Ms: number; maxMs: number
}

export type MetricsSnapshot = {
  second: number
  timestamp: string
  targetRps: number
  sent: number
  completed: number
  succeeded: number
  failed: number
  dropped: number
  inFlight: number
  bytesReceived: number
  latency: LatencyStats
  statusCodes: Record<string, number>
  errors: Record<string, number>
}

export type ErrorSample = { kind: string; message: string; count: number }

export type RunSummary = {
  durationSeconds: number
  totalSent: number
  completed: number
  succeeded: number
  failed: number
  dropped: number
  achievedRps: number
  successRatePercent: number
  bytesReceived: number
  latency: LatencyStats
  statusCodes: Record<string, number>
  errors: Record<string, number>
  errorSamples: ErrorSample[]
}

export type RunDetails = {
  id: string
  name: string
  status: RunStatus
  failureReason?: string | null
  startedAt: string
  endedAt?: string | null
  elapsedSeconds: number
  request: RequestSpec
  load: LoadProfile
  summary: RunSummary
  latestSnapshot?: MetricsSnapshot | null
}

export type RunListItem = {
  id: string
  name: string
  status: RunStatus
  method: string
  url: string
  ratePerSecond: number
  durationSeconds: number
  startedAt: string
  endedAt?: string | null
  p95Ms?: number | null
  successRatePercent?: number | null
}

export type PreviewResponse = {
  statusCode?: number | null
  reasonPhrase?: string | null
  latencyMs: number
  bytesReceived: number
  headers: Record<string, string>
  body?: string | null
  bodyTruncated: boolean
  error?: string | null
  errorMessage?: string | null
  url: string
}

export type ReportFormat = 'Html' | 'Json' | 'Csv'

export const isActive = (s: RunStatus) => s === 'Pending' || s === 'Running' || s === 'Stopping'
