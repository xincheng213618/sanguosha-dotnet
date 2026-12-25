import type { GameSnapshot, LanAction, PendingDecision, PlayerSnapshot, PromptChoice, RoomView } from './protocol.ts'
import { containsAll, unique, type Material } from './materials.ts'

export const jinzhiSkill = 'wushuang:skill-3252'

// Responses publish one complete choice per legal pair. Only move those
// choices to the weapon if both the equipment and its materials are present.
export function responseSpear(prompt: PendingDecision | null, actions: LanAction[], me: PlayerSnapshot | undefined,
  materials: ReadonlyMap<number,Material>) {
  if (!me || prompt?.kind !== 'RespondSlash') return
  const weapon = me.equipment.find(c => c.kind === 'ZhangbaSerpentSpear')
  if (!weapon) return
  // Some published pairs include a visible Wooden Ox card instead of a hand card.
  const pairs = new Map(prompt.choices.filter(c => c.parameters.response === 'zhangba-slash' &&
    c.parameters.equipment === weapon.kind && c.cards.length === 2 && c.cards[0] !== c.cards[1] &&
    c.cards.every(id => materials.has(id))).map(c => ['choice:' + c.id.value,c.cards]))
  const ids = new Set<string>()
  for (const a of actions) {
    const pair = pairs.get(a.id)
    if (pair && a.kind === 'Choice' && !a.isDecline && !a.maxCards && !a.maxTargets &&
        a.fixedCardIds.length === 2 && containsAll(a.fixedCardIds,pair)) ids.add(a.id)
  }
  if (ids.size) return {cardId:weapon.id, ids}
}

/** The public count defines the backs. A revealed card, granted hand or local sort
 * order must never be used to infer which card is at a particular position. */
export function handSlotCount(game: GameSnapshot | null, action: LanAction | null) {
  if (!game || !action || action.deferTargetHand || action.targetCardId != null || action.fixedTargetSeats.length !== 1 ||
      (action.kind !== 'Snatch' && action.kind !== 'Dismantlement')) return 0
  return game.players.find(p => p.seat === action.fixedTargetSeats[0])?.handCount ?? 0
}

/** A native action already binds all payment IDs to one output. Gather legal
 * prefixes from those sets instead of classifying colors on the printed face. */
export function jinzhiChoices(actions: LanAction[], skillId: string | undefined, cards:number[]) {
  const entries = actions.filter(a => a.kind === 'UseProgramSkill' && a.skillId === jinzhiSkill)
  const count = entries[0]?.minCards
  if (!count || !entries.every(a => a.playedCardKind && a.minCards === count &&
    a.maxCards === count && a.cardIds?.length === count)) return null
  const active = skillId === jinzhiSkill
  const matching = active ? entries.filter(a => containsAll(a.cardIds!,cards)) : []
  return {
    active, count, first:entries[0],
    options:cards.length === count ? matching : [],
    available:unique(matching.flatMap(a => a.cardIds!)),
  }
}

/** A numbered slot is a handle, never an index into a hand (even our own). */
export function hiddenSlot(choice?: PromptChoice) {
  if (!choice || choice.cards.length) return null
  const p = choice.parameters
  const keys = ['slot-index', 'hand-slot', 'slot']
  if (p['program-action'] === 'qizheng' && p.branch === 'hand') keys.push('value')
  for (const key of keys) if (/^\d+$/.test(p[key])) return Number(p[key])
  return null
}

const cardNameKeys = ['recorded-kind', 'card-name', 'played-kind', 'card-kind', 'kind']

// Some choices name the owner of a card, not a recipient. A portrait must
// never silently answer a slot, declaration or content chooser for the user.
export function needsChoiceButton(choice: PromptChoice) {
  if (choice.parameters.action === 'ice-sword-discard') return true
  if (hiddenSlot(choice) != null || choice.contentIds?.length) return true
  return !choice.cards.length && (cardNameKeys.some(key => !!choice.parameters[key]) ||
    choice.parameters['card-owner-seat'] != null || choice.parameters['source-zone'] != null)
}

