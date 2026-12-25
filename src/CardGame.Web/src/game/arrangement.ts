import { containsAll, startsWith, unique } from './materials.ts'
import { displaySeat } from './board.ts'
import { paymentEditor, paymentStep, type PaymentEditor } from './payment.ts'
import { reserveEditor, reserveStep, type ReserveEditor } from './reserve.ts'
import type { PendingDecision, PromptChoice, RoomView } from './protocol.ts'
import { targetPickKey, type TargetCardPicker } from './targetCards.ts'

type Row = 'top' | 'bottom'
interface Editor {
  key: string
  scope: string
}
export interface StackEditor extends Editor {
  kind: 'stack'
  top: number[]
  bottom: number[]
  locked: {top: number; bottom: number}
  bottomOnly: boolean
  requiredTop: number | null
  choosingBottom: boolean
  selected?: number
}
export interface DeliveryEditor extends Editor {
  kind: 'delivery'
  cards: number[]
  selected: number[]
  maximum: number
  destinations: {value: string; name: string; seat?: number; cards: number[]}[]
  target?: string
  other: string[]
}
export interface ExchangeEditor extends Editor {
  kind: 'exchange'
  hand: number[]
  top: number[]
  seatNumber: number
  selected: number[]
  triples: number[][]
  finish?: string
}
export interface EnhancementEditor extends Editor {
  kind:'enhance'
  options:{label:string; bit:number}[]
  selected:number[]
  maximum:number
  finish?:string
}
interface FocusEditor extends Editor {
  kind:'focus'
  seats:number[]
  target?:number
  offer?:{activate:string; skip:string}
}
interface TakeEditor extends Editor {
  kind:'take'
  index:number
  choices:Map<string,string>
  selected:string[]
}
export type Arrangement = FocusEditor | StackEditor | DeliveryEditor | PaymentEditor | ExchangeEditor | ReserveEditor | EnhancementEditor | TakeEditor

// Same values as CurrentCardEnhancement. The outgoing action is always the
// exact combination handle offered by the server, never a client-built mask.
const bits:Record<string,number> = {ExtraTarget:1,IgnoreArmor:2,Uncancelable:4,DrawAfterDamage:8}

const equal = (a: number[], b: number[]) => a.length === b.length && startsWith(a,b)
const choiceId = (p: PromptChoice) => 'choice:' + p.id.value

/** Use a local draft until confirmation. Server-owned prefixes are immutable.
 * Every subsequent answer must refer to the same frame, role and occurrence. */
