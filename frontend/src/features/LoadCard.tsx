import { AnimatePresence, motion } from 'motion/react'
import { Button, Disclosure, Field, NumberInput, Segmented, Switch, TextInput } from '../components/ui'
import { Icon } from '../components/Icon'
import type { FieldErrors } from '../lib/api'
import type { LoadProfile } from '../lib/types'
import { fmtDuration, fmtInt } from '../lib/format'
import { snappy } from '../lib/motion'

export function LoadCard({
  load, onChange, name, onNameChange, errors, total, onStart, starting, needsAck, ack, onAckChange, disabled,
}: {
  load: LoadProfile
  onChange: (l: LoadProfile) => void
  name: string
  onNameChange: (n: string) => void
  errors: FieldErrors
  total: number
  onStart: () => void
  starting: boolean
  needsAck: boolean
  ack: boolean
  onAckChange: (v: boolean) => void
  disabled?: boolean
}) {
  const set = (patch: Partial<LoadProfile>) => onChange({ ...load, ...patch })
  const e = (k: keyof LoadProfile) => errors[`load.${k}`]

  return (
    <section className="tile tile-alt" aria-labelledby="load-heading">
      <div className="wrap">
        <div className="head">
          <h2 id="load-heading" className="display">Load</h2>
          <p className="lead num">
            {fmtInt(total)} requests over {fmtDuration(load.durationSeconds)}
            {load.rampUpSeconds > 0 && <>, with a {fmtDuration(load.rampUpSeconds)} ramp-up</>}.
          </p>
        </div>

        <div className="load-grid">
          <Field label="Rate" error={e('ratePerSecond')} htmlFor="rate">
            <NumberInput id="rate" value={load.ratePerSecond} onChange={ratePerSecond => set({ ratePerSecond })} unit="req/s" min={1} invalid={!!e('ratePerSecond')} />
          </Field>
          <Field label="Duration" error={e('durationSeconds')} htmlFor="duration">
            <NumberInput id="duration" value={load.durationSeconds} onChange={durationSeconds => set({ durationSeconds, rampUpSeconds: Math.min(load.rampUpSeconds, durationSeconds) })} unit="sec" min={1} invalid={!!e('durationSeconds')} />
          </Field>
          <Field label="Ramp-up" error={e('rampUpSeconds')} htmlFor="ramp">
            <NumberInput id="ramp" value={load.rampUpSeconds} onChange={rampUpSeconds => set({ rampUpSeconds })} unit="sec" min={0} max={load.durationSeconds} invalid={!!e('rampUpSeconds')} />
          </Field>
          <Field label="Max in flight" error={e('maxConcurrency')} htmlFor="concurrency">
            <NumberInput id="concurrency" value={load.maxConcurrency} onChange={maxConcurrency => set({ maxConcurrency })} min={1} invalid={!!e('maxConcurrency')} />
          </Field>
        </div>

        <AnimatePresence initial={false}>
          {needsAck && (
            <motion.div
              className="ack"
              initial={{ opacity: 0, height: 0 }}
              animate={{ opacity: 1, height: 'auto' }}
              exit={{ opacity: 0, height: 0 }}
              transition={snappy}
            >
              <div className="ack-inner card">
                <Icon name="alert" size={18} className="ack-icon" />
                <div className="ack-text">
                  <p className="ack-title">This target is outside your local network.</p>
                  <p className="ack-body">Load testing a host can disrupt it. Only continue if you own it or have permission to test it.</p>
                  <label className="ack-check">
                    <input type="checkbox" checked={ack} onChange={ev => onAckChange(ev.target.checked)} />
                    <span>I own this host or am authorized to load test it</span>
                  </label>
                </div>
              </div>
            </motion.div>
          )}
        </AnimatePresence>

        <div className="load-start">
          <Button variant="primary" onClick={onStart} busy={starting} disabled={disabled}>Start test</Button>
        </div>

        <Disclosure title="Advanced options">
          <div className="card stack-6">
            <div className="grid-2">
              <Field label="Request timeout" error={e('timeoutSeconds')} htmlFor="timeout">
                <NumberInput id="timeout" value={load.timeoutSeconds} onChange={timeoutSeconds => set({ timeoutSeconds })} unit="sec" min={1} invalid={!!e('timeoutSeconds')} />
              </Field>
              <Field label="Connections per server" hint="0 means no limit." error={e('maxConnectionsPerServer')} htmlFor="conns">
                <NumberInput id="conns" value={load.maxConnectionsPerServer} onChange={maxConnectionsPerServer => set({ maxConnectionsPerServer })} min={0} />
              </Field>
              <Field label="HTTP version">
                <Segmented<LoadProfile['httpVersion']>
                  size="sm"
                  label="HTTP version"
                  value={load.httpVersion}
                  onChange={httpVersion => set({ httpVersion })}
                  options={[{ value: 'Http11', label: 'HTTP/1.1' }, { value: 'Http2', label: 'HTTP/2' }]}
                />
              </Field>
              <Field label="Test name" hint="Shown in history and reports.">
                <TextInput value={name} placeholder="Defaults to method and path" onChange={ev => onNameChange(ev.target.value)} />
              </Field>
            </div>
            <div className="switch-group">
              <Switch checked={load.followRedirects} onChange={followRedirects => set({ followRedirects })} label="Follow redirects" />
              <Switch
                checked={load.ignoreTlsErrors}
                onChange={ignoreTlsErrors => set({ ignoreTlsErrors })}
                label="Ignore TLS certificate errors"
                description="For local or self-signed development servers only."
              />
            </div>
          </div>
        </Disclosure>
      </div>
    </section>
  )
}
