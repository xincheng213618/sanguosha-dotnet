import { useLayoutEffect, useRef, useState, type CSSProperties } from 'react'
import { CardFace, cardLabel } from './BattleCards'
import { displaySeat, seatTitle } from './game/board'
import { harvestAction, harvestLayout, type HarvestState } from './game/harvest'
import type { GameSnapshot, PlayerSnapshot } from './game/protocol'
import type { Decision } from './game/useDecision'
import './harvest.css'

type HarvestProps = {
  harvest: HarvestState
  game?: GameSnapshot
  viewer: number
  players: PlayerSnapshot[]
  decision?: Decision
  effects?: boolean
}

export function Harvest({ harvest, game, viewer, players, decision, effects = true }: HarvestProps) {
  const rack = useRef<HTMLDivElement>(null)
  const flights = useRef(new Map<Animation, HTMLElement>())
  const lastPickup = useRef<HarvestState['pickup']>(undefined)
  const [size, resize] = useState({width:0, height:0, limit:126, reserve:0})
  const { slots, picker, pickup } = harvest
  const remaining = slots.filter(slot => slot.takenBy == null).length
  const choices = slots.map(slot => harvestAction(slot, picker, viewer, decision?.prompt, decision?.actions ?? []))
  const active = choices.some(Boolean) && !decision?.disabled
  const layout = harvestLayout(size.width, size.height, slots.length, size.limit)
  const seatNumber = (seat: number) => displaySeat(seat, game?.tableOrder) + '号位'
  const names = new Map(players.map(player => [player.seat, player.identityConcealed ? '' :
    seatTitle(player, viewer, game?.tableOrder).split(/[·（(]| \/ /)[0].trim()]))
  const title = (seat: number) => {
    if (seat === viewer) return '你'
    const name = names.get(seat)
    return name && !players.some(p => p.seat !== seat && names.get(p.seat) === name) ? name : seatNumber(seat)
  }
  const taken = pickup && slots.find(s => s.card.id === pickup.id)
  const status = active ? '请选择一张牌' : pickup && taken ? title(pickup.seat) + '获得【' + taken.card.displayName + '】' :
    picker != null && decision?.prompt?.kind === 'Nullification' ? '等待无懈可击' :
    picker != null && decision?.prompt && decision.prompt.kind !== 'SelectHarvestCard' ? '等待响应' :
    picker != null ? title(picker) + '选牌中' : '亮牌中'

  useLayoutEffect(() => {
    const row = rack.current!
    const space = row.closest<HTMLElement>('.harvest')!
    const controls = row.closest('.arena')?.querySelector('.instructions')
    const caption = row.previousElementSibling as HTMLElement
    let width = 0, height = 0, reserve = 0
    const watch = new ResizeObserver(() => {
      const style = getComputedStyle(row)
      // Nullification can be offered again before each pick. Keep room for
      // the controls until this draft ends, so the slots don't jump each time.
      if (width !== space.clientWidth || height !== space.clientHeight) reserve = 0
      width = space.clientWidth
      height = space.clientHeight
      if (controls) reserve = Math.max(reserve, Math.ceil(space.getBoundingClientRect().bottom -
        controls.getBoundingClientRect().top + 4))
      resize({
        width:width - 2 - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight),
        height:height - reserve - 2 - 2 * parseFloat(style.paddingTop) -
          (getComputedStyle(caption).position === 'absolute' ? 0 : caption.offsetHeight),
        limit:Math.max(90, Math.min(200, window.innerWidth * .09)),
        reserve,
      })
    })
    watch.observe(space)
    watch.observe(caption)
    if (controls) watch.observe(controls)
    return () => watch.disconnect()
  }, [harvest.key])

  // In a short, scrollable rack show the actual source of each transfer.
  // Once it is our turn, leave the user's scroll position alone if possible.
  useLayoutEffect(() => {
    const row = rack.current
    if (!row || row.scrollWidth <= row.clientWidth) return
    const box = row.getBoundingClientRect()
    const visible = (card: HTMLElement) => {
      const r = card.getBoundingClientRect()
      return r.left >= box.left && r.right <= box.right
    }
    const available = Array.from(row.querySelectorAll<HTMLElement>('button:enabled'))
    const focus = pickup ? row.querySelector<HTMLElement>('[data-harvest-card="' + pickup.id + '"]')
      : active && !available.some(visible) ? available[0] : null
    if (focus && !visible(focus)) {
      const r = focus.getBoundingClientRect()
      row.scrollLeft += r.left + r.width / 2 - box.left - box.width / 2
    }
  }, [active, pickup, layout.columns, layout.width])

  // A new public transfer is animated once. A restored snapshot contains the
  // same stamped slots, without replaying the historical transfers.
  useLayoutEffect(() => {
    const current = flights.current
    return () => {
      for (const [flight, face] of current) { flight.cancel(); face.remove() }
      current.clear()
    }
  }, [harvest.key, effects])
  useLayoutEffect(() => {
    const row = rack.current
    // Resuming a paused practice replay does not issue another pickup.
    if (pickup === lastPickup.current) return
    lastPickup.current = pickup
    if (!effects || !row || !pickup || matchMedia('(prefers-reduced-motion: reduce)').matches) return
    const origin = row.querySelector<HTMLElement>('[data-harvest-card="' + pickup.id + '"] .card-face')
    const battle = row.closest('.battle')
    const hand = battle?.querySelector('[data-fx-hand]')
    const own = pickup.seat === viewer
    const destination = own ? hand?.querySelector('[data-card-id="' + pickup.id + '"] .card-face') ?? hand
      : battle?.querySelector('[data-fx-seat="' + pickup.seat + '"] .face')
    if (!origin || !destination || !origin.animate) return
    const from = origin.getBoundingClientRect(), to = destination.getBoundingClientRect()
    if (!from.width || !to.width) return
    const handBox = own && hand?.getBoundingClientRect()
    const center = to.x + to.width / 2
    const dx = (handBox ? Math.max(handBox.left, Math.min(center, handBox.right)) : center) - from.x - from.width / 2
    const dy = to.y + to.height / 2 - from.y - from.height / 2
    const scale = own && destination !== hand ? Math.min(1.2, to.width / from.width) : .38
    const face = origin.cloneNode(true) as HTMLElement
    face.setAttribute('aria-hidden', 'true')
    face.classList.add('harvest-flight')
    Object.assign(face.style, { left:from.x + 'px', top:from.y + 'px', width:from.width + 'px' })
    document.body.appendChild(face)
    const flight = face.animate([
      { transform:'translate(0,0) scale(1)', opacity:1 },
      { transform:'translate(' + dx * .12 + 'px,' + (dy * .12 - 14) + 'px) scale(1.05)', offset:.23, opacity:1 },
      { transform:'translate(' + dx * .91 + 'px,' + (dy * .91 - 8) + 'px) scale(' + (scale + .08) + ')', offset:.82, opacity:.98 },
      { transform:'translate(' + dx + 'px,' + dy + 'px) scale(' + scale + ')', opacity:0 },
    ], { duration:330, easing:'ease-in-out', fill:'forwards' })
    // Several owners can pick during the same animation batch. Completing a
    // later pick must not cancel the previous card half way across the table.
    flights.current.set(flight, face)
    flight.onfinish = () => { flights.current.delete(flight); face.remove() }
  }, [pickup, viewer, effects])

  return <section className={'harvest' + (active ? ' is-choosing' : '')} data-motion={effects}
    style={{paddingBottom:size.reserve}} aria-label="五谷丰登选牌区">
    <div className="harvest-panel" data-fx-center>
      <div className="harvest-caption">
        <b>五谷丰登</b>
        <span aria-live="polite">{status}</span>
        <small aria-label={'剩余 ' + remaining + ' 张，共 ' + slots.length + ' 张'}>{remaining} / {slots.length}</small>
      </div>
      <div className="harvest-rack" ref={rack}>
        <div className="harvest-cards" key={harvest.key}
          style={{'--columns':layout.columns,'--face':layout.width + 'px'} as CSSProperties}>
          {slots.map(({card,takenBy}, index) => {
            const action = choices[index]
            const owner = takenBy != null ? title(takenBy) : undefined
            const stamp = owner && takenBy != null && owner.length * 11 > layout.width * .96 ? seatNumber(takenBy) : owner
            const description = cardLabel(card) + (owner ? '，' + owner + '已领取' : active && action ? '，点击领取' : '')
            return <button type="button" className={'harvest-slot' + (owner ? ' is-taken' : '')}
              key={card.id} data-harvest-card={card.id} data-harvest-owner={takenBy}
              title={description} aria-label={description} disabled={!active || !action}
              onClick={() => { if (active && action) decision?.submitAction(action) }}>
              <CardFace card={card}/>
              {stamp && <span className="harvest-stamp" data-new={pickup?.id === card.id}
                style={{'--letters':stamp.length} as CSSProperties}>{stamp}</span>}
            </button>
          })}
        </div>
      </div>
    </div>
  </section>
}
