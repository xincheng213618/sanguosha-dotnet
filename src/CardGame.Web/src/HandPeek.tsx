import { useId, useLayoutEffect, useRef, useState, type CSSProperties } from 'react'
import { createPortal } from 'react-dom'
import { CardFace } from './CardFace'
import { retainedFaces } from './game/visible'
import type { ObservedCard, PlayerSnapshot } from './game/protocol'
import './handPeek.css'

function authorized(p: PlayerSnapshot) {
  return p.hand.filter(c => p.viewerCanUseHand || c.publicHandOwnerSeat === p.seat)
}

function visibleCards(p: PlayerSnapshot, confirmed: PlayerSnapshot | undefined, known: ObservedCard[]) {
  // During an animation the visible seat can be older than the server's latest
  // grant. Revoke access immediately and wait for the new deal to show additions.
  const allowed = authorized(p)
  const cards = !allowed.length ? known : p === confirmed ? allowed :
    confirmed ? retainedFaces(allowed, authorized(confirmed)) : []
  return cards.length <= p.handCount ? cards : []
}

function place(trigger: HTMLElement, panel: HTMLElement) {
  const button = trigger.getBoundingClientRect()
  const portrait = trigger.closest('.fighter')?.getBoundingClientRect() ?? button
  const { width, height } = panel.getBoundingClientRect()
  const gap = 6
  const left = Math.min(portrait.left,button.left)
  const right = Math.max(portrait.right,button.right)
  const center = button.left + button.width / 2
  let x = center - width / 2
  let y = button.bottom + gap
  // Side seats should open into the table, leaving their portrait and counter clear.
  if (left > innerWidth * .62 && left > width + 2 * gap) {
    x = left - gap - width
    y = button.top + (button.height - height) / 2
  } else if (right < innerWidth * .38 && right + width + 2 * gap < innerWidth) {
    x = right + gap
    y = button.top + (button.height - height) / 2
  } else if (y + height + gap > innerHeight) y = button.top - gap - height
  // Prefer the space between the far row and the player's current decision.
  // When that space is tight, keep the counter reachable to close the panel.
  const arena = trigger.closest('.arena')
  const topRow = arena?.querySelector('.station.crown')?.getBoundingClientRect()
  const controls = arena?.querySelector('.instructions')?.getBoundingClientRect()
  if (topRow && controls) {
    const top = topRow.bottom + gap * 2
    const bottom = controls.top - gap - height
    if (top <= bottom && (button.bottom < top || x + width < button.left || x > button.right))
      y = Math.max(top,Math.min(y,bottom))
  }
  panel.style.left = Math.round(Math.max(gap,Math.min(x,innerWidth - gap - width))) + 'px'
  panel.style.top = Math.round(Math.max(gap,Math.min(y,innerHeight - gap - height))) + 'px'
}

export function HandPeek({ p, confirmed, name, count, known = [] }: {
  p: PlayerSnapshot; confirmed?: PlayerSnapshot; name: string; count: string | number; known?: ObservedCard[]
}) {
  const [open,setOpen] = useState(false)
  const button = useRef<HTMLButtonElement>(null)
  const panel = useRef<HTMLDivElement>(null)
  const id = useId()
  const host = open && button.current?.closest('.battle')
  const cards = open ? visibleCards(p,confirmed,known) : []
  const hidden = p.handCount - cards.length

  useLayoutEffect(() => {
    const anchor = button.current
    const box = panel.current
    if (!host || !anchor || !box) return
    const position = () => place(anchor,box)
    const outside = (event: Event) => {
      const target = event.target
      if (target instanceof Node && !anchor.contains(target) && !box.contains(target)) setOpen(false)
    }
    const escape = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return
      event.preventDefault()
      event.stopPropagation()
      setOpen(false)
      anchor.focus({ preventScroll:true })
    }
    position()
    box.querySelector<HTMLElement>('.hand-peek-row')?.focus({ preventScroll:true })
    const resize = new ResizeObserver(position)
    resize.observe(box)
    resize.observe(anchor)
    window.addEventListener('resize',position)
    window.addEventListener('scroll',position,true)
    window.addEventListener('pointerdown',outside,true)
    window.addEventListener('focusin',outside,true)
    window.addEventListener('keydown',escape,true)
    return () => {
      resize.disconnect()
      window.removeEventListener('resize',position)
      window.removeEventListener('scroll',position,true)
      window.removeEventListener('pointerdown',outside,true)
      window.removeEventListener('focusin',outside,true)
      window.removeEventListener('keydown',escape,true)
    }
  },[host])

  return <>
    <button type="button" className="hand-total hand-peek-trigger" ref={button}
      title={typeof count === 'string' && count.includes('/') ? '手牌数 / 手牌上限 · 查看手牌' : '查看手牌'}
      aria-label={'查看' + name + '的手牌，' + count} aria-haspopup="dialog"
      aria-expanded={open} aria-controls={open ? id : undefined}
      onKeyDown={e => { if (e.key === 'Enter' || e.key === ' ') e.stopPropagation() }}
      onClick={e => { e.stopPropagation(); setOpen(!open) }}>{count}</button>
    {host && createPortal(<div className="hand-peek" id={id} ref={panel} role="dialog"
      aria-label={name + '的手牌'} onClick={e => e.stopPropagation()} onKeyDown={e => e.stopPropagation()}>
      <div className="hand-peek-title"><b>{name}</b>的手牌：<b>{p.handCount}</b></div>
      {p.handCount === 0 ? <div className="hand-peek-empty">暂无手牌</div> :
        <div className="hand-peek-row" tabIndex={0} onWheel={e => {
          if (!e.ctrlKey && !e.shiftKey && Math.abs(e.deltaY) > Math.abs(e.deltaX))
            e.currentTarget.scrollLeft += e.deltaY
        }}>
          {hidden > 0 && <div className="hand-peek-stack" style={{
            '--span': Math.min(hidden, 4 + (hidden - 4) * .12, 6),
          } as CSSProperties}>
            {Array.from({length:Math.min(hidden,28)},(_,i) =>
              <span key={i} aria-hidden="true"><CardFace/></span>)}
            <strong>{hidden}张其他牌</strong>
          </div>}
          {cards.map((card,i) => <CardFace key={i} card={card}/>)}
        </div>}
    </div>,host)}
  </>
}
