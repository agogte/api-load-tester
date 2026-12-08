import type { Transition } from 'motion/react'

/*
 * Springs, not durations. Damping ratio ζ = damping / (2·√(stiffness·mass)).
 * All are interruptible: Motion retargets from the current position and velocity.
 */

/** ζ ≈ 0.88, settles ≈ 220ms. Default for controls, thumbs, small reveals. */
export const snappy: Transition = { type: 'spring', stiffness: 520, damping: 40, mass: 1 }

/** ζ ≈ 0.95, settles ≈ 300ms. Panels, sheets, layout changes. */
export const smooth: Transition = { type: 'spring', stiffness: 320, damping: 34, mass: 1 }

/** ζ ≈ 0.85, settles ≈ 140ms. Press-down feedback: immediate, tiny overshoot on release. */
export const press: Transition = { type: 'spring', stiffness: 760, damping: 44, mass: 0.9 }

/** Critically damped (ζ = 1). Numbers and progress: no bounce past the true value. */
export const exact: Transition = { type: 'spring', stiffness: 300, damping: 35, mass: 1 }

/** Pressed scale for buttons. Small enough to feel physical, not cartoonish. */
export const PRESSED_SCALE = 0.97
