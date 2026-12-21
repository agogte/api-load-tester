import { useState } from 'react'
import { Button, Field, Popover, StatusDot, TextInput } from '../components/ui'
import { apiHost, defaultApiBase, getApiBase, setApiBase } from '../lib/api'

/** Header control: shows whether the backend is reachable and lets you point the UI at another one. */
export function BackendControl({ online, onChange }: { online: boolean | null; onChange: (base: string) => void }) {
  const [open, setOpen] = useState(false)
  const [value, setValue] = useState(getApiBase())
  const host = apiHost()

  const save = () => {
    setApiBase(value)
    onChange(getApiBase())
    setOpen(false)
  }

  return (
    <div className="backend">
      <button
        type="button"
        className="gnav-link"
        data-popover-trigger
        aria-expanded={open}
        aria-haspopup="dialog"
        aria-label={`Backend ${host}, ${online ? 'connected' : online === false ? 'not reachable' : 'checking'}`}
        onClick={() => { setValue(getApiBase()); setOpen(o => !o) }}
      >
        <StatusDot tone={online === null ? 'neutral' : online ? 'positive' : 'negative'} />
        <span className="backend-label">{host} {online ? 'connected' : online === false ? 'not reachable' : 'checking'}</span>
      </button>

      <Popover open={open} onClose={() => setOpen(false)}>
        <form className="stack-4" onSubmit={e => { e.preventDefault(); save() }}>
          <div>
            <p className="popover-title">Backend</p>
            <p className="popover-body">
              {online === false
                ? 'Not reachable. Start it with dotnet run, or point to where it is hosted.'
                : 'The load tester API this page talks to.'}
            </p>
          </div>
          <Field label="URL" htmlFor="api-base">
            <TextInput id="api-base" mono value={value} onChange={e => setValue(e.target.value)} placeholder={defaultApiBase || 'Same server as this page'} autoFocus />
          </Field>
          <div className="row-end">
            {getApiBase() !== defaultApiBase && (
              <Button type="button" variant="plain" size="sm" onClick={() => setValue(defaultApiBase)}>Reset</Button>
            )}
            <Button type="submit" variant="primary" size="sm">Connect</Button>
          </div>
        </form>
      </Popover>
    </div>
  )
}
