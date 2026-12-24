import { useId, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { Modal } from '../Controls'
import './Inspect.css'

// A brief hover is read-only. Pin a long description with Enter or a tap so
// its full contents can be scrolled without losing the trigger.
export function Inspect({ title, children, details, className }: {
  title: string; children: ReactNode; details: ReactNode; className: string
}) {
  const tip = useRef<HTMLDivElement>(null)
  const [mode, set] = useState<HTMLButtonElement | 'open'>()
  const trigger = mode === 'open' ? undefined : mode
  const id = useId()
  useLayoutEffect(() => {
    if (!trigger) return
    const position = () => {
      if (!tip.current) return
      const anchor = trigger.getBoundingClientRect()
      const bubble = tip.current.getBoundingClientRect()
      let top = anchor.top - bubble.height - 6
      let left = anchor.left + (anchor.width - bubble.width) / 2
      if (top < 6) {
        top = anchor.bottom + 6
        if (top + bubble.height > innerHeight - 6 && anchor.left > bubble.width + 12) {
          left = anchor.left - bubble.width - 6
          top = anchor.top + (anchor.height - bubble.height) / 2
        }
      }
      tip.current.style.top = Math.max(6, Math.min(innerHeight - bubble.height - 6, top)) + 'px'
      tip.current.style.left = Math.max(6, Math.min(innerWidth - bubble.width - 6, left)) + 'px'
    }
    position()
    window.addEventListener('resize', position)
    window.addEventListener('scroll', position, true)
    return () => {
      window.removeEventListener('resize', position)
      window.removeEventListener('scroll', position, true)
    }
  }, [trigger])
  const hide = () => set(old => old === 'open' ? old : undefined)
  return <>
    <button type="button" className={className} aria-label={title} aria-haspopup="dialog"
      aria-describedby={trigger ? id : undefined}
      // A scene change under a stationary cursor can fire pointerenter. Only
      // reveal a preview after the player moves onto the new illustration.
      onPointerMove={e => { if (e.pointerType === 'mouse' && !e.buttons && !mode) set(e.currentTarget) }}
      onPointerLeave={hide} onFocus={e => {
        const button = e.currentTarget
        if (!button.matches(':active')) button.scrollIntoView({ block: 'nearest', inline: 'nearest' })
        if (button.matches(':focus-visible')) set(button)
      }}
      onKeyDown={e => {
        if (e.key === 'Escape' && trigger) { e.preventDefault(); e.stopPropagation(); hide() }
      }}
      onBlur={hide} onClick={() => set('open')}>{children}</button>
    {trigger && createPortal(
      <div ref={tip} className="sh-note" role="tooltip" id={id}>{details}</div>,
      trigger.closest('dialog') ?? document.body)}
    {mode === 'open' && createPortal(
      <Modal title={title} close={() => set(undefined)} size="sh-detail">{details}</Modal>, document.body)}
  </>
}
