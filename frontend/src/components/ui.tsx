import {
  useEffect, useId, useRef, useState, type ButtonHTMLAttributes, type InputHTMLAttributes,
  type ReactNode, type TextareaHTMLAttributes,
} from 'react'
import { AnimatePresence, animate, motion, useAnimationControls, useMotionValue, useSpring, useTransform } from 'motion/react'
import { PRESSED_SCALE, exact, press, smooth, snappy } from '../lib/motion'
import { Icon, type IconName } from './Icon'

/* ---------------------------------------------------------------- Button */

type ButtonProps = Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'onDrag' | 'onDragStart' | 'onDragEnd' | 'onAnimationStart'> & {
  variant?: 'primary' | 'secondary' | 'plain' | 'destructive'
  size?: 'md' | 'sm'
  icon?: IconName
  busy?: boolean
}

/** Pills: filled for the main action, outlined for the second, bare text for the rest. */
export function Button({ variant = 'secondary', size = 'md', icon, busy, children, className = '', disabled, ...rest }: ButtonProps) {
  return (
    <motion.button
      {...rest}
      disabled={disabled || busy}
      aria-busy={busy || undefined}
      className={`btn btn-${variant} btn-${size} ${children ? '' : 'btn-icon'} ${className}`}
      whileTap={disabled || busy ? undefined : { scale: PRESSED_SCALE }}
      transition={press}
    >
      {busy ? <Spinner /> : icon ? <Icon name={icon} size={size === 'sm' ? 16 : 18} /> : null}
      {children && <span>{children}</span>}
    </motion.button>
  )
}

export function Spinner() {
  return <span className="spinner" aria-hidden="true" />
}

/* ---------------------------------------------------------------- Segmented control */

export function Segmented<T extends string>({
  value, options, onChange, label, size = 'md',
}: {
  value: T
  options: { value: T; label: ReactNode; badge?: number }[]
  onChange: (v: T) => void
  label: string
  size?: 'md' | 'sm'
}) {
  const id = useId()
  const refs = useRef<(HTMLButtonElement | null)[]>([])
  const index = options.findIndex(o => o.value === value)

  const onKey = (e: React.KeyboardEvent) => {
    const dir = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0
    if (!dir) return
    e.preventDefault()
    const next = (index + dir + options.length) % options.length
    onChange(options[next].value)
    refs.current[next]?.focus()
  }

  return (
    <div className={`segmented segmented-${size}`} role="radiogroup" aria-label={label} onKeyDown={onKey}>
      {options.map((o, i) => {
        const selected = o.value === value
        return (
          <button
            key={o.value}
            ref={el => { refs.current[i] = el }}
            type="button"
            role="radio"
            aria-checked={selected}
            tabIndex={selected ? 0 : -1}
            className={`segment ${selected ? 'is-selected' : ''}`}
            onClick={() => onChange(o.value)}
          >
            {selected && <motion.span layoutId={`thumb-${id}`} className="segment-thumb" transition={snappy} />}
            <span className="segment-label">
              {o.label}
              {!!o.badge && <span className="segment-badge">{o.badge}</span>}
            </span>
          </button>
        )
      })}
    </div>
  )
}

/* ---------------------------------------------------------------- Fields */

/** Short horizontal spring shake when a new error appears, plus the message in text. */
function useShake(error?: string) {
  const controls = useAnimationControls()
  const prev = useRef<string | undefined>(undefined)
  useEffect(() => {
    if (error && error !== prev.current) {
      controls.start({ x: [0, -6, 5, -3, 2, 0], transition: { duration: 0.32, ease: 'easeOut' } })
    }
    prev.current = error
  }, [error, controls])
  return controls
}

export function Field({
  label, hint, error, children, htmlFor, className = '',
}: { label?: ReactNode; hint?: ReactNode; error?: string; children: ReactNode; htmlFor?: string; className?: string }) {
  const controls = useShake(error)
  return (
    <motion.div className={`field ${error ? 'has-error' : ''} ${className}`} animate={controls}>
      {label && <label className="field-label" htmlFor={htmlFor}>{label}</label>}
      {children}
      <AnimatePresence initial={false}>
        {error ? (
          <motion.p
            key="err"
            className="field-error"
            role="alert"
            initial={{ opacity: 0, height: 0 }}
            animate={{ opacity: 1, height: 'auto' }}
            exit={{ opacity: 0, height: 0 }}
            transition={snappy}
          >
            <Icon name="alert" size={14} />
            <span>{error}</span>
          </motion.p>
        ) : hint ? (
          <p className="field-hint">{hint}</p>
        ) : null}
      </AnimatePresence>
    </motion.div>
  )
}

