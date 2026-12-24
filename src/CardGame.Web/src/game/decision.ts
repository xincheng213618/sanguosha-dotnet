import { cardPip, containsAll, materialIndex, startsWith, unique, validMaterials } from './materials.ts'
import type { Material } from './materials.ts'
import type { CardSnapshot, LanAction, PendingDecision, RoomInput, RoomView } from './protocol.ts'

export interface Draft {
  key: string
  actionId: string | null
  cards: number[]
  targets: number[]
}

export interface DeckOrder {
  top: CardSnapshot[]     // First element is the next card to draw.
  bottom: CardSnapshot[]  // First element is the bottommost card.
  choosingBottom: boolean
  finishTop: LanAction | null
}

export interface DecisionState {
  prompt: PendingDecision | null
  actions: LanAction[]
  options: LanAction[]
  endAction: LanAction | null
  selectedAction: LanAction | null
  selectedCards: number[]
  selectedTargets: number[]
  availableCards: number[]
  availableTargets: number[]
  extraCards: Material[]
  deckOrder: DeckOrder | null
  hasSelection: boolean
  canConfirm: boolean
  disabled: boolean
  hint: string
  confirmLabel: string
}

// crypto.randomUUID is restricted to secure contexts. getRandomValues also
// works when a tablet connects to a trusted LAN host over ordinary HTTP.
export function requestId(): string {
  const bytes = crypto.getRandomValues(new Uint8Array(16))
  bytes[6] = 0x40 | (bytes[6] & 0x0f)
  bytes[8] = 0x80 | (bytes[8] & 0x3f)
  const hex = Array.from(bytes, b => b.toString(16).padStart(2, '0')).join('')
  return [hex.slice(0, 8), hex.slice(8, 12), hex.slice(12, 16), hex.slice(16, 20), hex.slice(20)].join('-')
}

const hasInputs = (a: LanAction) => a.maxCards > 0 || a.maxTargets > 0
const isActivation = (a: LanAction) => a.kind === 'UseProgramSkill' || a.kind === 'UseEquipmentEffect'
const ordered = (a: LanAction) => a.kind === 'BorrowedSword' || a.kind === 'WumiaoFlood'

function acceptsTargets(action: LanAction, selected: number[]) {
  return ordered(action)
    ? startsWith(action.fixedTargetSeats, selected)
    : containsAll(action.fixedTargetSeats, selected)
}

function offeredTargets(actions: LanAction[], targets: number[]) {
  const next = actions.flatMap(a => {
    if (!acceptsTargets(a, targets)) return []
    return ordered(a) ? a.fixedTargetSeats.slice(targets.length, targets.length + 1) : a.fixedTargetSeats
  })
  return unique([...targets, ...next])
}

function toggle(selected: number[], id: number, max: number) {
  if (selected.includes(id)) return selected.filter(x => x !== id)
  return max === 1 ? [id] : [...selected, id]
}

// Each placement gets a new prompt and revision. The accepted order must
// survive a refresh without reconstructing it from local selection history.
function acceptedOrder(prompt: PendingDecision | null, actions: LanAction[]): DeckOrder | null {
  const order = prompt?.deckReorder
  if (!order) return null
  const faces = new Map(order.cards.map(card => [card.id, card]))
  const cards = (ids: number[]) => ids.flatMap(id => faces.get(id) ?? [])
  const switchChoice = prompt.choices.find(c => c.parameters.action === 'finish-top')
  return {
    top: cards(order.topCardIds), bottom: cards(order.bottomCardIds), choosingBottom: order.choosingBottom,
    finishTop: switchChoice ? actions.find(a => a.id === 'choice:' + switchChoice.id.value) ?? null : null,
  }
}

function orderHint(order: DeckOrder, action: LanAction | null) {
  const parts = [action?.label ?? (order.choosingBottom ? '排牌堆底，先选的在最底' : '排牌堆顶，先选的先摸')]
  if (order.top.length) parts.push('顶 ' + order.top.map(cardPip).join(' '))
  if (order.bottom.length) parts.push('底 ' + order.bottom.map(cardPip).join(' '))
  return parts.join(' · ')
}

