import { AnimatePresence, motion } from 'motion/react'
import { emptyRow } from '../lib/draft'
import type { KeyValueItem } from '../lib/types'
import { snappy } from '../lib/motion'
import { Icon } from './Icon'

/**
 * Key/value rows with a trailing empty row that becomes real as you type,
 * so there's no "Add" button to hunt for.
 */
export function KeyValueEditor({
  rows, onChange, keyPlaceholder = 'Key', valuePlaceholder = 'Value', secretKeys = [],
}: {
  rows: KeyValueItem[]
  onChange: (rows: KeyValueItem[]) => void
  keyPlaceholder?: string
  valuePlaceholder?: string
  secretKeys?: string[]
}) {
  const display = [...rows, emptyRow()]

  const update = (i: number, patch: Partial<KeyValueItem>) => {
    const next = display.map((r, j) => (j === i ? { ...r, ...patch } : r))
    // Drop the trailing row unless it has content.
    while (next.length && !next[next.length - 1].key && !next[next.length - 1].value) next.pop()
    onChange(next)
  }

  const remove = (i: number) => onChange(rows.filter((_, j) => j !== i))

  return (
    <div className="kv" role="table">
      <AnimatePresence initial={false}>
        {display.map((row, i) => {
          const isGhost = i === rows.length
          const secret = secretKeys.some(k => k.toLowerCase() === row.key.trim().toLowerCase())
          return (
            <motion.div
              key={isGhost ? 'ghost' : i}
              className={`kv-row ${isGhost ? 'is-ghost' : ''} ${!row.enabled ? 'is-disabled' : ''}`}
              role="row"
              layout="position"
              initial={{ opacity: 0, height: 0 }}
              animate={{ opacity: 1, height: 'auto' }}
              exit={{ opacity: 0, height: 0 }}
              transition={snappy}
            >
              <label className="kv-check" role="cell">
                <input
                  type="checkbox"
                  checked={row.enabled}
                  disabled={isGhost}
                  onChange={e => update(i, { enabled: e.target.checked })}
                  aria-label={row.enabled ? 'Disable row' : 'Enable row'}
                />
                <span className="kv-checkmark" aria-hidden="true"><Icon name="check" size={12} /></span>
              </label>
              <input
                role="cell"
                className="kv-input mono"
                placeholder={keyPlaceholder}
                value={row.key}
                spellCheck={false}
                autoComplete="off"
                aria-label={`${keyPlaceholder} ${i + 1}`}
                onChange={e => update(i, { key: e.target.value })}
              />
              <input
                role="cell"
                className="kv-input mono"
                placeholder={valuePlaceholder}
                value={row.value}
                type={secret ? 'password' : 'text'}
                spellCheck={false}
                autoComplete="off"
                aria-label={`${valuePlaceholder} ${i + 1}`}
                onChange={e => update(i, { value: e.target.value })}
              />
              <button
                type="button"
                className="kv-remove"
                onClick={() => remove(i)}
                aria-label={`Remove ${row.key || 'row'}`}
                tabIndex={isGhost ? -1 : 0}
                disabled={isGhost}
              >
                <Icon name="minus" size={14} />
              </button>
            </motion.div>
          )
        })}
      </AnimatePresence>
    </div>
  )
}
