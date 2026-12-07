import { useCallback, useEffect, useRef, useState } from 'react'
import { HubConnectionBuilder, LogLevel, type HubConnection } from '@microsoft/signalr'
import { api, getApiBase } from './api'
import { isActive, type MetricsSnapshot, type RunDetails } from './types'

/** Polls /health so the header can show whether the backend is reachable. */
export function useBackendHealth(apiBase: string) {
  const [online, setOnline] = useState<boolean | null>(null)
  useEffect(() => {
    let cancelled = false
    const check = async () => {
      const ok = await api.health()
      if (!cancelled) setOnline(ok)
    }
    check()
    const t = setInterval(check, 10_000)
    return () => { cancelled = true; clearInterval(t) }
  }, [apiBase])
  return online
}

function mergeSnapshots(prev: MetricsSnapshot[], incoming: MetricsSnapshot[]): MetricsSnapshot[] {
  if (incoming.length === 0) return prev
  const bySecond = new Map(prev.map(s => [s.second, s]))
  for (const s of incoming) bySecond.set(s.second, s)
  return [...bySecond.values()].sort((a, b) => a.second - b.second)
}

/**
 * Live view of one run. Snapshots arrive by SignalR push; a 1s poll fills any gaps
 * (e.g. if WebSockets are blocked) and refreshes the status and running totals.
 */
export function useRunLive(runId: string | null) {
  const [run, setRun] = useState<RunDetails | null>(null)
  const [snapshots, setSnapshots] = useState<MetricsSnapshot[]>([])
  const [error, setError] = useState<string | null>(null)
  const lastSecond = useRef(0)
  const hub = useRef<HubConnection | null>(null)

  const addSnapshots = useCallback((incoming: MetricsSnapshot[]) => {
    setSnapshots(prev => {
      const next = mergeSnapshots(prev, incoming)
      lastSecond.current = next.length ? next[next.length - 1].second : 0
      return next
    })
  }, [])

  // Initial load
  useEffect(() => {
    setRun(null)
    setSnapshots([])
    setError(null)
    lastSecond.current = 0
    if (!runId) return
    let cancelled = false
    Promise.all([api.getRun(runId), api.timeseries(runId)])
      .then(([details, series]) => {
        if (cancelled) return
        setRun(details)
        addSnapshots(series)
      })
      .catch(e => !cancelled && setError(e.message))
    return () => { cancelled = true }
  }, [runId, addSnapshots])

  const active = run ? isActive(run.status) : false

  // SignalR push while active
  useEffect(() => {
    if (!runId || !active) return
    const connection = new HubConnectionBuilder()
      .withUrl(`${getApiBase()}/hubs/runs`)
      .withAutomaticReconnect()
      .configureLogging(LogLevel.None)
      .build()
    hub.current = connection
    connection.on('Snapshot', (id: string, snapshot: MetricsSnapshot) => {
      if (id === runId) addSnapshots([snapshot])
    })
    connection.on('RunCompleted', (details: RunDetails) => {
      if (details.id === runId) setRun(details)
    })
    connection.onreconnected(() => connection.invoke('JoinRun', runId).catch(() => {}))
    connection.start().then(() => connection.invoke('JoinRun', runId)).catch(() => { /* polling covers it */ })
    return () => {
      hub.current = null
      connection.stop().catch(() => {})
    }
  }, [runId, active, addSnapshots])

  // Poll while active
  useEffect(() => {
    if (!runId || !active) return
    const t = setInterval(async () => {
      try {
        const [details, series] = await Promise.all([api.getRun(runId), api.timeseries(runId, lastSecond.current + 1)])
        setRun(details)
        addSnapshots(series)
        if (!isActive(details.status)) {
          // Pick up the final partial-second snapshot.
          addSnapshots(await api.timeseries(runId))
        }
      } catch { /* transient; next tick retries */ }
    }, 1000)
    return () => clearInterval(t)
  }, [runId, active, addSnapshots])

  return { run, snapshots, error, setRun }
}
