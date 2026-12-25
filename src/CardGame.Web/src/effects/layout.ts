import type { BattleCue } from '../game/protocol'
import { targetMove } from '../game/movement'
import type { BattleAnchors } from './timeline'
import type { Stage } from './stage'

export interface Spot {
  x: number
  y: number
  w: number
  h: number
}

function box(element: HTMLElement | null, host: DOMRect): Spot | undefined {
  const r = element?.getBoundingClientRect()
  if (!r?.width || !r.height || !host.width || !host.height) return
  return {
    x: (r.left + r.width / 2 - host.left) / host.width,
    y: (r.top + r.height / 2 - host.top) / host.height,
    w: r.width / host.width,
    h: r.height / host.height,
  }
}

// A local card may leave the DOM before earlier actions have finished. Capture
// just its launch position. Never guess a hidden card or remember a private face.
export function cardOrigin(cue: BattleCue, anchors: BattleAnchors, host: DOMRect) {
  const local = cue.sourceSeat === anchors.getViewerSeat?.()
  if (targetMove(cue)) {
    if (cue.originZone === 'Hand') return local ? box(anchors.getHand(), host) : undefined
    const id = cue.publicCardId ?? cue.publicCard?.id
    if (id == null) return
    const field = local ? anchors.getHand()?.closest('.dock') : anchors.getSeat(cue.sourceSeat)
    return box(field?.querySelector<HTMLElement>(`[data-fx-card-id="${id}"]`) ?? null, host)
  }
  if (!local || !cue.publicCard?.id) return
  const card = anchors.getHand()?.querySelector<HTMLElement>(`[data-card-id="${cue.publicCard.id}"]`)
  return card ? box(card, host) : undefined
}

export class Layout {
  private readonly seats = new Map<number, Spot>()
  readonly shifts = new Map<HTMLElement, string>()
  readonly center: Spot
  readonly host: DOMRect
  readonly size: number

  constructor(root: HTMLElement, readonly stage: Stage, readonly anchors: BattleAnchors) {
    this.host = root.getBoundingClientRect()
    this.size = Math.max(60, Math.min(152, stage.width * 0.141, stage.height * 0.205))
    const center = box(anchors.getCenter(), this.host)
    this.center = center ? this.absolute(center) : { x: stage.width / 2, y: stage.height * 0.46, w: this.size * 0.62, h: this.size * 0.86 }
  }

  absolute(spot: Spot) {
    return { x: spot.x * this.stage.width, y: spot.y * this.stage.height, w: spot.w * this.stage.width, h: spot.h * this.stage.height }
  }

  // Measure the destination before the visible play changes. A second card
  // lands beside the first, while a fresh use returns to the centre.
  landing(cue: BattleCue) {
    const slot = box(this.anchors.getCenter(cue), this.host)
    return slot ? this.absolute(slot) : this.center
  }

  receive(seat: number) {
    if (seat !== this.anchors.getViewerSeat?.()) return this.seat(seat)
    const hand = this.anchors.getHand()
    const area = box(hand, this.host)
    if (!area) return this.seat(seat)
    const end = box(hand?.querySelector<HTMLElement>('[data-card-id]:last-child') ?? null, this.host)
    const x = end ? Math.min(end.x + end.w, area.x + area.w / 2 - end.w / 2) : area.x
    return this.absolute({ ...area, x })
  }

  seat(id: number) {
    const cached = this.seats.get(id)
    if (cached) return cached
    const actor = id >= 0 ? this.anchors.getSeat(id) : null
    // Keep sparks on the artwork, not its caption. Measure the clipping frame
    // because the portrait itself is moving during recoil and dodges.
    const b = box(actor?.querySelector('[data-fx-portrait]')?.parentElement ?? actor, this.host)
    const spot = b ? this.absolute(b) : this.center
    this.seats.set(id, spot)
    return spot
  }

  shift(seat: number, x: number, y: number) {
    const portrait = this.anchors.getSeat(seat)?.querySelector<HTMLElement>('[data-fx-portrait]')
    if (portrait) this.shifts.set(portrait, `${x.toFixed(2)}px ${y.toFixed(2)}px`)
  }
}