export function initialArrangement(view: RoomView, prompt: PendingDecision | null, picker?: TargetCardPicker): Arrangement | null {
  if (!prompt || prompt.playerSeat !== view.viewerSeat) return null
  const reserve = reserveEditor(view,prompt)
  if (reserve) return reserve
  const bound = (occurrence: string) => {
    const scope = JSON.stringify([view.room.id, view.viewerSeat, prompt.kind, prompt.skillPrompt?.skillId, occurrence])
    return {scope, key: JSON.stringify([scope, prompt.promptId.value, prompt.revision])}
  }
  const first = prompt.choices[0]?.parameters
  if (picker && first?.['program-action'] === 'take-other-card' && first['frame-id'] &&
      first['selection-count'] === '2' && ['0','1'].includes(first['selection-index'])) {
    const index = Number(first['selection-index'])
    const choices = new Map(picker.zones.flatMap(z => z.cards.map(p => [targetPickKey(p),p.action.id] as const)))
    if (choices.size === prompt.choices.length && choices.size >= 2 - index)
      return {...bound('take/' + first['frame-id'] + '/' + first['card-owner-seat']),kind:'take',index,choices,selected:[]}
  }
  // The mobile edition's start-of-phase designation is independent of its
  // hand conversion. Defer accepting this optional trigger until a player
  // explicitly confirms a portrait. Never infer a hidden lord from a seat.
  if (prompt.kind === 'ProgramTrigger' && prompt.skillPrompt?.skillId === 'mou-mobile:wusheng' &&
      view.game?.currentSeat === view.viewerSeat && prompt.choices.length && prompt.choices.length === view.actions.length &&
      prompt.choices.every(c => !c.cards.length && !c.contentIds.length &&
        view.actions.some(a => a.kind === 'Choice' && a.id === choiceId(c)))) {
    const offered = prompt.choices.length === 2 && prompt.choices.every(c =>
      !c.targets.length && c.parameters['binding-id'] === 'focus' &&
      c.parameters['skill-id'] === prompt.skillPrompt!.skillId && !!c.parameters['skill-instance-id'] &&
      c.parameters['skill-instance-id'] === prompt.choices[0].parameters['skill-instance-id'])
    const accept = prompt.choices.find(c => c.parameters['program-action'] === 'activate')
    const skip = prompt.choices.find(c => c.parameters['program-action'] === 'skip')
    const scope = (offset:number) => bound('focus/' + (prompt.revision + offset) + '/' + (prompt.promptId.value + offset))
    if (offered && accept && skip) {
      const seats = view.game.players.filter(p => p.isAlive && p.seat !== view.viewerSeat && p.role !== 'Lord').map(p => p.seat)
      if (seats.length) return {...scope(1),kind:'focus',seats,offer:{activate:choiceId(accept),skip:choiceId(skip)}}
    }
    if (prompt.choices.every(c => c.targets.length === 1 && c.parameters['program-action'] === 'select-target' &&
        c.parameters['target-kind'] === 'OtherLivingNonLord' && c.parameters['frame-id'] &&
        c.parameters['frame-id'] === prompt.choices[0].parameters['frame-id'])) {
      const seats = prompt.choices.map(c => c.targets[0])
      if (new Set(seats).size === seats.length) return {...scope(0),kind:'focus',seats}
    }
  }
  const enhance = prompt.choices.find(c => c.parameters['program-action'] === 'current-card-enhancement' &&
    c.parameters['enhancement-option'] === 'confirm')
  if (enhance) {
    const frame = enhance.parameters['frame-id']
    const maximum = Number(enhance.parameters['maximum-options'])
    const finish = prompt.choices.find(c => c.parameters['enhancement-option'] === 'finish')
    if (!frame || !Number.isInteger(maximum) || maximum < 1 ||
        prompt.choices.some(c => c.parameters['program-action'] !== 'current-card-enhancement' ||
          c.parameters['frame-id'] !== frame || (!['confirm','finish'].includes(c.parameters['enhancement-option']) &&
            !bits[c.parameters['enhancement-option']]))) return null
    const options = prompt.choices.flatMap(c => {
      const bit = bits[c.parameters['enhancement-option']]
      return bit ? [{label:c.description,bit}] : []
    })
    if (options.length) return {...bound('enhance/' + frame),kind:'enhance',options,maximum,selected:[],
      finish:finish && choiceId(finish)}
  }
  const option = prompt.choices.find(c => ['guanxu-exchange','guanxu-discard'].includes(c.parameters.option))?.parameters.option
  if (option && prompt.isPrivate) {
    const swap = option === 'guanxu-exchange'
    const choices = prompt.choices.filter(c => c.parameters.option === option)
    const finish = prompt.choices.find(c => c.parameters.option === 'finish')
    const seat = choices[0].targets[0]
    const frame = choices[0].parameters['frame-id']
    const offered = new Set(view.actions.map(a => a.id))
    // The published tuples identify the original rows, including duplicate
    // names. Only faces privately exposed to this viewer can be previewed.
    const faces = new Set(view.game?.privateRevealedCards?.map(c => c.id))
    if (seat == null || !frame || prompt.choices.length !== choices.length + Number(!!finish) ||
        prompt.choices.some(c => c.parameters['program-action'] !== 'wushuang-original' ||
          c.parameters['frame-id'] !== frame || !offered.has(choiceId(c))) ||
        choices.some(c => !equal(c.targets,[seat]) || c.cards.length !== (swap ? 2 : 3) ||
          c.cards.some(id => !faces.has(id)))) return null
    const top = swap ? unique(choices.map(c => c.cards[1])) : []
    const hand = swap ? unique(choices.map(c => c.cards[0])) : [...faces]
    return {
      ...bound(frame + '/' + option), kind:'exchange', hand, top, selected:[],
      seatNumber:displaySeat(seat,view.game?.tableOrder),
      triples:swap ? [] : choices.map(c => c.cards), finish:finish && choiceId(finish),
    }
  }
  const stack = prompt.deckReorder
  if (stack?.frameId != null) {
    const used = new Set([...stack.topCardIds,...stack.bottomCardIds])
    const fresh = stack.cards.map(c => c.id).filter(id => !used.has(id))
    const fixed = stack.requiredTopCount
    const count = stack.choosingBottom || stack.bottomOnly ? 0 :
      fixed != null ? Math.max(fixed - stack.topCardIds.length, 0) : fresh.length
    return {
      ...bound('deck:' + stack.frameId), kind:'stack',
      top:[...stack.topCardIds,...fresh.slice(0,count)], bottom:[...stack.bottomCardIds,...fresh.slice(count)],
      bottomOnly:!!stack.bottomOnly, requiredTop:fixed ?? null, choosingBottom:stack.choosingBottom,
      locked:{top:stack.topCardIds.length,bottom:stack.bottomCardIds.length},
    }
  }
  const choices = prompt.choices.filter(c => c.cards.length === 1 && c.parameters['distribution-target'])
  const scope = choices[0]?.parameters['distribution-scope']
  if (!scope || choices.some(c => c.parameters['distribution-scope'] !== scope)) return paymentEditor(view,prompt)
  const cards = [...new Set(choices.map(c => c.cards[0]))]
  const maximum = Math.min(cards.length,Number(choices[0].parameters['distribution-limit']))
  if (!Number.isInteger(maximum) || maximum < 1) return null
  const destinations: DeliveryEditor['destinations'] = []
  for (const choice of choices) {
    const value = choice.parameters['distribution-target']
    const existing = destinations.find(target => target.value === value)
    if (existing) existing.cards.push(choice.cards[0])
    else destinations.push({value, name:choice.parameters['distribution-label'] ?? choice.description,
      cards:[choice.cards[0]],seat:choice.targets.length === 1 ? choice.targets[0] : undefined})
  }
  return {
    ...bound('distribution:' + scope), kind:'delivery', cards, maximum, selected:[], destinations,
    other:prompt.choices.filter(c => !choices.includes(c)).map(choiceId),
  }
}