export function TextInput({ mono, className = '', ...rest }: InputHTMLAttributes<HTMLInputElement> & { mono?: boolean }) {
  return <input {...rest} className={`input ${mono ? 'mono' : ''} ${className}`} spellCheck={false} autoComplete="off" />
}

export function TextArea({ mono, className = '', ...rest }: TextareaHTMLAttributes<HTMLTextAreaElement> & { mono?: boolean }) {
  return <textarea {...rest} className={`input textarea ${mono ? 'mono' : ''} ${className}`} spellCheck={false} />
}

/** Number input with an inline unit. Keeps its own text so partial input ("", "1.") isn't clobbered. */
export function NumberInput({
  value, onChange, unit, min = 0, max, id, invalid, ariaLabel,
}: {
  value: number
  onChange: (n: number) => void
  unit?: string
  min?: number
  max?: number
  id?: string
  invalid?: boolean
  ariaLabel?: string
}) {
  const [text, setText] = useState(String(value))
  const focused = useRef(false)
  useEffect(() => {
    if (!focused.current) setText(String(value))
  }, [value])

  const commit = (raw: string) => {
    const n = Number(raw)
    if (raw.trim() === '' || !Number.isFinite(n)) return
    onChange(Math.min(max ?? Infinity, Math.max(min, Math.round(n))))
  }

  return (
    <div className={`input input-number ${invalid ? 'is-invalid' : ''}`} onClick={e => e.currentTarget.querySelector('input')?.focus()}>
      <input
        id={id}
        aria-label={ariaLabel}
        inputMode="numeric"
        value={text}
        onFocus={e => { focused.current = true; e.currentTarget.select() }}
        onChange={e => {
          const raw = e.target.value.replace(/[^\d]/g, '')
          setText(raw)
          commit(raw)
        }}
        onBlur={() => { focused.current = false; setText(String(value)) }}
        onKeyDown={e => {
          if (e.key === 'ArrowUp' || e.key === 'ArrowDown') {
            e.preventDefault()
            const step = e.shiftKey ? 10 : 1
            const next = Math.min(max ?? Infinity, Math.max(min, value + (e.key === 'ArrowUp' ? step : -step)))
            onChange(next)
            setText(String(next))
          }
        }}
      />
      {unit && <span className="input-unit" aria-hidden="true">{unit}</span>}
    </div>
  )
}

export function Select<T extends string>({
  value, onChange, options, ariaLabel, className = '', mono,
}: {
  value: T
  onChange: (v: T) => void
  options: { value: T; label: string }[]
  ariaLabel: string
  className?: string
  mono?: boolean
}) {
  return (
    <div className={`select ${className}`}>
      <select aria-label={ariaLabel} value={value} onChange={e => onChange(e.target.value as T)} className={mono ? 'mono' : ''}>
        {options.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}
      </select>
      <Icon name="chevronDown" size={16} className="select-chevron" />
    </div>
  )
}

/* ---------------------------------------------------------------- Switch */

export function Switch({ checked, onChange, label, description }: { checked: boolean; onChange: (v: boolean) => void; label: string; description?: string }) {
  const id = useId()
  return (
    <div className="switch-row">
      <div className="switch-text">
        <label htmlFor={id} className="switch-label">{label}</label>
        {description && <p className="switch-description">{description}</p>}
      </div>
      <button
        id={id}
        type="button"
        role="switch"
        aria-checked={checked}
        className={`switch ${checked ? 'is-on' : ''}`}
        onClick={() => onChange(!checked)}
      >
        <motion.span className="switch-thumb" animate={{ x: checked ? 18 : 0 }} transition={snappy} />
      </button>
    </div>
  )
}

/* ---------------------------------------------------------------- Disclosure */

export function Disclosure({ title, children, defaultOpen = false }: { title: string; children: ReactNode; defaultOpen?: boolean }) {
  const [open, setOpen] = useState(defaultOpen)
  const id = useId()
  return (
    <div className="disclosure">
      <button type="button" className="disclosure-button" aria-expanded={open} aria-controls={id} onClick={() => setOpen(o => !o)}>
        <motion.span animate={{ rotate: open ? 90 : 0 }} transition={snappy} style={{ display: 'inline-flex' }}>
          <Icon name="chevronRight" size={16} />
        </motion.span>
        {title}
      </button>
      <AnimatePresence initial={false}>
        {open && (
          <motion.div
            id={id}
            className="disclosure-body"
            initial={{ height: 0, opacity: 0 }}
            animate={{ height: 'auto', opacity: 1 }}
            exit={{ height: 0, opacity: 0 }}
            transition={smooth}
          >
            <div className="disclosure-inner">{children}</div>
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  )
}

/* ---------------------------------------------------------------- Popover */

export function Popover({ open, onClose, children }: { open: boolean; onClose: () => void; children: ReactNode }) {
  const ref = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!open) return
    const onDown = (e: PointerEvent) => {
      const target = e.target as Node
      // Clicks on the trigger are handled by the trigger itself.
      if (ref.current && !ref.current.contains(target) && !(target as Element).closest?.('[data-popover-trigger]')) onClose()
    }
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose()
    document.addEventListener('pointerdown', onDown)
    document.addEventListener('keydown', onKey)
    return () => {
      document.removeEventListener('pointerdown', onDown)
      document.removeEventListener('keydown', onKey)
    }
  }, [open, onClose])

  return (
    <AnimatePresence>
      {open && (
        <motion.div
          ref={ref}
          className="popover"
          role="dialog"
          initial={{ opacity: 0, scale: 0.96, y: -4 }}
          animate={{ opacity: 1, scale: 1, y: 0 }}
          exit={{ opacity: 0, scale: 0.98, y: -2, transition: { duration: 0.12 } }}
          transition={snappy}
        >
          {children}
        </motion.div>
      )}
    </AnimatePresence>
  )
}

