import { seatTitle } from './board.ts'
import type { Material } from './materials.ts'
import type { CardSnapshot, GameSnapshot, LanAction, PendingDecision, PlayerSnapshot } from './protocol.ts'
import { handSlotCount, hiddenSlot } from './selection.ts'

const zoneNames = { Hand: '手牌区', Equipment: '装备区', Judgment: '判定区' }
type Zone = keyof typeof zoneNames
type Faces = ReadonlyMap<number, Material>

interface TargetPick {
  action: LanAction
  zone: Zone
  card?: CardSnapshot
  slot?: number
  title?: string
}

// Ownership and zone come from the seat projection, never from an action caption.
function explicitCard(action: LanAction, owner: PlayerSnapshot, faces: Faces, id: number): TargetPick {
  const face = faces.get(id)
  if (face?.seat === owner.seat && face.card) {
    if (face.zone === 'Equipment' || face.zone === 'Judgment')
      return {action, zone:face.zone, card:face.card, title:face.label}
    if (owner.hand.some(c => c.id === id) && (face.zone === 'Hand' || face.zone === 'Public' || face.zone === 'Other'))
      return {action, zone:'Hand', card:face.card, title:face.label}
  }
  return {action, zone:'Hand'}
}

function picker(game: GameSnapshot, owner: PlayerSnapshot, title: string, verb: string,
  picks: TargetPick[], finish?: LanAction, quantity = '一') {
  if (!picks.length) return
  const who = owner.seat === game.humanSeat ? '自己' : seatTitle(owner,game.humanSeat,game.tableOrder)
  const zones = (Object.keys(zoneNames) as Zone[]).map(zone =>
    ({name:zoneNames[zone], cards:picks.filter(p => p.zone === zone)})).filter(z => z.cards.length)
  const hint = game.pendingDecision?.kind === 'SelectTargetCard' && game.pendingDecision.targetHandChanged
    ? who + '的手牌已变动，请重选' : verb + who + '的' + quantity + '张牌'
  return {title, hint, zones, finish}
}

export type TargetCardPicker = NonNullable<ReturnType<typeof picker>>

// All choices must be the same complete play. Distinct conversion sources,
// payments and optional skill branches must remain in the normal controls.
export function playTargetCards(game: GameSnapshot, options: LanAction[], faces: Faces) {
  const first = options[0]
  if (first?.kind !== 'Snatch' && first?.kind !== 'Dismantlement') return
  const owner = game.players.find(p => p.seat === first.fixedTargetSeats[0])
  if (!owner || !options.every(a => a.kind === first.kind && a.skillId === first.skillId &&
      a.playedCardKind === first.playedCardKind && !a.maxCards && !a.maxTargets &&
      a.fixedTargetSeats.length === 1 && a.fixedTargetSeats[0] === owner.seat &&
      a.fixedCardIds.length > 0 && a.fixedCardIds.length === first.fixedCardIds.length &&
      a.fixedCardIds.every((id,i) => id === first.fixedCardIds[i])) ||
      new Set(options.map(a => a.targetCardId ?? null)).size !== options.length) return
  const picks: TargetPick[] = []
  for (const action of options) {
    if (action.targetCardId != null) {
      picks.push(explicitCard(action,owner,faces,action.targetCardId))
      continue
    }
    if (action.deferTargetHand) {
      picks.push({action,zone:'Hand'})
      continue
    }
    const count = handSlotCount(game,action)
    if (!count) return
    for (let slot = 0; slot < count; slot++) picks.push({action, zone:'Hand', slot})
  }
  return first.kind === 'Snatch' ? picker(game,owner,'顺手牵羊','获得',picks)
    : picker(game,owner,'过河拆桥','弃置',picks)
}