export function moveCard(plan: StackEditor, card: number, row: Row, index: number): StackEditor {
  const from = plan.top.includes(card) ? 'top' : 'bottom'
  if (plan[from].indexOf(card) < plan.locked[from] || index < plan.locked[row] ||
      (row === 'top' && (plan.choosingBottom || plan.bottomOnly))) return plan
  const next = {...plan, top:[...plan.top], bottom:[...plan.bottom], selected:card}
  next[from].splice(next[from].indexOf(card),1)
  next[row].splice(index,0,card)
  return next
}

export function eligibleDestinations(plan: DeliveryEditor) {
  return plan.destinations.filter(d => plan.selected.every(id => d.cards.includes(id)))
}

export function availableDeliveryCards(plan: DeliveryEditor) {
  if (plan.selected.length >= plan.maximum) return plan.selected
  const destinations = eligibleDestinations(plan)
  return plan.cards.filter(id => destinations.some(d => (!plan.target || d.value === plan.target) && d.cards.includes(id)))
}

export function selectDeliveryCard(plan: DeliveryEditor, id: number): DeliveryEditor {
  if (plan.selected.includes(id)) return {...plan,selected:plan.selected.filter(c => c !== id)}
  if (!availableDeliveryCards(plan).includes(id)) return plan
  return {...plan,selected:[...plan.selected,id]}
}

export function exchangeOptions(plan:ExchangeEditor) {
  if (plan.top.length) return [...plan.top,...plan.hand]
  // The engine accounts for suit changes and non-discardable cards.
  return unique(plan.triples.filter(t => containsAll(t,plan.selected)).flat())
}

export function pickExchange(plan:ExchangeEditor, id:number):ExchangeEditor {
  if (plan.selected.includes(id)) return {...plan,selected:plan.selected.filter(c => c !== id)}
  if (!exchangeOptions(plan).includes(id)) return plan
  if (!plan.top.length) return {...plan,selected:[...plan.selected,id]}
  const opposite = plan.top.includes(id) ? plan.hand : plan.top
  return {...plan,selected:[...plan.selected.filter(c => opposite.includes(c)),id]}
}