// Ordinary plays publish two complete commands for the same physical Slash.
// Only delay a choice if both variants share the exact ordered targets. Never
// manufacture a conversion or infer the weapon from the localized caption.
export function fanVariants(view: RoomView, options: LanAction[]) {
  if (view.game?.pendingDecision?.kind !== 'PlayCard' || options.length !== 2) return
  const me = view.game.players.find(p => p.seat === view.viewerSeat)
  if (!me?.equipment.some(c => c.kind === 'ZhuqueFan')) return
  const fire = options.find(a => a.playedCardKind === 'FireSlash')
  const normal = options.find(a => !a.playedCardKind || a.playedCardKind === 'Slash')
  if (!fire || !normal || !options.every(a => a.kind === 'Slash' && !a.skillId &&
      a.fixedCardIds.length === 1 && a.fixedCardIds[0] === normal.fixedCardIds[0] &&
      a.fixedTargetSeats.length > 0 && a.fixedTargetSeats.length === normal.fixedTargetSeats.length &&
      a.fixedTargetSeats.every((seat,i) => seat === normal.fixedTargetSeats[i]))) return
  if (me.hand.some(c => c.id === normal.fixedCardIds[0] && c.kind === 'Slash')) return {fire,normal}
}

export function cardNameChoice(choice: PromptChoice | undefined, names: ReadonlyMap<string, unknown>) {
  if (!choice || choice.cards.length || choice.contentIds?.length || hiddenSlot(choice) != null) return null
  for (const key of cardNameKeys) {
    const value = choice.parameters[key]
    if (names.has(value)) return value
  }
  return null
}

/** A lock preselects a card in the normal play draft. It never submits it or
 * replaces a different choice in an explicit skill/equipment payment. */
export function forcedPlayCard(view: RoomView, prompt: PendingDecision | null) {
  const lock = prompt?.forcedHandSelection
  if (prompt?.kind !== 'PlayCard' || !lock || lock.remainingUses <= 0) return null
  const owner = view.game?.players.find(p => p.seat === view.viewerSeat)
  return owner?.hand.find(c => c.id === lock.cardId) ?? null
}

export interface StagedPayment {
  frameKey: string
  toggles: Map<number, LanAction>
  selectedCards: number[]
  selectedOptions: Set<string>
  options: LanAction[]
  pay?: LanAction
  undo?: LanAction
  count: number
}

// 壮誓 toggles are real answers on one skill frame. A refresh can occur after
// any of them. Reflect only the latest selection published by the server.
export function stagedPayment(view: RoomView, prompt: PendingDecision | null, actions: LanAction[]): StagedPayment | null {
  if (prompt?.kind !== 'ProgramTrigger' || prompt.skillPrompt?.skillId !== 'mobile:shi-zhuangshi') return null
  const frame = prompt.choices[0]?.parameters['frame-id']
  if (!frame) return null

  const staged: StagedPayment = {
    frameKey: JSON.stringify([view.room.id, view.viewerSeat, prompt.skillPrompt.skillId, frame]),
    toggles: new Map(), selectedCards: [], selectedOptions: new Set(), options: [], count: 0,
  }
  const byId = new Map(actions.map(a => [a.id, a]))
  let paidHp = false
  let zeroHp: LanAction | undefined
  for (const choice of prompt.choices) {
    const {parameters, cards} = choice
    const action = byId.get('choice:' + choice.id.value)
    if (!action || parameters['program-action'] !== 'mobile-shi-wei-yan' || parameters['frame-id'] !== frame) return null
    const selected = parameters.selected === 'true'
    if (parameters.branch === 'pay') {
      staged.pay = action
    } else if (cards.length === 1 && parameters.branch === 'card-' + cards[0]) {
      staged.toggles.set(cards[0], action)
      if (selected) staged.selectedCards.push(cards[0])
    } else {
      staged.options.push(action)
      if (selected) staged.selectedOptions.add(action.id)
      if (parameters.branch === 'hp-0') zeroHp = action
      else if (selected && parameters.branch?.startsWith('hp-')) paidHp = true
    }
  }
  staged.count = staged.selectedCards.length + Number(paidHp)
  staged.undo = staged.toggles.get(staged.selectedCards[0]) ?? (paidHp ? zeroHp : undefined)
  return staged
}
