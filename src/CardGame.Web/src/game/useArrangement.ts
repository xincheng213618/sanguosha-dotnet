import { useEffect, useMemo, useRef, useState } from 'react'
import type { DecisionState } from './decision.ts'
import type { RoomView } from './protocol.ts'
import { movableReserve, moveReserve } from './reserve.ts'
import {
  arrangementStep, availableDeliveryCards, eligibleDestinations, exchangeOptions, initialArrangement,
  pickExchange, selectDeliveryCard, type Arrangement,
} from './arrangement.ts'

/** A short chain of explicit player choices. Pause and discard the unsent
 * suffix whenever a child prompt, disconnection, rejection or new scope wins. */
export function useArrangement(view: RoomView, state: DecisionState, send: (id: string) => void) {
  const [draft, edit] = useState<Arrangement>()
  const pending = useRef<{revision: number; remaining: Arrangement} | null>(null)
  const {disabled, prompt, materials} = state
  const live = useMemo(() => initialArrangement(view,prompt,state.zonePicker),[view,prompt,state.zonePicker])
  const next = draft && draft.key === live?.key ? draft : live
  const active = next?.kind === 'delivery' && !next.cards.every(id => materials.has(id)) ? null : next
  const focus = active?.kind === 'focus' ? active : null
  const delivery = active?.kind === 'delivery' ? active : null
  const payment = active?.kind === 'payment' ? active : null
  const exchange = active?.kind === 'exchange' ? active : null
  const reserve = active?.kind === 'reserve' ? active : null
  const eligible = delivery ? eligibleDestinations(delivery) : []
  const target = eligible.find(d => d.value === delivery?.target)
  const cards = reserve ? movableReserve(reserve) : exchange ? exchangeOptions(exchange) : delivery ? availableDeliveryCards(delivery) : payment ? [
    ...(payment.selected.length === payment.maximum ? payment.selected : payment.picks.keys()),
    ...payment.undo.keys(),
  ] : []

  function execute(plan: Arrangement) {
    if (disabled || !prompt) return
    const step = arrangementStep(plan,live,prompt)
    if (!step || !state.actions.some(a => a.id === step.actionId)) return
    pending.current = step.remaining && {revision:prompt.revision, remaining:step.remaining}
    send(step.actionId)
  }
  useEffect(() => {
    const queue = pending.current
    if (disabled || !queue) return
    pending.current = null
    if (active?.scope === queue.remaining.scope && prompt?.revision !== queue.revision) execute(queue.remaining)
  })
  function chooseDestination(value: string) {
    if (!delivery || disabled || !eligible.some(d => d.value === value)) return
    edit({...delivery,target:delivery.target === value ? undefined : value})
  }

  return {
    active,
    ready:!disabled && !!active && !!arrangementStep(active,live,prompt),
    edit,
    eligible,
    cards,
    selected:reserve ? [...reserve.selectedHand,...reserve.selectedStars] :
      exchange?.selected ?? delivery?.selected ?? (payment ? [...payment.previous,...payment.selected] : []),
    seats:focus?.seats ?? eligible.flatMap(d => d.seat != null && eligible.filter(e => e.seat === d.seat).length === 1 ? [d.seat] : []),
    selectedSeats:focus?.target != null ? [focus.target] : target?.seat != null ? [target.seat] : [],
    chooseDestination,
    chooseSeat: (seat: number) => {
      if (focus && !disabled && focus.seats.includes(seat))
        return edit({...focus,target:focus.target === seat ? undefined : seat})
      const possible = eligible.filter(d => d.seat === seat)
      if (possible.length === 1) chooseDestination(possible[0].value)
    },
    chooseCard: (id: number) => {
      if (disabled || !cards.includes(id)) return
      if (reserve) return edit(moveReserve(reserve,id))
      if (exchange) return edit(pickExchange(exchange,id))
      if (delivery) return edit(selectDeliveryCard(delivery,id))
      if (!payment) return
      const undo = payment.undo.get(id)
      if (undo) return send(undo)
      edit({...payment, selected:payment.selected.includes(id)
        ? payment.selected.filter(c => c !== id) : [...payment.selected,id]})
    },
    selectAll: () => {
      if (!delivery || disabled) return
      const group = target ?? eligible[0]
      if (group) edit({...delivery,selected:group.cards.slice(0,delivery.maximum)})
    },
    confirm: () => { if (active) execute(active) },
    clear: () => {
      pending.current = null
      edit(undefined)
      if (payment?.previous.length) execute({...payment,clearing:true})
    },
  }
}