/** Find one published choice for the current prompt. Never replay a stale
 * action ID: the same user confirmation can cross several native answers. */
export function arrangementStep(plan: Arrangement, active: Arrangement | null, prompt: PendingDecision | null) {
  if (!active || plan.scope !== active.scope || !prompt) return null
  if (plan.kind === 'payment' && active.kind === 'payment') return paymentStep(plan,active)
  if (plan.kind === 'reserve' && active.kind === 'reserve') return reserveStep(plan,active,prompt)
  let choice: PromptChoice | undefined
  let remaining: Arrangement | null = null
  if (plan.kind === 'take' && active.kind === 'take') {
    const [first,second] = plan.selected
    if (plan.index !== active.index || plan.selected.length !== 2 || !first || !second || first === second) return null
    // An interrupted chain or a changed offer cannot turn an old choice into a new one.
    if (active.index === 0) {
      if (plan.key !== active.key || !active.choices.has(second)) return null
      remaining = {...plan,index:1}
    } else if (active.choices.has(first) || active.choices.size !== plan.choices.size - 1 ||
        [...active.choices.keys()].some(key => !plan.choices.has(key))) return null
    const actionId = active.choices.get(plan.selected[active.index])
    return actionId ? {actionId,remaining} : null
  } else if (plan.kind === 'focus' && active.kind === 'focus') {
    if (plan.target == null || !active.seats.includes(plan.target)) return null
    if (active.offer) {
      if (plan.key !== active.key || !plan.offer) return null
      return {actionId:active.offer.activate, remaining:plan}
    }
    choice = prompt.choices.find(c => c.targets[0] === plan.target)
  } else if (plan.kind === 'enhance' && active.kind === 'enhance' && plan.key === active.key) {
    if (!plan.selected.length || plan.selected.length > active.maximum) return null
    const flags = plan.selected.reduce((mask,bit) => mask | bit,0)
    choice = prompt.choices.find(c => c.parameters['enhancement-option'] === 'confirm' &&
      Number(c.parameters['enhancement-selection']) === flags)
  } else if (plan.kind === 'exchange' && active.kind === 'exchange' && plan.key === active.key) {
    const option = active.top.length ? 'guanxu-exchange' : 'guanxu-discard'
    choice = prompt.choices.find(c => c.parameters.option === option &&
      c.cards.length === plan.selected.length && containsAll(plan.selected,c.cards))
  } else if (plan.kind === 'delivery' && active.kind === 'delivery') {
    const [id,...rest] = plan.selected
    if (id == null || !plan.target || plan.selected.length > active.maximum) return null
    const destination = active.destinations.find(d => d.value === plan.target)
    if (!destination || plan.selected.some(c => !destination.cards.includes(c))) return null
    choice = prompt.choices.find(c => c.parameters['distribution-target'] === plan.target && equal(c.cards,[id]))
    if (rest.length) remaining = {...plan,selected:rest}
  } else if (plan.kind === 'stack' && active.kind === 'stack') {
    const order = prompt.deckReorder!
    if (!startsWith(plan.top,order.topCardIds) || !startsWith(plan.bottom,order.bottomCardIds) ||
        (active.requiredTop != null && plan.top.length !== active.requiredTop)) return null
    const top = plan.top[order.topCardIds.length]
    const bottom = plan.bottom[order.bottomCardIds.length]
    if (order.bottomOnly) {
      choice = prompt.choices.find(c => c.parameters['program-action'] === 'order-bound-cards' && equal(c.cards,plan.bottom))
    } else {
      const action = top != null ? 'top' : order.choosingBottom ? 'bottom' : 'finish-top'
      const card = action === 'top' ? top : action === 'bottom' ? bottom : undefined
      choice = prompt.choices.find(c => c.parameters.action === action && equal(c.cards,card == null ? [] : [card]))
      const left = plan.top.length + plan.bottom.length - order.topCardIds.length - order.bottomCardIds.length
      if (left > 1 || action === 'finish-top') remaining = plan
    }
  }
  return choice ? {actionId:choiceId(choice), remaining} : null
}
