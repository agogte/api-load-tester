import { useEffect, useState } from 'react'
import { AnimatePresence, motion } from 'motion/react'
import { Button, Field, Segmented, Select, TextArea, TextInput } from '../components/ui'
import { KeyValueEditor } from '../components/KeyValueEditor'
import type { FieldErrors } from '../lib/api'
import type { AuthSpec, AuthType, BodySpec, BodyType, HttpMethod, KeyValueItem, RequestSpec } from '../lib/types'
import { snappy } from '../lib/motion'

type Tab = 'params' | 'headers' | 'body' | 'auth'

const METHODS: HttpMethod[] = ['GET', 'POST', 'PUT', 'PATCH', 'DELETE', 'HEAD', 'OPTIONS']
const SENSITIVE_HEADERS = ['authorization', 'cookie', 'x-api-key', 'api-key', 'x-auth-token']

const placeholderNames = (url: string) => [...new Set([...url.matchAll(/\{\{\s*([\w.-]+)\s*\}\}/g)].map(m => m[1]))]

export function RequestCard({
  request, onChange, errors, onPreview, previewBusy,
}: {
  request: RequestSpec
  onChange: (r: RequestSpec) => void
  errors: FieldErrors
  onPreview: () => void
  previewBusy: boolean
}) {
  const [tab, setTab] = useState<Tab>('params')
  const set = (patch: Partial<RequestSpec>) => onChange({ ...request, ...patch })

  // Keep path params in step with {{placeholders}} in the URL, preserving values already typed.
  const names = placeholderNames(request.url)
  useEffect(() => {
    const current = request.pathParams.map(p => p.key)
    if (names.length === current.length && names.every((n, i) => n === current[i])) return
    set({
      pathParams: names.map(n => request.pathParams.find(p => p.key === n) ?? { key: n, value: '', enabled: true }),
    })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [names.join('|')])

  const count = (rows: KeyValueItem[]) => rows.filter(r => r.key.trim() && r.enabled).length
  const tabErrors = {
    params: !!(errors['request.pathParams'] || errors['request.queryParams']),
    body: Object.keys(errors).some(k => k.startsWith('request.body')),
    auth: Object.keys(errors).some(k => k.startsWith('request.auth')),
  }

  // Jump to the tab holding the first error after a failed submit.
  useEffect(() => {
    if (tabErrors.auth) setTab('auth')
    else if (tabErrors.body) setTab('body')
    else if (tabErrors.params) setTab('params')
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [errors])

  return (
    <section className="card" aria-labelledby="request-heading">
      <h2 id="request-heading" className="section-label">Request</h2>

      <div className="request-line">
        <Select<HttpMethod>
          ariaLabel="HTTP method"
          className="method-select"
          mono
          value={request.method}
          onChange={method => set({ method })}
          options={METHODS.map(m => ({ value: m, label: m }))}
        />
        <Field error={errors['request.url']} className="grow">
          <TextInput
            mono
            aria-label="URL"
            className="url-input"
            placeholder="https://api.example.com/users/{{id}}"
            value={request.url}
            onChange={e => set({ url: e.target.value })}
            onKeyDown={e => e.key === 'Enter' && (e.metaKey || e.ctrlKey) && onPreview()}
          />
        </Field>
        <Button variant="secondary" icon="send" onClick={onPreview} busy={previewBusy} title="Send one request (⌘↵)">
          Send once
        </Button>
      </div>

      <div className="tabs-row">
        <Segmented<Tab>
          label="Request sections"
          value={tab}
          onChange={setTab}
          options={[
            { value: 'params', label: tabErrors.params ? <ErrMark>Params</ErrMark> : 'Params', badge: count(request.queryParams) + count(request.pathParams) },
            { value: 'headers', label: 'Headers', badge: count(request.headers) },
            { value: 'body', label: tabErrors.body ? <ErrMark>Body</ErrMark> : 'Body' },
            { value: 'auth', label: tabErrors.auth ? <ErrMark>Auth</ErrMark> : 'Auth' },
          ]}
        />
      </div>

      <AnimatePresence mode="wait" initial={false}>
        <motion.div
          key={tab}
          className="tab-panel"
          initial={{ opacity: 0, y: 4 }}
          animate={{ opacity: 1, y: 0 }}
          exit={{ opacity: 0, y: -4, transition: { duration: 0.08 } }}
          transition={snappy}
        >
          {tab === 'params' && (
            <div className="stack-6">
              {request.pathParams.length > 0 && (
                <Field label="Path" error={errors['request.pathParams']}>
                  <div className="path-params">
                    {request.pathParams.map((p, i) => (
                      <label key={p.key} className="path-param">
                        <span className="mono path-param-name">{`{{${p.key}}}`}</span>
                        <input
                          className="kv-input mono"
                          value={p.value}
                          placeholder="value"
                          spellCheck={false}
                          onChange={e => set({ pathParams: request.pathParams.map((q, j) => (j === i ? { ...q, value: e.target.value } : q)) })}
                        />
                      </label>
                    ))}
                  </div>
                </Field>
              )}
              <Field label="Query" hint={request.pathParams.length === 0 ? <>Use <code>{'{{name}}'}</code> in the URL for path params.</> : undefined}>
                <KeyValueEditor rows={request.queryParams} onChange={queryParams => set({ queryParams })} />
              </Field>
            </div>
          )}

          {tab === 'headers' && (
            <KeyValueEditor
              rows={request.headers}
              onChange={headers => set({ headers })}
              keyPlaceholder="Header"
              secretKeys={SENSITIVE_HEADERS}
            />
          )}

          {tab === 'body' && <BodyEditor body={request.body} onChange={body => set({ body })} errors={errors} method={request.method} />}

          {tab === 'auth' && <AuthEditor auth={request.auth} onChange={auth => set({ auth })} errors={errors} />}
        </motion.div>
      </AnimatePresence>
    </section>
  )
}

function ErrMark({ children }: { children: string }) {
  return <span className="tab-error">{children}<span className="sr-only"> (has errors)</span></span>
}

/* ---------------------------------------------------------------- Body */

function BodyEditor({ body, onChange, errors, method }: { body: BodySpec; onChange: (b: BodySpec) => void; errors: FieldErrors; method: HttpMethod }) {
  const [jsonError, setJsonError] = useState<string>()
  const set = (patch: Partial<BodySpec>) => onChange({ ...body, ...patch })

  const validateJson = () => {
    if (body.type !== 'Json' || !body.content?.trim()) return setJsonError(undefined)
    try { JSON.parse(body.content); setJsonError(undefined) } catch (e) { setJsonError((e as Error).message) }
  }

  const format = () => {
    try { set({ content: JSON.stringify(JSON.parse(body.content || '{}'), null, 2) }); setJsonError(undefined) } catch (e) { setJsonError((e as Error).message) }
  }

  return (
    <div className="stack-4">
      <div className="row-between">
        <Segmented<BodyType>
          size="sm"
          label="Body type"
          value={body.type}
          onChange={type => { setJsonError(undefined); set({ type }) }}
          options={[
            { value: 'None', label: 'None' },
            { value: 'Json', label: 'JSON' },
            { value: 'FormUrlEncoded', label: 'Form' },
            { value: 'Raw', label: 'Raw' },
          ]}
        />
        {body.type === 'Json' && <Button size="sm" variant="plain" onClick={format}>Format</Button>}
      </div>

      {body.type === 'None' && (
        <p className="empty-note">
          {method === 'GET' || method === 'HEAD' ? `${method} requests usually have no body.` : 'No body will be sent.'}
        </p>
      )}

      {body.type === 'Json' && (
        <Field error={jsonError ?? errors['request.body.content']}>
          <TextArea
            mono
            aria-label="JSON body"
            rows={8}
            placeholder={'{\n  "name": "value"\n}'}
            value={body.content ?? ''}
            onChange={e => { set({ content: e.target.value }); if (jsonError) setJsonError(undefined) }}
            onBlur={validateJson}
          />
        </Field>
      )}

      {body.type === 'FormUrlEncoded' && (
        <KeyValueEditor rows={body.formFields} onChange={formFields => set({ formFields })} keyPlaceholder="Field" />
      )}

      {body.type === 'Raw' && (
        <div className="stack-4">
          <Field label="Content type" error={errors['request.body.contentType']}>
            <TextInput mono value={body.contentType ?? ''} placeholder="text/plain" onChange={e => set({ contentType: e.target.value })} />
          </Field>
          <TextArea mono aria-label="Raw body" rows={8} value={body.content ?? ''} onChange={e => set({ content: e.target.value })} />
        </div>
      )}
    </div>
  )
}

/* ---------------------------------------------------------------- Auth */

const AUTH_OPTIONS: { value: AuthType; label: string }[] = [
  { value: 'None', label: 'No auth' },
  { value: 'ApiKey', label: 'API key' },
  { value: 'Bearer', label: 'Bearer token' },
  { value: 'Basic', label: 'Basic' },
  { value: 'OAuth2ClientCredentials', label: 'OAuth 2.0 client credentials' },
]

function AuthEditor({ auth, onChange, errors }: { auth: AuthSpec; onChange: (a: AuthSpec) => void; errors: FieldErrors }) {
  const set = (patch: Partial<AuthSpec>) => onChange({ ...auth, ...patch })
  const e = (k: string) => errors[`request.auth.${k}`] ?? (k === 'any' ? errors['request.auth'] : undefined)

  return (
    <div className="stack-6">
      <Field error={e('any')}>
        <Select<AuthType> ariaLabel="Auth type" className="auth-select" value={auth.type} onChange={type => set({ type })} options={AUTH_OPTIONS} />
      </Field>

      {auth.type === 'None' && <p className="empty-note">Requests are sent without credentials. Add custom auth headers under Headers.</p>}

      {auth.type === 'ApiKey' && (
        <div className="grid-2">
          <Field label="Name" error={e('apiKeyName')}>
            <TextInput mono placeholder="X-Api-Key" value={auth.apiKeyName ?? ''} onChange={ev => set({ apiKeyName: ev.target.value })} />
          </Field>
          <Field label="Value">
            <TextInput mono type="password" value={auth.apiKeyValue ?? ''} onChange={ev => set({ apiKeyValue: ev.target.value })} />
          </Field>
          <Field label="Send in">
            <Segmented<'Header' | 'Query'>
              size="sm"
              label="API key location"
              value={auth.apiKeyLocation ?? 'Header'}
              onChange={apiKeyLocation => set({ apiKeyLocation })}
              options={[{ value: 'Header', label: 'Header' }, { value: 'Query', label: 'Query' }]}
            />
          </Field>
        </div>
      )}

      {auth.type === 'Bearer' && (
        <Field label="Token" error={e('token')}>
          <TextInput mono type="password" value={auth.token ?? ''} onChange={ev => set({ token: ev.target.value })} />
        </Field>
      )}

      {auth.type === 'Basic' && (
        <div className="grid-2">
          <Field label="Username" error={e('username')}>
            <TextInput value={auth.username ?? ''} onChange={ev => set({ username: ev.target.value })} />
          </Field>
          <Field label="Password">
            <TextInput type="password" value={auth.password ?? ''} onChange={ev => set({ password: ev.target.value })} />
          </Field>
        </div>
      )}

      {auth.type === 'OAuth2ClientCredentials' && (
        <div className="grid-2">
          <Field label="Token URL" error={e('tokenUrl')} className="span-2">
            <TextInput mono placeholder="https://auth.example.com/oauth/token" value={auth.tokenUrl ?? ''} onChange={ev => set({ tokenUrl: ev.target.value })} />
          </Field>
          <Field label="Client ID" error={e('clientId')}>
            <TextInput mono value={auth.clientId ?? ''} onChange={ev => set({ clientId: ev.target.value })} />
          </Field>
          <Field label="Client secret">
            <TextInput mono type="password" value={auth.clientSecret ?? ''} onChange={ev => set({ clientSecret: ev.target.value })} />
          </Field>
          <Field label="Scope" hint="Optional, space-separated." className="span-2">
            <TextInput mono value={auth.scope ?? ''} onChange={ev => set({ scope: ev.target.value })} />
          </Field>
        </div>
      )}
    </div>
  )
}
