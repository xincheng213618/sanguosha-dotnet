import { useEffect, useState } from 'react'
import { createPortal } from 'react-dom'

export type Aim = { id: number; x: number; y: number; tip?: {x: number; y: number; seat?: number} }

export function targetAt(x: number, y: number) {
  const hit = document.elementFromPoint(x,y)
  if (hit?.closest('.hand-peek-trigger,.hand-peek,.change-skin')) return
  const actor = hit?.closest<HTMLElement>('[data-fx-seat]')
  if (actor) return Number(actor.dataset.fxSeat)
}

// The guide follows the pointer independently of the board's render cycle.
export function AimGuide({ start, targets, cancel }: { start: Aim; targets: number[]; cancel: () => void }) {
  const [point, setPoint] = useState(start.tip!)
  useEffect(() => {
    function move(e: PointerEvent) {
      if (e.pointerId !== start.id) return
      setPoint({ x: e.clientX, y: e.clientY, seat: targetAt(e.clientX,e.clientY) })
    }
    window.addEventListener('pointermove', move)
    window.addEventListener('blur', cancel)
    return () => {
      window.removeEventListener('pointermove', move)
      window.removeEventListener('blur', cancel)
    }
  }, [start,cancel])
  const { x, y, seat } = point
  const valid = seat != null && targets.includes(seat)
  const curve = Math.min(80,Math.abs(x - start.x) * .18)
  const path = 'M' + start.x + ',' + start.y + ' Q' + (start.x + x) / 2 + ',' + (Math.min(start.y,y) - curve) + ' ' + x + ',' + y
  return createPortal(<svg className={'aim-guide' + (valid ? ' locked' : '')} aria-hidden="true">
    <path d={path} stroke="currentColor" strokeWidth="7" opacity=".23"/>
    <path d={path} stroke="currentColor" strokeWidth="1.5"/>
    <path d={path} stroke="#fff9d9" strokeDasharray="4 18" strokeWidth="3"/>
    <g transform={'translate(' + x + ' ' + y + ')'} stroke="currentColor">
      <circle r="18" strokeWidth="2" strokeDasharray="23 5.275"/>
      <circle r="10" opacity=".75"/>
      <path d="M-25 0H-13 M13 0H25 M0 -25V-13 M0 13V25" strokeWidth="2"/>
      {valid && <circle r="4" fill="#fff2b4"/>}
    </g>
  </svg>,document.body)
}
