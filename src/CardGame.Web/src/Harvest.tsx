import { useLayoutEffect, useRef, useState, type CSSProperties } from 'react'
import { Wheat } from 'lucide-react'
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
  const [size, resize] = useState({width:0, height:0})
  const { slots, picker, pickup } = harvest
  const remaining = slots.filter(slot => slot.takenBy == null).length
  const choices = slots.map(slot => harvestAction(slot, picker, viewer, decision?.prompt, decision?.actions ?? []))
  const active = choices.some(Boolean) && !decision?.disabled
  const layout = harvestLayout(size.width, size.height, slots.length)
  const title = (seat: number) => {
    if (seat === viewer) return '你'
    const player = players.find(p => p.seat === seat)
    return player ? seatTitle(player, viewer, game?.tableOrder) : displaySeat(seat, game?.tableOrder) + '号位'
  }
  const status = active ? '请选择一张牌' : pickup ? title(pickup.seat) + ' 取牌' :
    picker != null ? title(picker) + (decision?.prompt?.kind === 'SelectHarvestCard' || !decision?.prompt
      ? ' 选牌中' : ' 结算中') : '亮牌中'

  useLayoutEffect(() => {
    const row = rack.current!
    const space = row.closest('.harvest')!
    const caption = row.previousElementSibling as HTMLElement
    const watch = new ResizeObserver(([entry]) => {
      const style = getComputedStyle(row)
      resize({
        width:entry.contentRect.width - 2 - 2 * parseFloat(style.paddingLeft),
        height:entry.contentRect.height - 2 - 2 * parseFloat(style.paddingTop) -
          (getComputedStyle(caption).position === 'absolute' ? 0 : caption.offsetHeight),
      })
    })
    watch.observe(space)
    return () => watch.disconnect()
  }, [])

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
    if (!effects || !row || !pickup || matchMedia('(prefers-reduced-motion: reduce)').matches) return
    const origin = row.querySelector<HTMLElement>('[data-harvest-card="' + pickup.id + '"] .card-face')
    const battle = row.closest('.battle')
    const destination = battle?.querySelector(pickup.seat === viewer
      ? '[data-fx-hand]' : '[data-fx-seat="' + pickup.seat + '"]')
    if (!origin || !destination || !origin.animate) return
    const from = origin.getBoundingClientRect(), to = destination.getBoundingClientRect()
    const dx = to.x + to.width / 2 - from.x - from.width / 2
    const dy = to.y + to.height / 2 - from.y - from.height / 2
    const face = origin.cloneNode(true) as HTMLElement
    face.setAttribute('aria-hidden', 'true')
    face.classList.add('harvest-flight')
    Object.assign(face.style, { left:from.x + 'px', top:from.y + 'px', width:from.width + 'px' })
    document.body.appendChild(face)
    const flight = face.animate([
      { transform:'translate(0,0) scale(1)', opacity:1 },
      { transform:'translate(' + dx * .22 + 'px,' + (dy * .22 - 15) + 'px) scale(1.06)', offset:.32, opacity:1 },
      { transform:'translate(' + dx + 'px,' + dy + 'px) scale(.42)', opacity:0 },
    ], { duration:365, easing:'cubic-bezier(.25,.68,.36,1)', fill:'forwards' })
    // Several owners can pick during the same animation batch. Completing a
    // later pick must not cancel the previous card half way across the table.
    flights.current.set(flight, face)
    flight.onfinish = () => { flights.current.delete(flight); face.remove() }
  }, [pickup, viewer, effects])

  return <section className={'harvest' + (active ? ' is-choosing' : '')} data-motion={effects}
    aria-label="五谷丰登选牌区">
    <div className="harvest-panel" data-fx-center>
      <div className="harvest-caption">
        <b><Wheat size={17}/>五谷丰登</b>
        <span aria-live="polite">{status}</span>
        <small aria-label={'剩余 ' + remaining + ' 张，共 ' + slots.length + ' 张'}>{remaining} / {slots.length}</small>
      </div>
      <div className="harvest-rack" ref={rack}>
        <div className="harvest-cards" key={harvest.key}
          style={{'--columns':layout.columns,'--face':layout.width + 'px'} as CSSProperties}>
          {slots.map(({card,takenBy}, index) => {
            const action = choices[index]
            const owner = takenBy != null ? title(takenBy) : undefined
            const description = cardLabel(card) + (owner ? '，' + owner + '已领取' : action ? '，点击领取' : '')
            return <button type="button" className={'harvest-slot' + (owner ? ' is-taken' : '')}
              key={card.id} data-harvest-card={card.id} data-harvest-owner={takenBy}
              title={description} aria-label={description} disabled={!active || !action}
              onClick={() => { if (active && action) decision?.submitAction(action) }}>
              <CardFace card={card}/>
              {owner && <span className="harvest-stamp">{owner}</span>}
            </button>
          })}
        </div>
      </div>
    </div>
  </section>
}