function actionHint(prompt: PendingDecision | null, action: LanAction | null, cards: number[], targets: number[],
  options: LanAction[], compatible: LanAction[], availableTargets: number[]) {
  if (!prompt) return '等待其他玩家行动'
  if (action?.general) return `已选 ${action.general.name}，确认后出征`
  if (action && hasInputs(action)) {
    const count = (min: number, max: number) => min === max ? min : `${min}–${max}`
    const parts = []
    if (action.maxCards) parts.push(`已选 ${cards.length} / ${count(action.minCards, action.maxCards)} 张牌`)
    if (action.maxTargets) parts.push(`目标 ${targets.length} / ${count(action.minTargets, action.maxTargets)} 人`)
    if (action.selectedCardCountMatchesTargets) parts.push('每张牌对应一个目标')
    if (action.selectedCardsSameSuit) parts.push('花色须相同')
    if (action.selectedCardsDistinctSuits) parts.push('花色须各不相同')
    if (action.selectedCardsSameNameOrAllEquipment) parts.push('须同名或全为装备')
    return parts.join(' · ')
  }
  if (action) {
    if (action.kind === 'Recast' && availableTargets.length) return '选择目标使用，或直接重铸'
    if (targets.length && compatible.some(a => a.fixedTargetSeats.length > targets.length))
      return action.label + ' · 可再选目标'
    return action.label
  }
  if (cards.length || targets.length) {
    if (prompt.kind === 'PlayCard' && options.length > 1) return '请选择具体操作'
    if (compatible.length && compatible.every(a => a.kind === 'BorrowedSword'))
      return targets.length ? '再选择被攻击的角色' : '先选择持有武器的角色'
    if (availableTargets.some(seat => !targets.includes(seat))) {
      return targets.length ? '请继续选择目标' : '请选择亮起的目标'
    }
    if (options.length > 1) return '请选择具体操作'
    return '请继续选择需要的牌'
  }
  return prompt.prompt
}

function confirmLabel(action: LanAction | null) {
  if (action?.general) return '确认出征'
  if (action?.kind === 'DiscardCards') return '弃置'
  if (action?.kind === 'Choice') return action.isDecline ? '放弃响应' : '确认'
  if (action?.kind === 'Recast') return '重铸'
  if (action && isActivation(action)) return '发动'
  return action ? '出牌' : '确认'
}

/**
 * A draft is scoped to one viewer and one exact decision. Reprojecting a new
 * snapshot never carries a skill payment or a play index across revisions.
 * Selection transitions are pure, so pointer, keyboard and tests all use the
 * same path. Never infer a legal action from localized text.
 */
