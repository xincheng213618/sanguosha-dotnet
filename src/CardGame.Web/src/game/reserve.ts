import { containsAll, startsWith } from './materials.ts'
import type { PendingDecision, RoomView } from './protocol.ts'

type Step = 'offered' | 'exchange-hand' | 'exchange-stars'
export interface ReserveEditor {
  kind:'reserve'
  key:string
  scope:string
  revision:number
  mode:Step
  hand:number[]
  stars:number[]
  selectedHand:number[]
  selectedStars:number[]
  fixedHand:number[]
  fixedStars:number[]
  limit:number
  skip?:string
}

const ids = (raw?:string) => raw?.split(',').filter(Boolean).map(Number) ?? []
const same = (a:number[], b:number[]) => a.length === b.length && startsWith(a,b)

/** Match the exchange operation only. The Happy edition's initial seven-card
 * deposit is a separate owned-card payment handled by its normal editor. */
export function reserveEditor(view: RoomView, prompt: PendingDecision):ReserveEditor | null {
  const game = view.game
  const skill = prompt.skillPrompt?.skillId
  if (!game || !skill || !['ol:qixing','mobile-god:qixing','happy:qixing'].includes(skill) ||
      prompt.kind !== 'ProgramTrigger' || !prompt.isPrivate || !prompt.choices.length) return null
  const actor = game.players.find(p => p.seat === view.viewerSeat)
  const stars = actor?.privateReserveCards?.map(c => c.id)
  const hand = actor?.hand.map(c => c.id)
  if (!stars?.length || !hand?.length) return null
  const offered = prompt.choices.find(c => c.parameters['program-action'] === 'activate')
  const skip = prompt.choices.find(c => c.parameters['program-action'] === 'skip')
  const params = prompt.choices[0].parameters
  const mode = offered ? 'offered' : params['reserve-mode']
  if (offered) {
    if (!skip || prompt.choices.length !== 2 ||
        !['initial-exchange','draw-exchange'].includes(offered.parameters['binding-id'])) return null
  } else if (prompt.choices.some(c => c.parameters['program-action'] !== 'private-reserve-choice' ||
    c.parameters['reserve-mode'] !== mode)) return null
  if (mode !== 'offered' && mode !== 'exchange-hand' && mode !== 'exchange-stars') return null
  const limit = offered ? Math.min(hand.length,stars.length) : Number(params['reserve-required'])
  const fixedHand = ids(params['reserve-selected-hand'])
  const fixedStars = ids(params['reserve-selected-stars'])
  if (!Number.isInteger(limit) || limit < 1 || limit > Math.min(hand.length,stars.length) ||
      !containsAll(hand,fixedHand) || !containsAll(stars,fixedStars)) return null
  const scope = JSON.stringify([view.room.id,view.viewerSeat,skill,game.currentSeat,game.turnNumber,game.phase,hand,stars])
  return {
    kind:'reserve',scope,key:JSON.stringify([scope,prompt.promptId.value,prompt.revision]),
    mode,limit,hand,stars,fixedHand,fixedStars,revision:prompt.revision,
    selectedHand:fixedHand,selectedStars:fixedStars,skip:skip && 'choice:' + skip.id.value,
  }
}

export function movableReserve(plan:ReserveEditor) {
  const hand = plan.mode === 'exchange-stars' ? [] : plan.hand.filter(id => !plan.fixedHand.includes(id) &&
    (plan.selectedHand.length < plan.limit || plan.selectedHand.includes(id)))
  const stars = plan.stars.filter(id => !plan.fixedStars.includes(id) &&
    (plan.selectedStars.length < plan.limit || plan.selectedStars.includes(id)))
  return [...hand,...stars]
}

export function moveReserve(plan:ReserveEditor,id:number):ReserveEditor {
  if (!movableReserve(plan).includes(id)) return plan
  const row = plan.hand.includes(id) ? 'selectedHand' : 'selectedStars'
  return {...plan,[row]:plan[row].includes(id) ? plan[row].filter(c => c !== id) : [...plan[row],id]}
}

/** Continue only across adjacent replies containing precisely the expected
 * native prefix. The final star may lead to another offer of the same skill. */
export function reserveStep(plan:ReserveEditor, live:ReserveEditor, prompt:PendingDecision) {
  if (plan.scope !== live.scope || plan.revision !== prompt.revision || plan.mode !== live.mode ||
      plan.limit !== live.limit || !same(plan.fixedHand,live.fixedHand) || !same(plan.fixedStars,live.fixedStars) ||
      !startsWith(plan.selectedHand,live.fixedHand) || !startsWith(plan.selectedStars,live.fixedStars) ||
      !plan.selectedHand.length || plan.selectedHand.length !== plan.selectedStars.length ||
      plan.selectedHand.length > live.limit || (live.mode === 'exchange-stars' && live.limit !== plan.selectedHand.length))
    return null
  const next: ReserveEditor = {...plan,revision:prompt.revision+1}
  if (live.mode === 'offered') {
    const activate = prompt.choices.find(c => c.parameters['program-action'] === 'activate')
    next.mode = 'exchange-hand'
    return activate ? {actionId:'choice:' + activate.id.value,remaining:next} : null
  }
  const hand = live.mode === 'exchange-hand'
  const id = hand ? plan.selectedHand[live.fixedHand.length] : plan.selectedStars[live.fixedStars.length]
  const choice = prompt.choices.find(c => id == null ? hand && c.parameters.finish === 'true' :
    c.cards.length === 1 && c.cards[0] === id)
  if (!choice) return null
  if (hand) {
    if (id != null) next.fixedHand = [...live.fixedHand,id]
    if (id == null || next.fixedHand.length === live.limit) {
      next.mode = 'exchange-stars'
      next.limit = next.fixedHand.length
    }
  } else next.fixedStars = [...live.fixedStars,id]
  return {actionId:'choice:' + choice.id.value,remaining:next.fixedStars.length === next.limit ? null : next}
}
