import { generals } from './board.ts'
import type { OperationPreferences } from '../preferences.ts'
import { cardPip, containsAll, materialIndex, startsWith, unique, validMaterials } from './materials.ts'
import type { Material } from './materials.ts'
import { forcedPlayCard, handSlotCount, jinzhiChoices, jinzhiSkill, needsChoiceButton, responseSpear, stagedPayment, type StagedPayment } from './selection.ts'
import { materialConversion } from './materialConversion.ts'
import { pendingTargetCards, playTargetCards, type TargetCardPicker } from './targetCards.ts'
import type { CardSnapshot, LanAction, PendingDecision, RoomInput, RoomView } from './protocol.ts'

export interface Draft {
  key: string
  actionId: string | null
  cards: number[]
  targets: number[]
  skillId?: string
  spearId?: number
  autoTarget?: boolean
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
  shopActions: LanAction[]
  bagua?: { activate: LanAction; pass: LanAction; forSeat?: number }
  spear?: {cardId:number; ids:ReadonlySet<string>; selected:boolean}
  zonePicker?: TargetCardPicker
  options: LanAction[]
  endAction: LanAction | null
  selectedAction: LanAction | null
  railSkills: ReadonlySet<string>
  selectedSkillId?: string
  materialKind?: string
  viewAs: ReadonlyMap<number,string | undefined>
  conversionStart?: string
  selectedCards: number[]
  selectedTargets: number[]
  availableCards: number[]
  availableTargets: number[]
  extraCards: Material[]
  materials: ReadonlyMap<number, Material>
  deckOrder: DeckOrder | null
  staged: StagedPayment | null
  lockedCard: CardSnapshot | null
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
// Multiple equipment and hand choices can share the same single recipient.
// Leave optional, ordered and multi-target uses entirely to the player.
function soleRecipient(candidates: LanAction[]) {
  const seat = candidates[0]?.fixedTargetSeats[0]
  return seat != null && candidates.every(a => a.fixedTargetSeats.length === 1 && a.fixedTargetSeats[0] === seat &&
    !ordered(a) && a.kind !== 'IronChain') ? [seat] : []
}
const shopKinds = new Set(['BuyWushuangOffer', 'RerollWushuangShop', 'UpgradeWushuangShop',
  'FinishWushuangShop', 'ToggleWushuangShopLock'])

// A skip is an actual server action: the follow-up Dodge prompt owns a new
// ID and may offer different cards. Never substitute taking damage for it.
function baguaQuestion(prompt: PendingDecision, actions: LanAction[]) {
  function response(kind: string, recipient?: number) {
    const choice = prompt.choices.find(c => c.parameters.response === kind)
    return choice && actions.find(a => a.kind === 'Choice' && a.id === 'choice:' + choice.id.value &&
      !hasInputs(a) && !a.fixedCardIds.length && (recipient == null ? !a.fixedTargetSeats.length :
        a.fixedTargetSeats.length === 1 && a.fixedTargetSeats[0] === recipient))
  }
  const pass = response('bagua-skip')
  if (!pass) return
  const activate = response('bagua')
  if (activate) return {activate,pass}
  // A request to dodge for another player already binds the recipient.
  // Skip still belongs to that request and must not become a decline.
  const forSeat = prompt.targetSeat
  if (forSeat != null && forSeat !== prompt.playerSeat) {
    const assist = response('faction-defense-bagua',forSeat)
    if (assist) return {activate:assist,pass,forSeat}
  }
}

function acceptsTargets(action: LanAction, selected: number[]) {
  return ordered(action)
    ? startsWith(action.fixedTargetSeats, selected)
    : containsAll(action.fixedTargetSeats, selected)
}

// A preference may preselect a lone natural response, never a conversion,
// a payment, or another seat's request. Enter still needs a complete draft.
function soleResponse(prompt:PendingDecision | null, actions:LanAction[], index:ReadonlyMap<number,Material>) {
  if (prompt?.kind !== 'RespondSlash' && prompt?.kind !== 'RespondDodge') return
  const [one,another] = actions.filter(a => !a.isDecline)
  if (!one || another || one.kind !== 'Choice' || one.skillId || hasInputs(one) ||
      one.fixedCardIds.length !== 1 || one.fixedTargetSeats.length) return
  const choice = prompt.choices.find(c => 'choice:' + c.id.value === one.id)
  if (!choice || needsChoiceButton(choice) || choice.parameters['conversion-skill-id']) return
  const material = index.get(one.fixedCardIds[0])
  if (material?.zone !== 'Hand' || !material.card) return
  const dodge = prompt.kind === 'RespondDodge'
  if (choice.parameters.response === (dodge ? 'dodge' : 'slash') && (dodge ? material.card.kind === 'Dodge' :
      ['Slash','FireSlash','ThunderSlash','ColdSlash'].includes(material.card.kind))) return one.fixedCardIds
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
  return '确定'
}

/**
 * A draft is scoped to one viewer and one exact decision. Reprojecting a new
 * snapshot never carries a skill payment or a play index across revisions.
 * Selection transitions are pure, so pointer, keyboard and tests all use the
 * same path. Never infer a legal action from localized text.
 */
export function projectDecision(view: RoomView, draft?: Draft, disabled = false,
  prefs?: Pick<OperationPreferences,'autoTarget'|'smartResponse'>) {
  const { game, viewerSeat } = view
  const pending = game?.pendingDecision
  const prompt = view.room.phase === 'Playing' && pending?.playerSeat === viewerSeat &&
    pending.revision === game?.revision && pending.promptId.value > 0 ? pending : null
  const key = JSON.stringify([view.room.id, viewerSeat, game?.revision, prompt?.promptId.value])
  // The timed market publishes a real, seat-private ProgramTrigger prompt.
  const shopActions = prompt?.kind === 'ProgramTrigger' && game?.wushuang?.seat === viewerSeat &&
    game.wushuang.canShop ? view.actions.filter(a => shopKinds.has(a.kind)) : []
  const offered = prompt ? view.actions.filter(a => !shopKinds.has(a.kind)) : []
  const bagua = prompt?.kind === 'RespondDodge' ? baguaQuestion(prompt,offered) : undefined
  const actions = bagua ? [bagua.activate,bagua.pass,...offered.filter(a => a.kind === 'RevealGeneral')] : offered
  const staged = stagedPayment(view, prompt, actions)
  const locked = forcedPlayCard(view, prompt)
  const blank: Draft = { key, cards: locked ? [locked.id] : [], targets: [], actionId: null }
  const tutorial = view.room.modeId === 'tutorial'
  const index = materialIndex(prompt ? game : null, viewerSeat)
  const pendingPicker = game && prompt && prompt.kind !== 'PlayCard'
    ? pendingTargetCards(game,prompt,actions,index) : undefined
  const buttonChoices = new Set(prompt?.choices.filter(c => !!pendingPicker || needsChoiceButton(c)).map(c => 'choice:' + c.id.value))
  const skillChoices = !tutorial && !staged && prompt?.kind === 'ProgramTrigger' && prompt.skillPrompt
    ? actions.filter(a => !a.isDecline) : []
  const response = !tutorial && !disabled && !bagua && prefs?.smartResponse && draft?.key !== key &&
    soleResponse(prompt,actions,index)
  const initial = response ? {...blank,cards:response} : skillChoices.length === 1 && skillChoices[0].kind === 'Choice' &&
    !buttonChoices.has(skillChoices[0].id) && !skillChoices[0].fixedCardIds.length
    ? { ...blank, targets: soleRecipient(skillChoices) } : blank
  const current = draft?.key === key && prompt ? draft : initial
  const { cards, targets, actionId, skillId } = current
  const me = game?.players.find(player => player.seat === viewerSeat)
  const spear = responseSpear(prompt,actions,me,index)
  const usingSpear = !!spear && current.spearId === spear.cardId
  const lockedCard = !skillId && !actionId ? locked : null
  const hasSelection = !!(staged?.count || cards.length || targets.length || actionId || skillId || usingSpear)
  const pinned = actions.find(a => a.id === actionId)
  const discard = actions.find(a => a.kind === 'DiscardCards')
  const endAction = skillId || pinned?.skillId ? null : actions.find(a => a.kind === 'EndPlay') ?? null
  const deckOrder = acceptedOrder(prompt, actions)
  const suggested = discard?.recommendedCardIds
  const suggestedDiscard: Draft | null = prompt?.kind === 'DiscardCards' && discard && suggested?.length &&
    suggested.length === prompt.requiredCardCount && suggested.every(id => index.get(id)?.zone === 'Hand') &&
    containsAll(prompt.validCardIds,suggested) && validMaterials(discard,suggested,[],index,true)
    ? {...blank,cards:[...suggested]} : null
  const play = prompt?.kind === 'PlayCard'
  const autoTarget = !play || prefs?.autoTarget !== false
  // Only remove an entry from the action list when this seat actually has
  // its physical button. Event choices, borrowed permissions and concealed
  // handles without such a button must remain reachable.
  const visible = me && generals(me, viewerSeat)
  const owned = new Map([...(visible?.primary?.skills ?? []), ...(visible?.secondary?.skills ?? [])]
    .flatMap(skill => skill.name !== '无' && skill.id ? [[skill.id, skill.name] as const] : []))
  const responseConversions = new Set(prompt?.choices.filter(c => c.parameters['conversion-skill-id'])
    .map(c => 'choice:' + c.id.value))
  const onRail = (a: LanAction) => !!a.skillId && owned.has(a.skillId) && !buttonChoices.has(a.id) &&
    (play ? a.kind === 'UseProgramSkill' || !!a.fixedCardIds.length && !locked : responseConversions.has(a.id))
  const railSkills = new Set(actions.flatMap(a => onRail(a) ? [a.skillId!] : []))
  const inGear = (a: LanAction) => a.kind === 'UseEquipmentEffect' && a.equipmentKind &&
    me?.equipment.some(c => c.kind === a.equipmentKind) &&
    actions.filter(other => other.kind === a.kind && other.equipmentKind === a.equipmentKind).length === 1
  const scoped = usingSpear ? actions.filter(a => spear.ids.has(a.id) || a.isDecline)
    : skillId ? actions.filter(a => a.skillId === skillId || !play && a.isDecline)
    : actions.filter(a => (!onRail(a) && !spear?.ids.has(a.id)) || a === pinned)

  const conversion = play ? jinzhiChoices(skillId ? scoped : actions,skillId,cards) : null
  const material = play && me && skillId && !locked && !actionId && !tutorial && skillId !== jinzhiSkill &&
    scoped.every(onRail) ? materialConversion(scoped, me, index) : null
  const payment = discard ?? (pinned && hasInputs(pinned) ? pinned : material?.payment(cards) ?? null)
  const materialKind = material?.kind(cards) ?? (play && payment?.kind === 'UseProgramSkill' &&
    payment.skillId !== jinzhiSkill && payment.minCards && cards.length >= payment.minCards
    ? payment.playedCardKind : undefined)
  const handFees = payment?.skillId && ['classic:zhiheng','boundary:zhiheng'].includes(payment.skillId)
    ? unique([...cards,...(payment.cardIds ?? []).filter(id => index.get(id)?.zone === 'Hand')]) : []
  const allHand:Draft | null = handFees.length > cards.length && payment &&
    validMaterials(payment,handFees,targets,index,false) ? {...current,cards:handFees} : null

  // Fixed actions own their complete payment and target tuple. Permit a partial
  // match while selecting, then confirm only an unambiguous, complete tuple.
  // Keep actions with an opaque source in the menu. Card selection should
  // never rely on a face that the current seat was not given.
  const hasVisibleSources = (a: LanAction) => a.fixedCardIds.every(id => index.has(id))
  const direct = scoped.filter(a => a !== endAction && !buttonChoices.has(a.id) &&
    !hasInputs(a) && !isActivation(a) && hasVisibleSources(a))
  const responseSets = usingSpear || !play && skillId && railSkills.has(skillId) &&
    direct.some(a => a.fixedCardIds.length > 1) && scoped.every(a => a.isDecline ||
      (onRail(a) && a.fixedCardIds.length && hasVisibleSources(a)))
  const matches = direct.filter(a => containsAll(a.fixedCardIds, cards) &&
    (cards.length > 0 || (!play && !a.fixedCardIds.length)))
  const compatible = matches.filter(a => acceptsTargets(a, targets))
  const exact = compatible.filter(a => a.fixedCardIds.length === cards.length &&
    a.fixedTargetSeats.length === targets.length)
  const resolved = (cards.length || targets.length) && !actionId && exact.length === 1 ? exact[0] : null
  const selectedAction = payment ?? pinned ?? staged?.pay ?? resolved
  // A visible card or portrait is the control for its own choice. Only show
  // a disambiguation menu for distinct outcomes of the same complete pick.
  const candidates = new Set(direct)
  const onTable = (a: LanAction) => a.kind === 'Choice' && prompt?.kind !== 'OpeningHand' &&
    !a.isDecline && candidates.has(a) &&
    (a.fixedCardIds.length > 0 || a.fixedTargetSeats.length > 0 &&
      a.fixedTargetSeats.every(seat => game?.players.some(p => p.seat === seat))) &&
    !(exact.length > 1 && exact.includes(a))
  const directOptions = play
    ? scoped.filter(a => a.kind !== 'EndPlay' && !inGear(a) && !(onRail(a) && (!skillId || a === pinned)) && (!conversion || a.skillId !== jinzhiSkill || a === conversion.first) &&
      (isActivation(a) || !a.fixedCardIds.length || !hasVisibleSources(a) ||
        // A forced hand selection still permits server-offered recasts and non-hand uses.
        (lockedCard && !a.fixedCardIds.includes(lockedCard.id) &&
          (a.kind === 'Recast' || a.fixedCardIds.every(id => index.get(id)?.zone !== 'Hand')))))
    : scoped.filter(a => a !== discard && !onTable(a))

  // An activation remains explicitly selected while its cost is edited.
  // Ordinary cards are handled on the table; the menu resolves ambiguity
  // (conversion, target zone, or different sources for the same play).
  const options = staged ? staged.options
    : conversion?.active ? conversion.options
    : material ? []
    : lockedCard && !targets.length ? [...directOptions, ...(exact.length > 1 ? exact : [])]
    : prompt?.kind === 'OpeningHand' && !cards.length
    ? directOptions.filter(a => !a.fixedCardIds.length)
    : payment ? []
    : (!cards.length && !targets.length)
    ? directOptions
    : play ? exact.length > 1 || exact.some(a => handSlotCount(game, a) > 0) ? exact : []
    : directOptions.filter(a => a.isDecline || a.kind === 'RevealGeneral' || compatible.includes(a))
  // Even the sole field card is a clickable confirmation. Keep the resolved
  // action for Enter and for tutorials that provide their own controls.
  const zoneOptions = !tutorial && !options.length && resolved?.targetCardId != null
    && !payment && !staged && !conversion?.active && !material ? [resolved] : options
  const zonePicker = game && play && cards.length && targets.length
    ? playTargetCards(game,zoneOptions,index) : pendingPicker
  const availableCards = staged ? [...staged.toggles.keys()] : lockedCard ? [lockedCard.id] :
    conversion?.active ? conversion.available : material ? material.available(cards)
    : responseSets && cards.length ? unique(matches.flatMap(a => a.fixedCardIds)) : payment
    ? (payment.cardIds ?? []).filter(id => cards.includes(id) ||
      validMaterials(payment, toggle(cards, id, payment.maxCards), current.autoTarget ? [] : targets, index, false))
    : unique(direct.flatMap(a => a.fixedCardIds))
  const availableTargets = staged || bagua || usingSpear ? [] : payment
    ? (payment.targetSeats ?? []).filter(seat => targets.includes(seat) ||
      validMaterials(payment, cards, toggle(targets, seat, payment.maxTargets), index, false))
    : offeredTargets(matches, targets.length === 1 && matches.every(a => a.fixedTargetSeats.length <= 1) ? [] : targets)
  // Only a published single-card conversion can replace the visible name.
  // Multiple outputs from one card stay unmarked until the player picks one.
  const viewAs = new Map<number,string | undefined>()
  if (skillId && !material && railSkills.has(skillId)) {
    for (const a of direct) {
      if (a.skillId !== skillId || a.fixedCardIds.length !== 1) continue
      const id = a.fixedCardIds[0]
      const kind = a.playedCardKind || (a.kind === 'Slash' ? 'Slash' : undefined)
      if (!viewAs.has(id)) viewAs.set(id,kind)
      else if (viewAs.get(id) !== kind) viewAs.set(id,undefined)
    }
  }
  const extraCards = availableCards.flatMap<Material>((id, i) => {
    const material = index.get(id)
    if (material?.zone === 'Hand') return []
    if (material) return [material]
    // Unrevealed choices keep the server's own label and handle. Never show a
    // hidden identity simply because an action references an opaque ID.
    return payment ? [{ id, zone: 'Other', seat: null, card: null, label: '未知牌 ' + (i + 1) }] : []
  })
  const slots = handSlotCount(game, selectedAction)
  const valid = !disabled && selectedAction !== null &&
    (!payment || validMaterials(payment, cards, targets, index, true))
  const canConfirm = valid && !slots
  const state: DecisionState = {
    prompt, actions, shopActions, bagua, zonePicker, options, endAction, selectedAction, railSkills, selectedSkillId: skillId ?? selectedAction?.skillId,
    selectedCards: staged?.selectedCards ?? cards, selectedTargets: targets, staged, lockedCard,
    materialKind, viewAs, spear:spear && {...spear,selected:usingSpear},
    conversionStart:conversion && !conversion.active ? conversion.first.id : undefined,
    availableCards, availableTargets, extraCards, materials: index, deckOrder, hasSelection, canConfirm, disabled,
    hint: staged ? prompt!.prompt + ' 可多选手牌和体力，确认后一起支付。'
      : usingSpear ? '丈八蛇矛 · 选择两张手牌当【杀】打出　' + cards.length + ' / 2'
      : zonePicker ? zonePicker.hint
      : slots ? selectedAction!.label + ' · 选择一张暗手牌使用此牌'
      : deckOrder ? orderHint(deckOrder, selectedAction)
      : conversion?.active && !pinned ? (cards.length === conversion.count ? '锦织 · 选择要使用的基本牌' :
        '锦织 · 选择同色的牌　' + cards.length + ' / ' + conversion.count + ' 张')
      : material ? (!materialKind ? material.prompt(cards.length)
        : '已选 ' + cards.length + ' 张' + (!canConfirm ? '，请选择目标' :
          availableCards.length > cards.length ? '，可确认或继续选牌' : '，请确认'))
      : skillId && !cards.length && !targets.length ? (availableCards.length ? '请选择发动技能的牌' : '请选择技能的用法')
      : prompt?.kind === 'OpeningHand' && cards.length ? '选择要换入的牌，或取消本次选择'
      : actionHint(prompt, selectedAction, cards, targets, options, compatible, availableTargets),
    // FireAttackDiscard also covers revealing a card instead of discarding.
    // The prompt and action describe its actual cost.
    confirmLabel: staged ? '确认支付' : prompt?.kind === 'FireAttackReveal' ? '展示'
      : prompt?.kind === 'FireAttackDiscard' || usingSpear || material || skillId && !payment ? '确定'
      : selectedAction?.kind === 'UseProgramSkill' && selectedAction.skillId && railSkills.has(selectedAction.skillId)
      ? '发动' + owned.get(selectedAction.skillId)
      : confirmLabel(selectedAction),
  }

  // Re-evaluate an automatic target only on a new cost/skill choice. Clicking
  // its portrait to deselect it must survive unrelated renders and reconnects.
  function withRecipient(action: LanAction, next: Draft): Draft {
    if (tutorial || !action.maxCards || action.minTargets !== 1 || action.maxTargets !== 1 ||
        (next.targets.length && !next.autoTarget)) return next
    const seats = (action.targetSeats ?? []).filter(target =>
      validMaterials(action, next.cards, [target], index, true))
    const choose = seats.length === 1 && (autoTarget || seats[0] === viewerSeat)
    return { ...next, targets: choose ? seats : [], autoTarget: choose }
  }

  function selectAction(id: string): Draft {
    const action = actions.find(a => a.id === id)
    if (disabled || !action) return current
    if (conversion?.active && action.skillId === jinzhiSkill) {
      if (!conversion.options.includes(action)) return current
      return withRecipient(action, {...current,actionId:id,targets:[]})
    }
    return withRecipient(action, { key, actionId: id, cards: action.fixedCardIds, targets: action.fixedTargetSeats })
  }

  function selectSkill(id: string): Draft {
    const entries = actions.filter(a => a.skillId === id)
    if (disabled || (!play && !railSkills.has(id)) || !entries.length) return current
    if (skillId === id || pinned?.skillId === id) return blank
    if (entries.length === 1 && isActivation(entries[0]) && !(id === jinzhiSkill && conversion))
      return selectAction(entries[0].id)
    return { ...blank, cards: [], skillId: id }
  }

  function toggleSpear(): Draft {
    if (disabled || !spear) return current
    return usingSpear ? blank : {...blank,spearId:spear.cardId}
  }

  function selectCard(id: number): Draft {
    if (disabled || lockedCard || !availableCards.includes(id)) return current
    if (staged) return selectAction(staged.toggles.get(id)!.id)
    if (conversion?.active) return {...blank,skillId,cards:toggle(cards,id,conversion.count)}
    if (material) {
      const next = { ...blank, skillId, cards: toggle(cards, id, Infinity) }
      const cost = material.payment(next.cards)
      const fixed = material.fixed(next.cards)
      if (targets.length && material.kind(next.cards) === material.kind(cards) &&
          (cost ? validMaterials(cost, next.cards, targets, index, false) : fixed.some(a => acceptsTargets(a, targets))))
        return {...next, targets}
      if (cost) return withRecipient(cost, next)
      const sole = soleRecipient(fixed)
      return { ...next, targets: autoTarget || sole[0] === viewerSeat ? sole : [] }
    }
    if (payment) return withRecipient(payment, { ...current, cards: toggle(cards, id, payment.maxCards) })
    const ids = toggle(cards, id, Infinity)
    const source = usingSpear ? {spearId:spear.cardId} : {skillId}
    if (!ids.length) return { ...blank, cards: [], ...source }
    // In responses such as 丈八蛇矛 a second card may complete a published
    // pair. For two unrelated ordinary plays the second click switches cards.
    const together = direct.filter(a => containsAll(a.fixedCardIds, ids))
    const candidates = together.length ? together : direct.filter(a => a.fixedCardIds.includes(id))
    const next = together.length ? ids : [id]
    const sole = soleRecipient(candidates)
    const complete = responseSets ? candidates.filter(a => a.fixedCardIds.length === next.length) : candidates
    const exactChoice = !play && complete.length === 1 && complete[0].fixedCardIds.length === next.length
    return { ...blank, ...source, cards: next, targets: exactChoice ? complete[0].fixedTargetSeats
      : (play && !tutorial && autoTarget || sole[0] === viewerSeat) ? sole : [] }
  }

  function selectTarget(seat: number): Draft {
    if (disabled || !availableTargets.includes(seat)) return current
    const limit = payment?.maxTargets ?? (matches.every(a => a.fixedTargetSeats.length <= 1) ? 1 : Infinity)
    let next = toggle(targets, seat, limit)
    // Removing a required prefix invalidates the rest of an ordered pair.
    if (targets.includes(seat) && (payment ? payment.selectableTargetSequences : compatible.every(ordered)))
      next = targets.slice(0, targets.indexOf(seat))
    return { ...current, actionId: payment ? actionId : null, targets: next, autoTarget: false }
  }

  function input(targetHandSlot?: number): RoomInput | null {
    if (!valid || !prompt || !game || !selectedAction) return null
    if (targetHandSlot === undefined ? slots > 0 :
        !Number.isInteger(targetHandSlot) || targetHandSlot < 0 || targetHandSlot >= slots) return null
    return {
      requestId: requestId(), expectedRevision: game.revision, promptId: prompt.promptId.value,
      actionId: selectedAction.id, cardIds: payment ? [...cards] : [], targetSeats: payment ? [...targets] : [],
      ...(targetHandSlot === undefined ? {} : { targetHandSlot }),
    }
  }
  function shopInput(id: string): RoomInput | null {
    if (disabled || !game || !prompt || !shopActions.some(action => action.id === id)) return null
    return { requestId: requestId(), expectedRevision: game.revision, promptId: prompt.promptId.value, actionId: id,
      cardIds: [], targetSeats: [] }
  }
  return { state, blank, selectCard, selectTarget, selectAction, selectSkill, toggleSpear, allHand, suggestedDiscard, input, shopInput }
}