export function projectDecision(view: RoomView, draft?: Draft, disabled = false) {
  const { game, viewerSeat } = view
  const pending = game?.pendingDecision
  const prompt = view.room.phase === 'Playing' && pending?.playerSeat === viewerSeat &&
    pending.revision === game?.revision && pending.promptId.value > 0 ? pending : null
  const key = JSON.stringify([view.room.id, viewerSeat, game?.revision, prompt?.promptId.value])
  const actions = prompt ? view.actions : []
  const blank: Draft = { key, cards: [], targets: [], actionId: null }
  const current = draft?.key === key && prompt ? draft : blank
  const { cards, targets, actionId } = current
  const hasSelection = !!(cards.length || targets.length || actionId)
  const pinned = actions.find(a => a.id === actionId)
  const discard = actions.find(a => a.kind === 'DiscardCards')
  const payment = discard ?? (pinned && hasInputs(pinned) ? pinned : null)
  const endAction = actions.find(a => a.kind === 'EndPlay') ?? null
  const deckOrder = acceptedOrder(prompt, actions)
  const index = materialIndex(prompt ? game : null, viewerSeat)
  const play = prompt?.kind === 'PlayCard'

  // Fixed actions own their complete payment and target tuple. Permit a partial
  // match while selecting, then confirm only an unambiguous, complete tuple.
  // Keep actions with an opaque source in the menu. Card selection should
  // never rely on a face that the current seat was not given.
  const hasVisibleSources = (a: LanAction) => a.fixedCardIds.every(id => index.has(id))
  const direct = actions.filter(a => a !== endAction && !hasInputs(a) && !isActivation(a) && hasVisibleSources(a))
  const matches = direct.filter(a => containsAll(a.fixedCardIds, cards) &&
    (cards.length > 0 || (!play && !a.fixedCardIds.length)))
  const compatible = matches.filter(a => acceptsTargets(a, targets))
  const exact = compatible.filter(a => a.fixedCardIds.length === cards.length &&
    a.fixedTargetSeats.length === targets.length)
  const resolved = hasSelection && !actionId && exact.length === 1 ? exact[0] : null
  const selectedAction = payment ?? pinned ?? resolved
  // Reorder/harvest choices already have a face-up row. A second row of
  // identically named buttons would lose the suit and rank distinction.
  const faceRow = deckOrder || prompt?.kind === 'SelectHarvestCard'
  const duplicateButton = (a: LanAction) => faceRow && exact.length <= 1 &&
    a.fixedCardIds.length === 1 && !a.fixedTargetSeats.length && hasVisibleSources(a)
  const directOptions = play
    ? actions.filter(a => a !== endAction && (isActivation(a) || !a.fixedCardIds.length || !hasVisibleSources(a)))
    : actions.filter(a => a !== discard && !duplicateButton(a))

  // An activation remains explicitly selected while its cost is edited.
  // Ordinary cards are handled on the table; the menu resolves ambiguity
  // (conversion, target zone, or different sources for the same play).
  const options = payment || (!cards.length && !targets.length)
    ? directOptions
    : play ? exact.length > 1 ? exact : []
    : directOptions.filter(a => a.isDecline || compatible.includes(a))
  const availableCards = payment
    ? (payment.cardIds ?? []).filter(id => cards.includes(id) ||
      validMaterials(payment, toggle(cards, id, payment.maxCards), targets, index, false))
    : unique(direct.flatMap(a => a.fixedCardIds))
  const availableTargets = payment
    ? (payment.targetSeats ?? []).filter(seat => targets.includes(seat) ||
      validMaterials(payment, cards, toggle(targets, seat, payment.maxTargets), index, false))
    : offeredTargets(matches, targets.length === 1 && matches.every(a => a.fixedTargetSeats.length <= 1) ? [] : targets)
  const extraCards = availableCards.flatMap(id => {
    const material = index.get(id)
    if (material?.zone === 'Hand') return []
    if (material) return [material]
    // Unrevealed choices keep the server's own label and handle. Never show a
    // hidden identity simply because an action references an opaque ID.
    return []
  })
  const canConfirm = !disabled && selectedAction !== null &&
    (!payment || validMaterials(payment, cards, targets, index, true))
  const state: DecisionState = {
    prompt, actions, options, endAction, selectedAction, selectedCards: cards, selectedTargets: targets,
    availableCards, availableTargets, extraCards, deckOrder, hasSelection, canConfirm, disabled,
    hint: deckOrder ? orderHint(deckOrder, selectedAction)
      : actionHint(prompt, selectedAction, cards, targets, options, compatible, availableTargets),
    confirmLabel: confirmLabel(selectedAction),
  }

  function selectAction(id: string): Draft {
    const action = actions.find(a => a.id === id)
    if (disabled || !action) return current
    return { key, actionId: id, cards: action.fixedCardIds, targets: action.fixedTargetSeats }
  }

  function selectCard(id: number): Draft {
    if (disabled || !availableCards.includes(id)) return current
    if (payment) return { ...current, cards: toggle(cards, id, payment.maxCards) }
    const ids = toggle(cards, id, Infinity)
    if (!ids.length) return blank
    // In responses such as 丈八蛇矛 a second card may complete a published
    // pair. For two unrelated ordinary plays the second click switches cards.
    const together = direct.filter(a => containsAll(a.fixedCardIds, ids))
    const candidates = together.length ? together : direct.filter(a => a.fixedCardIds.includes(id))
    const next = together.length ? ids : [id]
    const sameSelf = candidates.every(a => a.fixedTargetSeats.length === 1 && a.fixedTargetSeats[0] === viewerSeat)
    const exactChoice = !play && candidates.length === 1 && candidates[0].fixedCardIds.length === next.length
    return { ...blank, cards: next, targets: sameSelf || exactChoice ? candidates[0].fixedTargetSeats : [] }
  }

  function selectTarget(seat: number): Draft {
    if (disabled || !availableTargets.includes(seat)) return current
    const limit = payment?.maxTargets ?? (matches.every(a => a.fixedTargetSeats.length <= 1) ? 1 : Infinity)
    let next = toggle(targets, seat, limit)
    // Removing a required prefix invalidates the rest of an ordered pair.
    if (targets.includes(seat) && (payment ? payment.selectableTargetSequences : compatible.every(ordered)))
      next = targets.slice(0, targets.indexOf(seat))
    return { ...current, actionId: payment ? actionId : null, targets: next }
  }

  function input(): RoomInput | null {
    if (!canConfirm || !prompt || !game || !selectedAction) return null
    return {
      requestId: requestId(), expectedRevision: game.revision, promptId: prompt.promptId.value,
      actionId: selectedAction.id, cardIds: payment ? [...cards] : [], targetSeats: payment ? [...targets] : [],
    }
  }
  return { state, selectCard, selectTarget, selectAction, input }
}
