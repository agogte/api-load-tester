// A small stroke icon set drawn on a 20px grid with 1.6px strokes, to sit beside 15px text.
const paths = {
  chevronDown: <path d="M6 8l4 4 4-4" />,
  chevronLeft: <path d="M12 5l-5 5 5 5" />,
  chevronRight: <path d="M8 5l5 5-5 5" />,
  close: <path d="M6 6l8 8M14 6l-8 8" />,
  plus: <path d="M10 5v10M5 10h10" />,
  minus: <path d="M5 10h10" />,
  clock: <><circle cx="10" cy="10" r="6.5" /><path d="M10 6.5V10l2.5 1.5" /></>,
  play: <path d="M7 5.5v9l7.5-4.5z" fill="currentColor" stroke="none" />,
  stop: <rect x="6" y="6" width="8" height="8" rx="1.5" fill="currentColor" stroke="none" />,
  download: <path d="M10 4v8.5M6.5 9.5L10 13l3.5-3.5M5 16h10" />,
  send: <path d="M4.5 10h10M10.5 6l4 4-4 4" />,
  check: <path d="M5.5 10.5l3 3 6-7" />,
  alert: <><path d="M10 3.5l7 12.5H3z" /><path d="M10 8.5v3M10 13.6v.1" /></>,
  server: <><rect x="4" y="4.5" width="12" height="4.5" rx="1.5" /><rect x="4" y="11" width="12" height="4.5" rx="1.5" /><path d="M7 6.75h.01M7 13.25h.01" /></>,
  rerun: <path d="M15 10a5 5 0 1 1-1.5-3.5M15 4.5V7h-2.5" />,
  edit: <path d="M12.5 5l2.5 2.5-7 7H5.5V12z" />,
  external: <path d="M8 5H5v10h10v-3M11 5h4v4M15 5l-6 6" />,
} as const

export type IconName = keyof typeof paths

export function Icon({ name, size = 18, className }: { name: IconName; size?: number; className?: string }) {
  return (
    <svg
      className={className}
      width={size}
      height={size}
      viewBox="0 0 20 20"
      fill="none"
      stroke="currentColor"
      strokeWidth={1.6}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      focusable="false"
    >
      {paths[name]}
    </svg>
  )
}