// A follow-up is a fresh, authoritative set of choice handles. In particular,
// the second Ice Sword pick may no longer offer the same slots or equipment.
export function pendingTargetCards(game: GameSnapshot, prompt: PendingDecision, actions: LanAction[], faces: Faces) {
  const head = prompt.choices[0]
  if (!head || actions.length !== prompt.choices.length) return
  const params = head.parameters
  const native = prompt.kind === 'SelectTargetCard' && params.action === 'target-card-slot'
  const ice = prompt.kind === 'IceSword' && params.action === 'ice-sword-discard'
  const cold = prompt.kind === 'ProgramTrigger' && params['program-action'] === 'native-cold-damage' && params.action === 'cold-discard'
  const owned = prompt.kind === 'ProgramTrigger' && !!params['frame-id'] &&
    ['take-other-card','select-and-move-owned-card'].includes(params['program-action'])
  if (!native && !ice && !cold && !owned) return
  const seat = owned ? Number(params['card-owner-seat']) : prompt.targetSeat ?? head.targets[0]
  const owner = game.players.find(p => p.seat === seat)
  if (!owner || seat === prompt.playerSeat) return
  const byId = new Map(actions.map(a => [a.id,a]))
  const picks: TargetPick[] = []
  let finish: LanAction | undefined
  for (const choice of prompt.choices) {
    const action = byId.get('choice:' + choice.id.value)
    const p = choice.parameters
    if (!action || action.kind !== 'Choice' || action.maxCards || action.maxTargets ||
        p.action !== params.action || p['program-action'] !== params['program-action'] ||
        p['frame-id'] !== params['frame-id'] || p['selection-index'] !== params['selection-index'] ||
        p['selection-count'] !== params['selection-count'] || choice.cards.length > 1 ||
        (owned ? Number(p['card-owner-seat']) !== seat : choice.targets.length !== 1 || choice.targets[0] !== seat)) return
    const zone = (p['source-zone'] ?? p['target-zone'])?.toLowerCase()
    if (choice.cards.length) {
      const pick = explicitCard(action,owner,faces,choice.cards[0])
      if (pick.zone === 'Hand' || (zone && zone !== pick.zone.toLowerCase()) || ((ice || cold) && pick.zone !== 'Equipment')) return
      picks.push(pick)
      continue
    }
    const slot = hiddenSlot(choice)
    if (slot == null || (zone && zone !== 'hand')) return
    // Extra Dismantlement uses a final non-card slot to end the optional picks.
    if (native && prompt.incomingCard === 'Dismantlement' && action.isDecline && !finish && slot >= owner.handCount) {
      finish = action
      continue
    }
    if (slot >= owner.handCount || action.isDecline) return
    // Remembered faces (e.g. Gongxin) and local hand order grant no visibility.
    // Only an explicit per-slot grant on this prompt can reveal a hand card.
    const id = native && Number(p['visible-target-hand-card-id'])
    // 昭然 exposes the current hand in the owner's projection without per-card tags.
    const card = id ? game.privateRevealedCards?.find(c => c.id === id) ??
      owner.hand.find(c => c.id === id) : undefined
    picks.push({action, zone:'Hand', slot, card})
  }
  if (ice || cold) return picker(game,owner,ice ? '寒冰剑' : '冰伤害','弃置',picks,undefined,
    params['pick-index'] === '2' ? '第二' : '一')
  if (owned) return picker(game,owner,prompt.skillPrompt?.name ?? '选择牌',
    params['program-action'] === 'take-other-card' ? '获得' : '选择',picks,undefined,
    params['selection-count'] === '2' && params['selection-index'] === '0' ? '两' : '一')
  if (prompt.incomingCard === 'Dismantlement') return picker(game,owner,'过河拆桥',finish ? '继续弃置' : '弃置',picks,finish)
  if (prompt.incomingCard === 'Snatch') return picker(game,owner,'顺手牵羊','获得',picks)
  if (prompt.incomingCard === 'MantianGuohai') return picker(game,owner,'瞒天过海','获得',picks)
}

// The server holds the first choice without moving it. Hand offsets remain
// opaque and stable within this frame; equipment is identified by its card ID.
export function targetPickKey(pick: TargetPick) {
  return pick.slot != null ? 'hand/' + pick.slot : 'card/' + pick.card?.id
}