/* ---------------------------------------------------------------- Sheet (side) */

/**
 * Side sheet. Follows the pointer 1:1 when dragged right; dismisses on a flick
 * (> 500px/s) or a drag past 40% of its width, otherwise springs back.
 */
export function Sheet({ open, onClose, title, children }: { open: boolean; onClose: () => void; title: string; children: ReactNode }) {
  const x = useMotionValue(0)
  const sheetRef = useRef<HTMLElement>(null)
  const scrimOpacity = useTransform(x, [0, 420], [1, 0])

  useEffect(() => {
    if (!open) return
    x.set(0)
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose()
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  }, [open, onClose, x])

  return (
    <AnimatePresence>
      {open && (
        <>
          <motion.div
            className="scrim"
            style={{ opacity: scrimOpacity }}
            initial={{ opacity: 0 }}
            animate={{ opacity: 1 }}
            exit={{ opacity: 0 }}
            transition={smooth}
            onClick={onClose}
          />
          <motion.aside
            ref={sheetRef}
            className="sheet"
            role="dialog"
            aria-modal="true"
            aria-label={title}
            style={{ x }}
            initial={{ x: '100%' }}
            animate={{ x: 0 }}
            exit={{ x: '100%' }}
            transition={smooth}
            drag="x"
            dragConstraints={{ left: 0, right: 0 }}
            dragElastic={{ left: 0.04, right: 1 }}
            dragMomentum={false}
            onDragEnd={(_, info) => {
              const width = sheetRef.current?.offsetWidth ?? 420
              if (info.velocity.x > 500 || info.offset.x > width * 0.4) onClose()
              else animate(x, 0, snappy)
            }}
          >
            <header className="sheet-header">
              <h2 className="sheet-title">{title}</h2>
              <Button variant="plain" size="sm" icon="close" aria-label="Close" onClick={onClose} />
            </header>
            <div className="sheet-body">{children}</div>
          </motion.aside>
        </>
      )}
    </AnimatePresence>
  )
}

/* ---------------------------------------------------------------- Toast */

export function Toast({ message, onDismiss }: { message: string | null; onDismiss: () => void }) {
  useEffect(() => {
    if (!message) return
    const t = setTimeout(onDismiss, 5000)
    return () => clearTimeout(t)
  }, [message, onDismiss])

  return (
    <div className="toast-region" aria-live="polite">
      <AnimatePresence>
        {message && (
          <motion.div
            key={message}
            className="toast"
            role="status"
            initial={{ opacity: 0, y: 16, scale: 0.98 }}
            animate={{ opacity: 1, y: 0, scale: 1 }}
            exit={{ opacity: 0, y: 8, transition: { duration: 0.15 } }}
            transition={snappy}
          >
            <Icon name="alert" size={16} />
            <span>{message}</span>
            <button type="button" className="toast-close" onClick={onDismiss} aria-label="Dismiss">
              <Icon name="close" size={14} />
            </button>
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  )
}

/* ---------------------------------------------------------------- Animated number */

/** Critically damped count toward the value, so live metrics glide instead of flicker. */
export function AnimatedNumber({ value, format }: { value: number; format: (n: number) => string }) {
  const spring = useSpring(value, exact as object)
  const ref = useRef<HTMLSpanElement>(null)
  useEffect(() => { spring.set(value) }, [value, spring])
  useEffect(() => spring.on('change', v => { if (ref.current) ref.current.textContent = format(v) }), [spring, format])
  return <span ref={ref}>{format(value)}</span>
}

/* ---------------------------------------------------------------- Status */

export function StatusDot({ tone }: { tone: 'positive' | 'warning' | 'negative' | 'neutral' | 'live' }) {
  return <span className={`status-dot tone-${tone}`} aria-hidden="true" />
}
