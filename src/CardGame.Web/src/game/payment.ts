import type { PendingDecision, PromptChoice, RoomView } from './protocol.ts'

export interface PaymentEditor {
  kind:'payment'
  scope:string
  key:string
  selected:number[]
  previous:number[]
  allowed?:number[]
  minimum:number
  maximum:number
  picks:Map<number,string>
  undo:Map<number,string>
  finish?:string
  reset?:string
  other:string[]
  clearing?:boolean
}

function finish(c: PromptChoice) {
  const p = c.parameters
  if (p['owned-selection-role'] === 'finish') return true
  if (c.cards.length || c.targets.length || c.contentIds?.length) return false
  return p['program-action'] === 'finish-owned-cards' ||
    (p['program-action'] === 'prep-discard-ending' && p['prep-discard-step'] === 'finish') ||
    (p['program-action'] === 'public-pile-preparation' && p['pile-action'] === 'finish') ||
    (p['program-action'] === 'game-domain' && p['domain-action'] === 'store-finish')
}

function numbers(value?: string) {
  return value?.split(',').filter(n => /^\d+$/.test(n)).map(Number)
}

/** Some commands collect cards across a succession of native prompts.
 * Recognize the collector by its published scope, never by its Chinese text. */
export function paymentEditor(view: RoomView, prompt: PendingDecision): PaymentEditor | null {
  if (!prompt.skillPrompt || !prompt.choices.length || prompt.kind !== 'ProgramTrigger') return null
  const tagged = prompt.choices.find(c => ['pick','unpick','finish','reset'].includes(c.parameters['owned-selection-role']))
  const anchor = tagged ?? prompt.choices.find(c => c.cards.length === 1) ?? prompt.choices.find(finish)
  if (!anchor) return null
  const a = anchor.parameters
  const frame = tagged ? a['owned-selection-frame'] : a['frame-id']
  const stage = tagged ? a['owned-selection-stage'] : a['result-bind']
  if (!frame || (!tagged && !a['program-action'])) return null
  const scope = JSON.stringify([view.room.id,view.viewerSeat,prompt.skillPrompt.skillId,'payment',frame,stage])
  const maximum = prompt.requiredCardCount ?? 0
  const minimum = prompt.minimumCardCount ?? maximum
  if (!tagged && maximum === 0 && !prompt.choices.some(finish)) return null
  const plan: PaymentEditor = {
    kind:'payment', scope, key:JSON.stringify([scope,prompt.revision,prompt.promptId.value]),
    selected:[], previous:[], minimum, maximum, picks:new Map(), undo:new Map(), other:[],
  }
  const self = view.game!.players.find(p => p.seat === view.viewerSeat)!
  const ownerIds = new Set([...self.hand,...self.equipment].map(c => c.id))
  const borrowed = a['program-action'] === 'private-hand-take'
  if (borrowed) for (const c of view.game!.privateRevealedCards ?? []) ownerIds.add(c.id)

  for (const choice of prompt.choices) {
    const p = choice.parameters
    const role = p['owned-selection-role']
    const id = 'choice:' + choice.id.value
    const card = choice.cards[0]
    if (tagged && role && (p['owned-selection-frame'] !== frame || p['owned-selection-stage'] !== stage)) return null
    if (p['owned-selection-selected'] != null) plan.previous = numbers(p['owned-selection-selected']) ?? []
    plan.allowed ??= numbers(p['owned-selection-counts'])
    if (finish(choice)) plan.finish = id
    else if (role === 'reset') plan.reset = id
    else if (role === 'unpick' && choice.cards.length === 1) plan.undo.set(card,id)
    else if (role === 'pick' || (!tagged && choice.cards.length && p['program-action'] === a['program-action'])) {
      if (choice.cards.length !== 1 || !ownerIds.has(card) || plan.picks.has(card) ||
          (!tagged && !borrowed && (choice.targets.length || choice.contentIds?.length))) return null
      plan.picks.set(card,id)
    } else if (!tagged && (choice.cards.length || !view.actions.some(x => x.id === id && x.isDecline))) return null
    else plan.other.push(id)
  }
  plan.previous = [...new Set([...plan.previous,...plan.undo.keys()])]
  return plan.picks.size || plan.undo.size || plan.finish || plan.reset ? plan : null
}

export function paymentStep(plan: PaymentEditor, active: PaymentEditor) {
  if (plan.clearing) {
    if (!active.previous.length || active.previous.length !== plan.previous.length) return null
    const actionId = active.reset ?? active.undo.values().next().value
    const remaining = !active.reset && active.previous.length > 1 ? {...plan,previous:plan.previous.slice(1)} : null
    return actionId ? {actionId,remaining} : null
  }
  const [card,...rest] = plan.selected
  if (active.maximum !== plan.maximum || plan.selected.length > active.maximum ||
      plan.selected.length < active.minimum || (active.allowed && !active.allowed.includes(plan.selected.length))) return null
  const actionId = card == null ? active.finish : active.picks.get(card)
  const remaining = card == null ? null : {...plan,selected:rest,maximum:active.maximum-1}
  return actionId ? {actionId,remaining} : null
}
